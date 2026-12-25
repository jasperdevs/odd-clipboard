# Platform research: clipboard history app (Windows / macOS / Linux)

Researched 2026-12-24. Every claim has a source link. **UNVERIFIED** marks anything I could not confirm against primary docs or source; "from knowledge" marks long-stable API behaviour that I linked to its reference page but did not re-read line by line in this pass.

---

## A. Windows

### A1. Watching the clipboard, sequence number, owner, source app

- Use a message-only or hidden window with `AddClipboardFormatListener(hwnd)`; the system posts `WM_CLIPBOARDUPDATE` (0x031D) on every change. Remove with `RemoveClipboardFormatListener`. This replaces the fragile `SetClipboardViewer` chain (Raymond Chen recommends exactly this migration). [AddClipboardFormatListener](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-addclipboardformatlistener), [WM_CLIPBOARDUPDATE](https://learn.microsoft.com/en-us/windows/win32/dataxchg/wm-clipboardupdate), [Old New Thing 2022-12-23](https://devblogs.microsoft.com/oldnewthing/20221223-00/?p=107612/)
- `GetClipboardSequenceNumber()` returns a per-window-station DWORD that increments whenever contents change or the clipboard is emptied; returns 0 without `WINSTA_ACCESSCLIPBOARD`. Quote: "If clipboard rendering is delayed, the sequence number is not incremented until the changes are rendered." Use it to de-duplicate bursts of `WM_CLIPBOARDUPDATE` and to detect "nothing changed since my own write". [docs](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getclipboardsequencenumber)
- One copy commonly produces several `WM_CLIPBOARDUPDATE` messages (EmptyClipboard + each SetClipboardData / late rendering). Debounce (e.g. 50–150 ms) and compare the sequence number before reading. (From knowledge; consistent with the sequence-number remark above.)
- Source app: there is no API that reports "who copied". `GetClipboardOwner()` returns the window that called `EmptyClipboard` after `OpenClipboard(hwnd)`; it is NULL when the app opened with a NULL window, and is often a hidden helper window. Map HWND -> PID with `GetWindowThreadProcessId` -> `QueryFullProcessImageNameW`. Fall back to `GetForegroundWindow()` at notification time. Treat the result as a hint only. [GetClipboardOwner](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getclipboardowner), [GetWindowThreadProcessId](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindowthreadprocessid)

### A2. "Do not record" formats (exact names, data layout, who sets them)

Microsoft-documented (registered format names, obtained with `RegisterClipboardFormat`) — [Clipboard Formats: Cloud Clipboard and Clipboard History Formats](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats):

| Format name | Semantics (per Microsoft) | Data |
|---|---|---|
| `ExcludeClipboardContentFromMonitorProcessing` | Presence alone excludes all formats from history **and** cloud sync | "any data" — value is irrelevant; check presence only |
| `CanIncludeInClipboardHistory` | DWORD 0 = keep out of history; 1 = explicitly allow. Does not affect sync | serialized DWORD (4 bytes) |
| `CanUploadToCloudClipboard` | DWORD 0 = do not sync to other devices; 1 = explicitly allow. Does not affect local history | serialized DWORD (4 bytes) |

De-facto (not Microsoft-documented):

| Format name | Semantics | Data |
|---|---|---|
| `Clipboard Viewer Ignore` | Presence = clipboard viewers/managers must ignore this update. Old convention honoured by Ditto, ClipboardFusion, CopyQ etc. | arbitrary; KeePass writes its product name string. Check presence only |

Recommended rule for our app: **skip the item if** `ExcludeClipboardContentFromMonitorProcessing` is present, **or** `Clipboard Viewer Ignore` is present, **or** `CanIncludeInClipboardHistory` is present with first DWORD == 0. Treat `CanUploadToCloudClipboard == 0` as "never sync/export" (and, conservatively, skip too — CopyQ does). This is exactly what CopyQ does: [CopyQ security docs](https://copyq.readthedocs.io/en/latest/security.html).

Who sets what (verified in source):

| App | Formats written | Source |
|---|---|---|
| KeePass 2.x | `Clipboard Viewer Ignore` = product-name string (option, on by default); when "no persist" option on: `ExcludeClipboardContentFromMonitorProcessing` = bytes `01 00 00 00`, `CanIncludeInClipboardHistory` = `00 00 00 00`, `CanUploadToCloudClipboard` = `00 00 00 00`. Source comment: "The value type is not defined/documented; we store a BOOL/DWORD" | [ClipboardUtil.Windows.cs (mirror)](https://github.com/dlech/KeePass2.x/blob/master/KeePass/Util/ClipboardUtil.Windows.cs) |
| KeePassXC | `ExcludeClipboardContentFromMonitorProcessing` = `"1"`, `CanIncludeInClipboardHistory` = 4 zero bytes, `CanUploadToCloudClipboard` = 4 zero bytes (Qt mime names map to registered formats). No `Clipboard Viewer Ignore` | [src/gui/Clipboard.cpp](https://github.com/keepassxreboot/keepassxc/blob/develop/src/gui/Clipboard.cpp) |
| Bitwarden desktop | via arboard: `exclude_from_cloud()` + `exclude_from_history()` => `CanUploadToCloudClipboard` = DWORD 0 and `CanIncludeInClipboardHistory` = DWORD 0. **Not** `ExcludeClipboardContentFromMonitorProcessing`, not `Clipboard Viewer Ignore` | [arboard_backend.rs](https://github.com/bitwarden/clients/blob/main/apps/desktop/desktop_native/core/src/clipboard/arboard_backend.rs) |
| 1Password | Maintains arboard, which offers `exclude_from_monitoring` (`ExcludeClipboardContentFromMonitorProcessing`), `exclude_from_cloud`, `exclude_from_history`, each written as DWORD 0 | [arboard windows.rs](https://github.com/1Password/arboard/blob/master/src/platform/windows.rs). Which of the three the shipping 1Password app calls: **UNVERIFIED** (closed source) |

Consequence: you must check all four names; checking only `Clipboard Viewer Ignore` misses KeePassXC, Bitwarden and 1Password.

### A3. Delayed rendering, OpenClipboard contention, ignoring own writes

- `OpenClipboard` fails (`ERROR_ACCESS_DENIED`) while any other window has the clipboard open. Retry with a short sleep. Reference values: arboard uses 5 retries x 5 ms ("matches Chromium's implementation"). For a history app that reads right after a change (when the source and other listeners — rdpclip, other managers — are also busy), use more patience: e.g. up to ~10 attempts with 10–50 ms backoff, then give up and wait for the next notification. [arboard windows.rs](https://github.com/1Password/arboard/blob/master/src/platform/windows.rs), [OpenClipboard](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-openclipboard)
- Delayed rendering: source calls `SetClipboardData(fmt, NULL)`; `GetClipboardData` on our side sends it `WM_RENDERFORMAT` and blocks until it answers. A hung source hangs the reader, so read on a dedicated worker thread, never the UI thread, and keep the clipboard open as briefly as possible (copy bytes out, close, then process). `GetClipboardData` may return NULL for an advertised format — skip that format, do not fail the item. [Delayed rendering](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-operations#delayed-rendering)
- Avoiding own writes — combine two mechanisms:
  1. After our own `SetClipboardData` + `CloseClipboard`, record `GetClipboardSequenceNumber()` and ignore the notification carrying that number.
  2. Add a private registered marker format (e.g. `OddClipboard.Internal`, tiny payload such as the history row id). On notification, `IsClipboardFormatAvailable(marker)` => our own write. This survives races the sequence number cannot (CopyQ uses owner mime `application/x-copyq-owner`; Maccy uses type `org.p0deje.Maccy`). [Maccy types](https://github.com/p0deje/Maccy/blob/master/Maccy/Extensions/NSPasteboard.PasteboardType+Types.swift)
- When re-pasting a history item that was originally secret-marked or that we encrypt, re-attach the exclusion formats so Win+V / cloud clipboard do not capture it.

### A4. Formats to preserve; synthesized formats; pitfalls

Store (when present), in the original enumeration order (`EnumClipboardFormats` order is the source's preference order):

- `CF_UNICODETEXT` (13) — canonical text. UTF-16LE, NUL-terminated; trust the NUL, not `GlobalSize`.
- `HTML Format` (registered) — UTF-8 with the `Version/StartHTML/EndHTML/StartFragment/EndFragment` byte-offset header; store bytes verbatim. [HTML Clipboard Format](https://learn.microsoft.com/en-us/windows/win32/dataxchg/html-clipboard-format)
- `Rich Text Format` (registered) — 8-bit RTF bytes.
- Images: `PNG` (registered, raw PNG file bytes — best source of alpha), `CF_DIBV5` (17), `CF_DIB` (8). Read preference `PNG` > `CF_DIBV5` > `CF_DIB`; write `PNG` first then `CF_DIBV5` (arboard: "PNGs tend to have better compatibility on Windows, so it is set first"). [arboard windows.rs](https://github.com/1Password/arboard/blob/master/src/platform/windows.rs)
- `CF_HDROP` (15) — `DROPFILES` struct + double-NUL-terminated path list; store the paths. Pair with `Preferred DropEffect` (registered; DWORD: 1 = COPY, 2 = MOVE i.e. "cut", 4 = LINK). [Shell clipboard formats](https://learn.microsoft.com/en-us/windows/win32/shell/clipboard)
- Optional: `CF_LOCALE`, `Csv`, `UniformResourceLocatorW`, `FileNameW`, and app-private registered formats below a size cap (needed for lossless Excel/Office/Figma round trips).

Auto-synthesized — **do not store if the base format is stored** ([Synthesized Clipboard Formats](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats#synthesized-clipboard-formats)):

| On clipboard | Synthesized on demand |
|---|---|
| `CF_UNICODETEXT` | `CF_TEXT`, `CF_OEMTEXT` (plus `CF_LOCALE`) |
| `CF_TEXT` / `CF_OEMTEXT` | each other, `CF_UNICODETEXT` |
| `CF_DIBV5` | `CF_DIB`, `CF_BITMAP`, `CF_PALETTE` |
| `CF_DIB` | `CF_DIBV5`, `CF_BITMAP`, `CF_PALETTE` |
| `CF_BITMAP` | `CF_DIB`, `CF_DIBV5` |
| `CF_ENHMETAFILE` <-> `CF_METAFILEPICT` | each other |

`EnumClipboardFormats` lists real formats first, synthesized ones after — so you cannot tell from the list alone; apply the table. Never store handle-based formats (`CF_BITMAP`, `CF_PALETTE`, `CF_ENHMETAFILE`, `CF_METAFILEPICT`) as raw bytes — they are GDI handles, not HGLOBAL memory.

Pitfalls:

- **CF_DIB alpha**: a 32-bpp `BI_RGB` DIB's 4th byte is officially unused; some apps put alpha there, some leave 0 (fully transparent if misread). Synthesized `CF_DIBV5`-from-`CF_DIB` (and the reverse) can drop or garble alpha. arboard's `maybe_tweak_header` comment: "Apparently, it's our job as the consumer to do the right thing." Prefer `PNG`; if only DIB, treat all-zero alpha as opaque.
- `CF_DIBV5` with `BI_BITFIELDS`: pixel data offset must account for the header (and, for a 40-byte header + BI_BITFIELDS, three DWORD masks). Rows are bottom-up when height > 0.
- Huge data: check `GlobalSize` before copying; set a per-format and per-item cap (e.g. skip > N MB, keep a thumbnail). Excel/Photoshop can advertise hundreds of MB via delayed rendering — requesting a format forces the source to render it, so only request formats you will store.
- OLE-only formats delivered through `IDataObject` (`FileGroupDescriptorW` / `FileContents`, storage/stream TYMEDs) are not readable with `GetClipboardData` as plain HGLOBAL in all cases (see A6).

### A5. Pasting into the previous window; caret position

- Paste: remember the foreground HWND before showing the popup; make the popup non-activating (`WS_EX_NOACTIVATE`, `MA_NOACTIVATE`) so focus never leaves the target, or restore with `SetForegroundWindow(prev)` and wait until `GetForegroundWindow()==prev` before injecting. Then write the clipboard and `SendInput` Ctrl down, V down, V up, Ctrl up (virtual keys; first release any modifiers the user still holds from the hotkey). Optionally restore the previous clipboard after a delay (the target reads asynchronously — do not restore sooner than a few hundred ms). [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput), [SetForegroundWindow restrictions](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setforegroundwindow)
- **UIPI**: "Applications are permitted to inject input only into applications that are at an equal or lower integrity level." `SendInput` into an elevated window from a medium-IL process is silently dropped (no error code distinguishes it). Options: (a) detect elevation of the target (`OpenProcessToken` on its PID fails / `TokenElevation`) and tell the user "copied — press Ctrl+V"; (b) offer an elevated helper; (c) a signed app with `uiAccess="true"` installed under Program Files bypasses UIPI. [SendInput remarks](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput#remarks)
- Terminals: Windows Terminal binds paste to both Ctrl+V and Ctrl+Shift+V by default (user-removable); classic conhost accepts Ctrl+V when "Ctrl key shortcuts" is on; mintty/PuTTY use Shift+Insert; in-terminal apps (vim, helix) may claim Ctrl+V. Recommended: per-process paste-key table (default Ctrl+V; Shift+Insert for `mintty.exe`, `putty.exe`; Ctrl+Shift+V for WSL-style terminals such as `alacritty.exe`, `wezterm-gui.exe`), user-editable. [Windows Terminal actions](https://learn.microsoft.com/en-us/windows/terminal/customize-settings/actions), [WT tips](https://devblogs.microsoft.com/commandline/windows-terminal-tips-and-tricks). Per-app table contents beyond Windows Terminal: **UNVERIFIED** (from knowledge).
- Caret position, in fallback order:
  1. `GetGUIThreadInfo(threadIdOfForeground, &gti)` -> `gti.hwndCaret` + `gti.rcCaret` (client coords; `ClientToScreen`). Works only for classic Win32 system carets (Notepad, edit controls); `rcCaret` is empty for Chromium/Electron, WPF, UWP, Office. [GetGUIThreadInfo](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getguithreadinfo)
  2. UI Automation: focused element -> `IUIAutomationTextPattern2::GetCaretRange` (or `TextPattern.GetSelection()[0]`) -> `GetBoundingRectangles`. Works in most modern apps and browsers; degenerate (empty) ranges may return no rectangles — expand by one character. [TextPattern2.GetCaretRange](https://learn.microsoft.com/en-us/windows/win32/api/uiautomationclient/nf-uiautomationclient-iuiautomationtextpattern2-getcaretrange)
  3. MSAA: `AccessibleObjectFromWindow(hwndFocus, OBJID_CARET, IID_IAccessible)` -> `accLocation`. Chromium exposes this once accessibility is active. [AccessibleObjectFromWindow](https://learn.microsoft.com/en-us/windows/win32/api/oleacc/nf-oleacc-accessibleobjectfromwindow)
  4. Fallback: mouse cursor position (`GetCursorPos`), else centre of the foreground window's monitor. Clamp to the monitor work area; per-monitor DPI aware (v2).
  Do UIA/MSAA calls on a worker thread with a timeout (~100 ms) — they are cross-process COM and can stall.

### A6. Remote Desktop (rdpclip) and VM quirks

- `rdpclip.exe` (server side) and mstsc (client side) are themselves clipboard listeners/owners that mirror format lists across the channel using **delayed rendering**: remote data is fetched only when someone calls `GetClipboardData`. A history app that eagerly reads every format therefore forces a full network transfer of every copy (slow, and it can block). [MS-RDPECLIP delayed rendering](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-rdpeclip/fa309d1b-8034-44bf-b927-adfc753e69c1), [Why does my shared clipboard not work (pt 2)](https://techcommunity.microsoft.com/blog/microsoft-security-blog/why-does-my-shared-clipboard-not-work-part-2/246465)
- Duplicates/loops: one copy on the far side arrives as a new local clipboard owned by rdpclip/mstsc; re-announcements on reconnect produce repeat notifications with identical content. De-duplicate by content hash, not by notification. If our app runs on both ends, the same item is recorded twice — expected.
- Race: Microsoft documents writes failing while rdpclip enumerates formats; fix is retry-with-sleep (same as A3). Same source as above.
- Files over RDP are **not** `CF_HDROP` with real paths: they are `FileGroupDescriptorW` + `FileContents` (IStream per file, fetched lazily over the channel). Do not read `FileContents` eagerly (multi-GB transfers); store the descriptor names only, or ignore. Such an item cannot be faithfully re-pasted later because the stream source is gone. [Shell clipboard formats](https://learn.microsoft.com/en-us/windows/win32/shell/clipboard#cfstr_filecontents)
- VM guest tools (VMware Tools, VirtualBox, Hyper-V enhanced session = RDP) behave similarly: a host-side helper becomes clipboard owner and re-sets content, sometimes several times, sometimes text-only. Recommended: optional ignore-by-owner-process list (`rdpclip.exe`, `vmtoolsd.exe`, `VBoxTray.exe`) and a size/timeout guard. Exact behaviour of VMware/VirtualBox helpers: **UNVERIFIED**.

---

## B. macOS

### B1. Change detection and pasteboard privacy

- No notification API; poll `NSPasteboard.general.changeCount`. Maccy: "By default, Maccy checks clipboard every 500 ms" (configurable: `defaults write org.p0deje.Maccy clipboardCheckInterval 0.1`), implemented as a repeating `Timer`. Reading `changeCount` is cheap and does not read contents. [Maccy README](https://github.com/p0deje/Maccy/blob/master/README.md), [Clipboard.swift](https://github.com/p0deje/Maccy/blob/master/Maccy/Clipboard.swift)
- Pasteboard privacy API (shipped, macOS 15.4+): `NSPasteboard.accessBehavior` (read-only) with cases `default`, `ask`, `alwaysAllow`, `alwaysDeny`; plus detect methods that inspect without triggering an alert: Swift `detectedPatterns(for:)`, `detectedValues(for:)`, `detectedMetadata(for:)`; ObjC `detectPatternsForPatterns:completionHandler:`, `detectValuesForPatterns:completionHandler:`, `detectMetadataForTypes:completionHandler:`. [NSPasteboard](https://developer.apple.com/documentation/appkit/nspasteboard), [AccessBehavior](https://developer.apple.com/documentation/appkit/nspasteboard/accessbehavior-swift.enum)
- Documented semantics: general pasteboard default is "ask upon programmatic access"; first programmatic read triggers the alert and the app then appears in System Settings > Privacy & Security > "Paste from Other Apps" with Ask / Allow / Deny. Access "both user originated and paste related" is always allowed without alert. The alert's own Allow is one-time; only the Settings toggle grants always-allow. Reset: `tccutil reset Pasteboard <bundle id>`. Apple told developers the alert must not deep-link to Settings; apps should onboard users themselves. [AccessBehavior docs](https://developer.apple.com/documentation/appkit/nspasteboard/accessbehavior-swift.enum), [Michael Tsai roundup](https://mjtsai.com/blog/2025/05/12/pasteboard-privacy-preview-in-macos-15-4/)
- **Enforcement status (as of Dec 2026): not enforced by default.** macOS 15.4–26 only enforced it per app with `defaults write <bundle id> EnablePasteboardPrivacyDeveloperPreview -bool yes`. Per the dated updates/comments on the Tsai post: Sept 2025 — "seems absent in the macOS 26" unless enabled via defaults; Sept 2026 — the preview default "is deprecated and no longer offers any functionality" (macOS 27.2 beta); Dec 2026 — the supporting code is reportedly still present behind a feature flag. These are third-party observations, not Apple statements: treat "Apple may turn it on in a future release" as live risk. **UNVERIFIED** against Apple release notes.
- What happens to a clipboard manager if/when enforced: every background poll-then-read is "programmatic access" => alert on first read, then per-read prompts until the user sets Allow in Settings; with Deny, reads fail/return nothing. `changeCount` polling itself does not prompt. Mitigation to build now: (1) check `accessBehavior` at launch and before reading (guard with `respondsToSelector:` / macOS >= 15.4); if `alwaysDeny`, stop reading and show onboarding pointing to Settings > Privacy & Security > Paste from Other Apps; if `ask`/`default`, explain the upcoming prompt first; (2) read only when `changeCount` changed; (3) never read types you will not store.
- Maccy: its `Clipboard.swift` contains no `accessBehavior`/privacy handling and the README does not mention the prompt; I found no Maccy issue addressing it. So Maccy currently does nothing special. (Absence verified in the two files above; whole-repo absence **UNVERIFIED**.)

### B2. nspasteboard.org markers (exact strings)

Source: [nspasteboard.org](http://nspasteboard.org/). Presence of the type is the signal; the value is irrelevant (arboard writes an empty string).

| Type string | Meaning | Manager action |
|---|---|---|
| `org.nspasteboard.TransientType` | On the pasteboard only momentarily, will be restored/replaced | Do not record, do not display |
| `org.nspasteboard.ConcealedType` | Confidential (passwords) | Do not record (or at minimum mask + never store plaintext) |
| `org.nspasteboard.AutoGeneratedType` | Put there by an app without a user Copy | Do not record in history |
| `org.nspasteboard.source` | String = bundle id of originating app; empty string = unknown | Informational; a history app re-placing old content should set it to the original source (or "") |

Legacy markers to treat the same way:

| Type string | Used by | Treat as |
|---|---|---|
| `com.agilebits.onepassword` | 1Password | Concealed |
| `de.petermaurer.TransientPasteboardType` | Butler, TextExpander | Transient |
| `com.typeit4me.clipping` | TypeIt4Me | Transient |
| `Pasteboard generator type` | Typinator | Transient |

Who writes what: arboard (1Password, Bitwarden desktop) writes `org.nspasteboard.ConcealedType` = "" ([osx.rs](https://github.com/1Password/arboard/blob/master/src/platform/osx.rs)). KeePassXC (Qt) sets mime `application/x-nspasteboard-concealed-type`, which Qt maps to the native type ([Clipboard.cpp](https://github.com/keepassxreboot/keepassxc/blob/develop/src/gui/Clipboard.cpp); CopyQ checks the same mime and says Keychain Access and 1Password use it — [CopyQ security](https://copyq.readthedocs.io/en/latest/security.html)). Maccy always ignores transient/concealed/autoGenerated and lists `com.agilebits.onepassword` among default ignored types ([README](https://github.com/p0deje/Maccy/blob/master/README.md)). Maccy also defines `x.nspasteboard.ModifiedType` and its own `org.p0deje.Maccy` self-marker ([types](https://github.com/p0deje/Maccy/blob/master/Maccy/Extensions/NSPasteboard.PasteboardType+Types.swift)).

### B3. Pasting into the frontmost app; caret position

- Maccy's paste: build `CGEvent` key down/up for V with `.maskCommand` (flags OR `0x000008`), `CGEventSource(.combinedSessionState)`, suppress local keyboard events briefly, post to `.cgSessionEventTap`; handles layouts where Cmd switches to QWERTY. [Clipboard.swift](https://github.com/p0deje/Maccy/blob/master/Maccy/Clipboard.swift)
- Posting keyboard events to other apps requires the Accessibility (TCC) grant. Check `AXIsProcessTrustedWithOptions(NULL)` (Maccy does exactly this, no prompt option — [Accessibility.swift](https://github.com/p0deje/Maccy/blob/master/Maccy/Accessibility.swift)); request with options `{kAXTrustedCheckOptionPrompt: true}`, which shows the system dialog pointing to System Settings > Privacy & Security > Accessibility; poll until granted. [AXIsProcessTrustedWithOptions](https://developer.apple.com/documentation/applicationservices/1459186-axisprocesstrustedwithoptions). `CGPreflightPostEventAccess` / `CGRequestPostEventAccess` are the event-posting-specific equivalents — [docs](https://developer.apple.com/documentation/coregraphics/cgrequestposteventaccess()) (**UNVERIFIED** whether they grant anything narrower in practice).
- Without Accessibility: writing the pasteboard and reading `changeCount`/contents works; synthetic Cmd+V does not (silently dropped). Fallback UX: "copied — press Cmd+V". AppleScript `System Events keystroke` needs the same Accessibility grant plus Automation. (From knowledge.)
- TCC grants are keyed to the code signature: ad-hoc/unsigned builds lose Accessibility on every rebuild/update (same root cause as the keychain behaviour in D). [Apple DTS thread](https://developer.apple.com/forums/thread/795739)
- From P/Invoke: `AXIsProcessTrustedWithOptions` is in ApplicationServices; build the options CFDictionary with `kAXTrustedCheckOptionPrompt` (exported CFString symbol — resolve with `dlsym`).
- Caret position: `AXUIElementCreateSystemWide()` -> `kAXFocusedUIElementAttribute` -> `kAXSelectedTextRangeAttribute` (AXValue CFRange) -> `AXUIElementCopyParameterizedAttributeValue(el, kAXBoundsForRangeParameterizedAttribute, range)` -> AXValue CGRect in top-left-origin global coords (flip Y for AppKit). Zero-length ranges often return an empty/zero rect: retry with length 1 (or the previous character). Electron/Chromium expose AX text only after `AXManualAccessibility`/`AXEnhancedUserInterface` is set on the app element. Fallbacks: focused element's `kAXPositionAttribute`+`kAXSizeAttribute`, then mouse location, then screen centre. [kAXBoundsForRangeParameterizedAttribute](https://developer.apple.com/documentation/applicationservices/kaxboundsforrangeparameterizedattribute), [kAXSelectedTextRangeAttribute](https://developer.apple.com/documentation/applicationservices/kaxselectedtextrangeattribute). Chromium detail: **UNVERIFIED** (from knowledge).

### B4. Types to preserve

- Maccy stores: `public.file-url`, `public.html`, `public.png`, `public.rtf`, `public.utf8-plain-text`, `public.tiff` (also knows `public.heic`, `public.jpeg`). It refuses to persist `dyn.*` types, `com.microsoft.ole.source.*`, `com.apple.webarchive`, `Apple Web Archive pasteboard type`, and drops `com.adobe.pdf` for Word link pairs. [Clipboard.swift](https://github.com/p0deje/Maccy/blob/master/Maccy/Clipboard.swift), [types](https://github.com/p0deje/Maccy/blob/master/Maccy/Extensions/NSPasteboard.PasteboardType+Types.swift)
- Iterate `pasteboardItems` (multiple items = multiple files/objects) and store per item: type -> data. Re-paste by writing one `NSPasteboardItem` per stored item. Many apps put several files as several items each with `public.file-url`; legacy `NSFilenamesPboardType` is a single plist array.
- Images: many apps provide only `public.tiff`; store PNG if present, else convert TIFF -> PNG for storage and offer both on re-paste. Useful extras for fidelity: `org.chromium.source-url`, `com.apple.WebKit.custom-pasteboard-data`, `org.chromium.web-custom-data`.
- Set `org.nspasteboard.source` when re-placing content, plus our own marker type to recognise our writes.

### B5. Universal Clipboard

- Items arriving via Handoff carry type `com.apple.is-remote-clipboard`. Reading such an item can block while data is fetched from the other device — read off the main thread. Maccy does not ignore these by default; README tells users to add `com.apple.is-remote-clipboard` to ignored types if wanted. [nspasteboard.org](http://nspasteboard.org/), [Maccy README](https://github.com/p0deje/Maccy/blob/master/README.md)
- To keep our own writes off other devices, write with `NSPasteboard.prepareForNewContents(with: .currentHostOnly)`. [docs](https://developer.apple.com/documentation/appkit/nspasteboard/preparefornewcontents(with:))

---

## C. Linux

### C1. X11

- Monitor: `XFixesSelectSelectionInput(dpy, win, XA_CLIPBOARD, XFixesSetSelectionOwnerNotifyMask | XFixesSelectionWindowDestroyNotifyMask | XFixesSelectionClientCloseNotifyMask)` (and `PRIMARY` if wanted); handle `XFixesSelectionNotify`. No polling. [XFixes protocol](https://www.x.org/releases/current/doc/fixesproto/fixesproto.txt)
- Read: `XConvertSelection(CLIPBOARD, TARGETS, prop, win)` -> `SelectionNotify` -> `XGetWindowProperty` gives an atom list; then convert each wanted target (`UTF8_STRING`, `text/plain;charset=utf-8`, `text/html`, `image/png`, `text/uri-list`, `x-special/gnome-copied-files`). Skip meta targets `TARGETS`, `MULTIPLE`, `TIMESTAMP`, `SAVE_TARGETS`. [ICCCM 2](https://x.org/releases/X11R7.6/doc/xorg-docs/specs/ICCCM/icccm.html#peer_to_peer_communication_by_means_of_selections)
- INCR: if the returned property type is `INCR`, delete the property, then on each `PropertyNotify(PropertyNewValue)` read+delete a chunk until a zero-length chunk. As owner, you must use INCR for data larger than about a quarter of `XMaxRequestSize` (commonly ~256 KB-ish chunks). [ICCCM 2.7.2](https://x.org/releases/X11R7.6/doc/xorg-docs/specs/ICCCM/icccm.html#incr_properties)
- Persistence: X selections live in the owner; when it exits the content is gone. A manager must (a) eagerly fetch content on each change and (b) take ownership (`XSetSelectionOwner`) when the owner disappears (owner == None / window-destroy notify) and serve requests itself, including `TARGETS` and `MULTIPLE`. The freedesktop `CLIPBOARD_MANAGER` selection + `SAVE_TARGETS` protocol lets exiting apps hand data to the manager. [clipboard-manager spec](https://www.freedesktop.org/wiki/ClipboardManager/)
- Secret hint: target/atom `x-kde-passwordManagerHint` whose data is the ASCII bytes `secret` (see C4).
- Paste: `XTestFakeKeyEvent` (XTest extension) Ctrl+V into the focused window; Shift+Insert or Ctrl+Shift+V for terminals. Works without permission on X11. [XTest](https://www.x.org/releases/X11R7.7/doc/libXtst/xtestlib.html)
- Own-write detection: add a private target (e.g. `application/x-oddclipboard-owner`) to what we offer, or simply compare `XGetSelectionOwner` with our window.

### C2. Wayland data-control support (late 2026)

Support matrix from [wayland.app ext-data-control-v1](https://wayland.app/protocols/ext-data-control-v1) and [wlr-data-control-unstable-v1](https://wayland.app/protocols/wlr-data-control-unstable-v1) (compositor versions as listed there):

| Compositor | ext-data-control-v1 | wlr-data-control-unstable-v1 |
|---|---|---|
| **Mutter / GNOME (51)** | **no** | **no** |
| KWin / Plasma (6.7) | yes | **no (removed)** |
| Sway 1.11 (wlroots) | yes | yes |
| Hyprland 0.57 | yes | yes |
| COSMIC 1.11 | yes | yes |
| niri 26.04 | yes | yes |
| labwc, river, Jay, phoc, Qtile, Treeland | yes | yes |
| Wayfire 0.9 | no | yes |
| Mir 2.26 | yes | no |
| Weston, Cage, gamescope, Muffin (Cinnamon) | no | no |

Implement **both** protocols, prefer `ext_data_control_manager_v1`, fall back to `zwlr_data_control_manager_v1` (needed for Wayfire and older wlroots/KDE). wayland.app marks the wlr protocol deprecated in favour of ext.

**KDE Plasma (verified chain):**
- wlr-data-control since Plasma 5.20; ext-data-control added in **Plasma 6.4** (both served); wlr-data-control **dropped in Plasma 6.5** (ext only). Commit refs collected in a third-party research note: [seam linux-clipboard.md](https://github.com/aveterosystems/seam/blob/research/linux-clipboard/research/linux-clipboard.md); corroborated by KDE dev David Edmundson: "We support ext_data_control_manager_v1 which is the newer standardised version of the wlroots data-control protocol" ([bug 513822](https://bugs.kde.org/show_bug.cgi?id=513822)), and by the 6.5 breakage of CopyQ ("That's a copyq bug", [bug 510176](https://bugs.kde.org/show_bug.cgi?id=510176)) and `wl-paste --watch`.
- So on Plasma 6.4+ an unsandboxed ext-data-control client gets change events and can read/write without focus or prompt. Plasma <= 6.3 needs the wlr protocol.
- Upcoming restriction: a KWin master commit (2026-09) adds `ext_data_control_manager_v1` to the interfaces hidden from **sandboxed** (Flatpak) clients; shipping release **UNVERIFIED** (the note guesses 6.9). Ship unsandboxed (deb/rpm/AppImage/tarball) or plan for the portal. [same note](https://github.com/aveterosystems/seam/blob/research/linux-clipboard/research/linux-clipboard.md)
- XWayland on KWin is **not** a workaround: KWin deliberately does not deliver Wayland-origin selection changes to unfocused X11 clients ("It's definitely intentional"). [bug 470175](https://bugs.kde.org/show_bug.cgi?id=470175)

**GNOME / Mutter (47, 48, 49, 50, 51): no data-control protocol at all.** Requests closed: [mutter#3941](https://gitlab.gnome.org/GNOME/mutter/-/issues/3941) (ext-data-control), #4333, #1602 (maintainer reasoning not read — GitLab blocked the fetch; **UNVERIFIED**). A native Wayland client only receives selection offers and may set the selection while it has keyboard focus. Real options, best first:

1. **XWayland client (recommended default on GNOME).** Mutter mirrors the Wayland clipboard to the X11 `CLIPBOARD` selection in both directions with no focus check, so a windowless X11 client gets `XFixesSelectionNotify` for every change (including copies in native Wayland apps), can read, and can own the selection while unfocused. Evidence: KWin dev Vlad Zahorodnii: "mutter doesn't check whether the client is focused unlike kwin or sway" ([bug 470175](https://bugs.kde.org/show_bug.cgi?id=470175)); measured on GNOME 46 / Ubuntu 24.04 by [safepaste-linux](https://github.com/amigoun/safepaste-linux) ("XFIXES delivers a `SetSelectionOwnerNotify` for every change"; an unmapped window can read and own); source reading of `src/x11/meta-x11-selection.c` in the seam note. Not re-tested by anyone I could find on GNOME 47/48/49 specifically — **UNVERIFIED for 47–49**, but no report of a behaviour change, and GNOME 49 removed only the X11 *session*, not XWayland. Limits: the X11 selection owner is always Mutter's proxy window (cannot identify the source app; polling the owner id is useless — rely on XFixes); XWayland must be installed and running (on-demand start by a windowless autostart client: **UNVERIFIED**); a Flatpak needs `--socket=x11`; our own owner loop must not block while it is also reading (deadlock noted by safepaste). This is the same X11 backend as C1, so it costs no extra code: on GNOME Wayland, set up the X11 connection via `DISPLAY` even though `WAYLAND_DISPLAY` is set.
2. **GNOME Shell extension companion.** Inside the shell, `global.display.get_selection()` (`Meta.Selection`) emits `owner-changed` and `St.Clipboard` reads/writes; this is how Clipboard Indicator, Pano and GSConnect work (GSConnect exports it over D-Bus from `src/shell/clipboard.js`). Fully reliable, but a second deliverable in JS that must be re-validated every GNOME release, reviewed on extensions.gnome.org, installed by the user, and its D-Bus surface needs access control. [GSConnect](https://github.com/GSConnect/gnome-shell-extension-gsconnect), [Clipboard Indicator](https://github.com/Tudmotu/gnome-shell-extension-clipboard-indicator), seam note above.
3. **XDG Clipboard portal** (`org.freedesktop.portal.Clipboard`) — only inside a RemoteDesktop (or active InputCapture) session: `CreateSession` -> `SelectDevices` -> `RequestClipboard` -> `Start` (consent dialog; `restore_token` with `persist_mode=2` can skip it later) -> `SelectionOwnerChanged` / `SelectionRead` / `SetSelection`. Available with xdg-desktop-portal >= 1.18 and xdg-desktop-portal-gnome >= 45; KDE backend from Plasma 6.4. Downside: GNOME shows the screen-sharing/remote-control indicator for as long as the session lives (inferred from source in the seam note — **UNVERIFIED** in practice). Poor UX for an always-on manager, but it is the same session we would need for keyboard injection (C3). [Clipboard portal](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.Clipboard.html)
4. **Poll with focus** (native Wayland): read `wl_data_device` selection only when our own window gains focus. Captures at most the latest item; misses everything in between. Last resort. Mutter gives an unfocused GTK client an empty clipboard rather than an error ([safepaste](https://github.com/amigoun/safepaste-linux)).

Backend selection order: ext-data-control -> wlr-data-control -> (GNOME/Mutter: X11 via XWayland) -> extension D-Bus if installed -> focus-polling.

### C3. Wayland paste into other apps; global shortcut

| Method | GNOME | KDE Plasma | wlroots/Hyprland/niri/COSMIC | Prompt |
|---|---|---|---|---|
| `zwp_virtual_keyboard_v1` (what `wtype` uses) | **no** | **no** | yes | none |
| RemoteDesktop portal (`NotifyKeyboardKeycode/Keysym`, or `ConnectToEIS` + libei, portal v2) | yes | yes | depends on portal backend (xdg-desktop-portal-wlr: no; Hyprland/COSMIC: **UNVERIFIED**) | system "allow remote control" dialog at `Start`; `persist_mode` + `restore_token` (v2) avoid repeats |
| `ydotool` / own `/dev/uinput` device | works | works | works | none, but needs write access to `/dev/uinput` (root, udev rule or `input` group) and a daemon; kernel-level keycodes, layout-dependent |
| XTest via XWayland | only into X11 windows | only into X11 windows | only into X11 windows | none |

Sources: [virtual-keyboard support table](https://wayland.app/protocols/virtual-keyboard-unstable-v1), [RemoteDesktop portal](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.RemoteDesktop.html) (`types` bitmask keyboard=1, pointer=2, touch=4; `persist_mode` 0/1/2; restore tokens are single-use — store the new one returned by each `Start`; `ConnectToEIS` is "the recommended input method", once per session, after which `Notify*` errors), [wtype](https://github.com/atx/wtype), [ydotool](https://github.com/ReimuNotMoe/ydotool).

- For a pure .NET app the D-Bus `NotifyKeyboardKeycode` path avoids a libei native dependency; it is functional on GNOME and KDE (deprecation in favour of EIS-only: **UNVERIFIED**). Exact first GNOME/Plasma versions with `ConnectToEIS` (believed GNOME 45 / Plasma 6.1): **UNVERIFIED**.
- Practical recommendation: default on Wayland = "copy to clipboard and close; user presses Ctrl+V"; auto-paste opt-in using virtual-keyboard where available, else the RemoteDesktop portal (with stored restore token), else uinput if the user set it up.
- Focus: on Wayland we cannot re-focus the previous window ourselves; closing/hiding our popup returns focus to it on all major compositors, after which keys can be injected (add a short delay).
- Caret position: no cross-app API on Wayland (no global coordinates). Show at pointer/centre, or use a layer-shell surface on wlroots compositors; on X11 use `_NET_ACTIVE_WINDOW` geometry or AT-SPI `Text.GetCharacterExtents` (AT-SPI on Wayland returns window-relative coords). **UNVERIFIED** (from knowledge).

Global shortcut — `org.freedesktop.portal.GlobalShortcuts` ([spec](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.GlobalShortcuts.html)): `CreateSession` -> `BindShortcuts` (id, description, optional `preferred_trigger`; the user/desktop decides the real trigger) -> `Activated`/`Deactivated` signals; `ConfigureShortcuts` in v2.
- **GNOME: supported since GNOME 48** ("fully supported in GNOME 48" — [GNOME 48 developer notes](https://release.gnome.org/48/developers/), [TWIG #189](https://thisweek.gnome.org/posts/2025/02/twig-189)); shows a consent dialog on first bind; user edits/revokes in Settings. GNOME 47 and older: no portal -> ask the user to add a custom keyboard shortcut in GNOME Settings that runs `oddclipboard --show` (single-instance IPC).
- **KDE: supported** (reported since Plasma 5.27; KDE lists shortcuts in System Settings; dialog behaviour varies by version — exact first version **UNVERIFIED**). Hyprland: via xdg-desktop-portal-hyprland. Sway/wlroots: no portal support -> user binds a compositor key to our CLI.
- Unsandboxed apps should call `org.freedesktop.host.portal.Registry.Register(app_id)` before any other portal call so the portal has a stable app id matching our `.desktop` file (otherwise it derives one from the systemd scope and shortcuts get odd names / fail to persist). Requires a recent xdg-desktop-portal (reported >= 1.20, **UNVERIFIED**). [Registry docs](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.host.portal.Registry.html), [GNOME blog: portals with unsandboxed apps](https://blogs.gnome.org/ignapk/?p=69)
- X11 sessions and XWayland: `XGrabKey` works on real X11; under Wayland an X11 key grab only fires while an XWayland window is focused — not usable as a global hotkey.

### C4. Password hint on Linux

- Convention (no freedesktop spec): the selection offers an extra MIME type/target **`x-kde-passwordManagerHint`** whose data is the ASCII string **`secret`**. Compare the value; do not rely on presence alone (Klipper and GPaste compare against `secret`).
- Setters (verified in source): KeePassXC — `mime->setData("x-kde-passwordManagerHint", QByteArrayLiteral("secret"))` ([Clipboard.cpp](https://github.com/keepassxreboot/keepassxc/blob/develop/src/gui/Clipboard.cpp)); arboard `exclude_from_history()` — `KDE_EXCLUSION_MIME = "x-kde-passwordManagerHint"`, `KDE_EXCLUSION_HINT = b"secret"` on both X11 and data-control backends ([linux/mod.rs](https://github.com/1Password/arboard/blob/master/src/platform/linux/mod.rs)), used by Bitwarden desktop ([arboard_backend.rs](https://github.com/bitwarden/clients/blob/main/apps/desktop/desktop_native/core/src/clipboard/arboard_backend.rs)) and maintained by 1Password (1Password app's actual call **UNVERIFIED**, closed source); `wl-copy --sensitive`; Firefox (private windows/logins) and KDE Wallet per the seam note and CopyQ docs.
- Readers: Klipper skips such entries (since 2018, [D12539](https://phabricator.kde.org/D12539)); GPaste has a sensitive-mime check; CopyQ ignores when value is `secret` ([docs](https://copyq.readthedocs.io/en/latest/security.html)); KDE Connect skips unless "send passwords" is enabled.
- wl-clipboard: `wl-paste --watch cmd` sets env `CLIPBOARD_STATE` for the command to `data`, `nil`, `clear` or `sensitive`; "sensitive" is set only when `x-kde-passwordManagerHint` is among the offered MIME types (man page notes wl-clipboard never actually sets `clear`). Watch mode "requires a compositor that supports the wlroots data-control protocol" (so it fails on GNOME, and on Plasma >= 6.5 unless the wl-clipboard build has ext-data-control support). [wl-clipboard.1](https://github.com/bugaevc/wl-clipboard/blob/master/data/wl-clipboard.1)
- cliphist: `switch os.Getenv("CLIPBOARD_STATE") { case "sensitive": /* skip */ case "clear": deleteLast default: store }` — i.e. it drops sensitive items purely via that env var; also has max-store-size, min-length and dedupe. [cliphist.go](https://github.com/sentriz/cliphist/blob/master/cliphist.go)
- There is no Linux equivalent of macOS Transient/AutoGenerated markers.

### C5. Key storage on Linux

- Secret Service API over D-Bus: bus name `org.freedesktop.secrets`, path `/org/freedesktop/secrets`, interfaces `org.freedesktop.Secret.Service` / `.Collection` / `.Item`. Flow: `OpenSession("plain" or "dh-ietf1024-sha256-aes128-cbc-pkcs7")` -> `ReadAlias("default")` -> `Unlock` (may return a Prompt object to drive) -> `SearchItems` / `CreateItem(attributes, secret, replace=true)`. Implemented by GNOME Keyring, KWallet (ksecretd, Plasma 6), KeePassXC, oo7. Usable from .NET with Tmds.DBus — no native dependency. [Secret Service spec](https://specifications.freedesktop.org/secret-service/latest/)
- Failure modes: no provider on the bus (minimal WMs, headless, some sway setups), locked collection with no prompter, auto-login sessions where the keyring is not unlocked.
- Fallbacks seen in the wild: Chromium/Electron `safeStorage` falls back to a "basic_text" backend with a hard-coded key (effectively obfuscation) and reports the backend so apps can warn ([Electron safeStorage](https://www.electronjs.org/docs/latest/api/safe-storage)). Recommended for us: random 32-byte key in `$XDG_STATE_HOME/oddclipboard/key` (0600, directory 0700) with a visible "history is not protected by a keyring" notice, or an optional user passphrase (Argon2id/PBKDF2) — never a hard-coded key.

---

## D. Key storage and AEAD

**Windows — DPAPI.** `ProtectedData.Protect(key, optionalEntropy, DataProtectionScope.CurrentUser)` (NuGet `System.Security.Cryptography.ProtectedData`, Windows-only; throws `PlatformNotSupportedException` elsewhere). Blob is bound to the user's logon credentials/master key; any process running as that user can unprotect it (optional entropy only obfuscates). Store the wrapped blob in `%LOCALAPPDATA%`. Roams with roaming profiles/AD; lost if the user profile is reset by an admin password reset without the old password. [ProtectedData](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata), [CryptProtectData](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata)

**macOS — Keychain.** `SecItemAdd` with `kSecClassGenericPassword`, `kSecAttrService`, `kSecAttrAccount`, `kSecValueData`; read with `SecItemCopyMatching`.
- Without entitlements (i.e. not signed with a real team identity) the item goes to the **file-based login keychain**, protected by an ACL that references the creating app by its code-signing *designated requirement*. [TN3137: On Mac keychain APIs and implementations](https://developer.apple.com/documentation/technotes/tn3137-on-mac-keychain-apis-and-implementations)
- **Ad-hoc signed / unsigned apps:** the designated requirement is tied to the exact build (cdhash), so after every update the new binary no longer matches the ACL and macOS shows the "wants to use your confidential information stored in ... in your keychain" password prompt again; "Always Allow" lasts only until the next build. Apple DTS: with ad hoc signing "macOS is unable to track the code's identity". [TN3127: Inside Code Signing: Requirements](https://developer.apple.com/documentation/technotes/tn3127-inside-code-signing-requirements), [DTS forum thread](https://developer.apple.com/forums/thread/734689)
- Fix: sign with a stable Developer ID identity (DR stays constant across versions -> no re-prompt). The data-protection keychain (`kSecUseDataProtectionKeychain`) requires a `keychain-access-groups`/application-identifier entitlement, hence a provisioning profile / real signing — not available to ad-hoc builds (TN3137).
- If we ship ad-hoc/unsigned: either accept one prompt per update, or use a 0600 key file in `~/Library/Application Support/<app>/` (documented as weaker) and switch to Keychain when properly signed. The same signature instability also resets the Accessibility grant (B3).

**Linux — Secret Service**, see C5.

**AEAD in .NET 9 without native deps** ([Cross-platform cryptography in .NET](https://learn.microsoft.com/en-us/dotnet/standard/security/cross-platform-cryptography#authenticated-encryption)):

| Algorithm | Windows | Linux | macOS |
|---|---|---|---|
| `AesGcm` | yes | yes (OpenSSL) | yes (CryptoKit) |
| `ChaCha20Poly1305` | Windows 10 build 20142+ only | OpenSSL 1.1.0+ | yes |
| `AesCcm` | yes | yes | **no** (OpenSSL path removed in .NET 10) |

- **Choose `AesGcm` with a 256-bit key, 12-byte nonce, 16-byte tag.** It is the only AEAD available on all three with no version caveats. Constraints: only 96-bit nonces are supported; on Apple platforms the tag must be exactly 16 bytes; always pass the tag size to the constructor (`new AesGcm(key, tagSizeInBytes: 16)` — the size-less constructor is obsolete since .NET 8). Check `AesGcm.IsSupported` at startup.
- `ChaCha20Poly1305` fails on Windows 10 builds older than 20142 (i.e. most Windows 10 releases; fine on Windows 11) — use only behind `ChaCha20Poly1305.IsSupported`.
- Nonce handling with GCM: random 96-bit nonces are safe up to ~2^32 messages per key; for per-row encryption generate a fresh random nonce per write and store `nonce || ciphertext || tag`; bind row id / column name as associated data. Consider per-database data key wrapped by the OS-protected master key so rotation is cheap. (Standard guidance — NIST SP 800-38D; from knowledge.)
- Encrypting row payloads with `AesGcm` keeps SQLite itself unencrypted (metadata, timestamps and FTS indexes stay plaintext). Whole-file encryption needs SQLCipher / SQLite3 Multiple Ciphers, which is a native dependency. [Microsoft.Data.Sqlite encryption](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/encryption)

---

## Open items / not verified

- Mutter XWayland unfocused clipboard access on GNOME 47/48/49/50/51 by direct test (evidence is GNOME 46 measurement + source reading + KWin developer statement).
- Whether XWayland auto-starts for a windowless autostart X client on current GNOME.
- Maintainer rationale in mutter#3941 (GitLab blocked automated fetch).
- KWin release that hides ext-data-control from sandboxed clients.
- First GNOME/Plasma versions supporting `ConnectToEIS`; RemoteDesktop portal backends on Hyprland/COSMIC/niri.
- 1Password's actual marker formats on Windows/Linux (closed source; only arboard's capabilities verified).
- Apple's plan/timeline for enforcing pasteboard privacy.
- VMware/VirtualBox clipboard helper specifics; terminal paste-key table beyond Windows Terminal.
