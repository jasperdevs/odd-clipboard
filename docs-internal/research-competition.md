# OddClipboard: competition study

Researched 2026-12-24. Every claim links to the page it came from. "(unverified)" means a single or third-party source. Reddit threads could not be reached through search, so user voice comes from GitHub issues, Hacker News, SourceForge reviews, forums and vendor docs. Installer sizes were read from each project's latest GitHub release.

## Windows

| App | Price / license | Size | Praised | Complaints |
|---|---|---|---|---|
| Win+V (built in) | Free | n/a | Zero install, opens without stealing focus | 25 entries, 4 MB per item, only text/HTML/bitmap, wiped on restart unless pinned ([Microsoft](https://support.microsoft.com/en-us/windows/using-the-clipboard-30375039-ce71-9fe4-5b30-21b7aab6b13f)); no search; Delete key bug ([Tech Community](https://techcommunity.microsoft.com/discussions/windows11/clipboard-history-does-not-recognize-the-delete-key-on-windows-11/3741541)) |
| Ditto | Free, GPL-3.0 ([repo](https://github.com/sabrogden/Ditto)) | 5.5 MB setup, 4.9 MB portable | 4.6/5 from 145 ratings; pastes into the previous window; LAN sharing; popup at caret, cursor or last position ([DeepWiki](https://deepwiki.com/sabrogden/Ditto/1.2-features), unverified) | No database encryption: three open requests (#88, #171, #986), plus no fuzzy search and settings stuck in the registry ([issues](https://github.com/sabrogden/Ditto/issues?q=is%3Aissue+sort%3Areactions-%2B1-desc)); firewall prompt scares users; many settings ([reviews](https://www.sourceforge.net/projects/ditto-cp/reviews)); "looks basic" ([KDE forum](https://discuss.kde.org/t/clipboard-manager-spectacle/6919)) |
| CopyQ | Free, GPL-3.0 ([repo](https://github.com/hluk/CopyQ)) | 18.3 MB setup | Scripting, any format, cross-platform, image previews ([HN](https://news.ycombinator.com/item?id=31867121)) | Showing the window steals focus and can abort renames or dismiss menus ([known issues](https://copyq.readthedocs.io/en/latest/known-issues.html)); "Unlimited history" still open (#510) |
| ClipboardFusion | Free tier; Pro $19 per machine, $29 household, lifetime ([pricing](https://www.clipboardfusion.com/Purchase)) | not found | Macros, optional online sync | Sync runs through the vendor's online service ([AlternativeTo](https://alternativeto.net/software/clipboardfusion/about), unverified) |
| ClipClip / Clipdiary | ClipClip free for personal use ([pricing](https://clipclip.com/pricing)); Clipdiary free personal licence, paid $39.99 ([site](https://clipdiary.com/register)) | not found | ClipClip has a built-in editor ([gHacks](https://www.ghacks.net/2020/03/13/clipclip-is-a-freeware-clipboard-monitoring-tool-that-has-a-built-in-text-and-image-editor/)) | Closed source; commercial use needs a paid licence |
| PowerToys Advanced Paste | Free, part of PowerToys | n/a | Paste as plain text, Markdown, JSON, local OCR ([docs](https://learn.microsoft.com/en-us/windows/powertoys/advanced-paste)) | A paste transformer, not a history store: it only shows the Windows history. AI needs an API key or local model |

## macOS

| App | Price / license | Size | Praised | Complaints |
|---|---|---|---|---|
| Maccy | Free, MIT, 22.8k stars ([repo](https://github.com/p0deje/Maccy)) | 5.0 MB | Fast, keyboard-first, native; ignores concealed/transient types and 1Password by default | Top issue (#384, 74 thumbs-up, open since 2022): memory grows to hundreds of MB, 5.6 GiB reported in Nov 2026 ([issue](https://github.com/p0deje/Maccy/issues/384)); slow popup with large clips (#1080); wants unlimited history (#310), multi-paste (#239), sync (#182) ([issues](https://github.com/p0deje/Maccy/issues?q=is%3Aissue+sort%3Areactions-%2B1-desc)); database not encrypted ([dev.to](https://dev.to/alokt/macos-clipboard-history-what-gets-logged-what-leaks-and-how-to-audit-it-4knj), unverified) |
| Raycast | Free; longer retention is Pro | n/a | Free with the launcher; text, images, files, links, colours; pastes to the active app; Passwords and Keychain excluded by default ([manual](https://manual.raycast.com/clipboard-history)) | Free tier caps history at 3 months; "overkill" if you only want a clipboard ([Product Hunt](https://www.producthunt.com/p/general/best-clipboard-manager-for-mac)) |
| Paste | $3.99/mo, $29.99/yr, $89.99 lifetime ([App Store](https://apps.apple.com/app/paste-clipboard-manager/id967805235)) | not found | Most polished visual UI, iCloud sync | "Very disappointed they switched to a subscription"; misses copies; iCloud sync on by default ([HN](https://news.ycombinator.com/item?id=31867121)) |
| Pastebot 3 | $39 direct, or $2.99/mo, $24.99/yr ([9to5Mac](https://9to5mac.com/guides/pastebot/)) | not found | Paste filters that transform text | Needs macOS 26; no upgrade path for old buyers ([MPU](https://talk.macpowerusers.com/t/pastebot-alternative-no-upgrade-offered-for-previous-version-mas/46263)) |
| Alfred | Powerpack £40, £70 with lifetime upgrades ([shop](https://www.alfredapp.com/shop/)) | n/a | Per-app ignore list; one long-lived purchase | Retention 24 h to 3 months; off by default ([dev.to](https://dev.to/alokt/macos-clipboard-history-what-gets-logged-what-leaks-and-how-to-audit-it-4knj), unverified) |
| Clipy | Free, open source ([repo](https://github.com/Clipy/Clipy)) | 14.1 MB | Simple menu, snippets | Little user discussion found; v1.4.2 dated Nov 2026 |
| PastePal / CleanClip | PastePal free + Pro one-time, A$22.99 ([App Store](https://apps.apple.com/au/app/id1503446680?l=en-au)); CleanClip $19.99 ([App Store](https://apps.apple.com/us/app/cleanclip/id6463153747?mt=12)) | not found | One-time purchase | No user complaints found |
| Spotlight (macOS 26) | Free, built in | n/a | "Enough for many people" ([MacObserver](https://www.macobserver.com/wwdc/macos-tahoe-solves-the-clipboard-problem-mac-users-have-had-for-years/)); retention configurable since 26.1 ([MacRumors](https://www.macrumors.com/2025/11/04/more-spotlight-clipboard-settings-macos-26-1/)) | Off by default, plain text only, no pinning, no lock, no per-app exclusions, no direct hotkey ([dev.to, written by a competitor](https://dev.to/jrw0ng/macos-tahoe-has-built-in-clipboard-history-heres-what-its-still-missing-for-developers-2026-4eko)) |

## Linux

| App | Price / license | Praised | Complaints |
|---|---|---|---|
| CopyQ | Free, GPL-3.0; 43.9 MB AppImage | Works on KDE, Sway, Hyprland natively | GNOME needs a shell extension that does not work from Flatpak or AppImage; mouse position and modifier queries "do not work on Wayland"; pasting needs an extra command ([known issues](https://copyq.readthedocs.io/en/latest/known-issues.html)); "Support for Wayland" is its most-discussed issue ([issues](https://github.com/hluk/CopyQ/issues?q=is%3Aissue+sort%3Areactions-%2B1-desc)) |
| GPaste | Free, BSD-2 ([repo](https://github.com/Keruspe/GPaste)) | Password items shown by name, with a timeout | Extension broke on GNOME 49 ([Red Hat bug](https://bugzilla.redhat.com/show_bug.cgi?id=2408828)) |
| Klipper (KDE) | Free, built in | Built in, Meta+V | Entries not reliably copied ([bug 496833](https://bugs.kde.org/show_bug.cgi?id=496833)); popup no longer under the mouse ([bug 482076](https://bugs.kde.org/show_bug.cgi?id=482076)); hangs proportional to history size ([bug 493425](https://bugs.kde.org/show_bug.cgi?id=493425)) |
| Clipboard Indicator | Free, MIT, 2M+ downloads ([repo](https://github.com/Tudmotu/gnome-shell-extension-clipboard-indicator)) | Pins, private mode, regex search | "Copying large images causes a short freeze"; "Pasting via menu doesn't work for every application" |
| Pano | Free, GPL-2.0 ([repo](https://github.com/oae/gnome-shell-pano)) | Rich visual previews | "No longer maintained"; 104 open issues; needs libgda |
| cliphist | Free, GPL-3.0 ([repo](https://github.com/sentriz/cliphist)) | Byte-for-byte, pipes into any picker | No UI of its own; needs wl-clipboard and a picker; 750 items, 5 MB each by default |
| Clipse | Free, MIT ([repo](https://github.com/savedra1/clipse)) | Terminal UI, images, pins, fuzzy filter | Auto-paste on Wayland may need `/dev/uinput` permission |
| Diodon | Free, GPL-2.0 ([repo](https://github.com/diodon-dev/diodon)) | Unity integration | "Low maintenance mode"; no Wayland statement |

GNOME ships no clipboard history, and users report that "many clipboard managers did break at GNOME 50" ([GNOME Discourse](https://discourse.gnome.org/t/how-come-gnome-does-not-have-a-clipboard-manager/37904)).

## Cross-platform

- **EcoPaste**: free, Apache-2.0, 7.8k stars. Version 2 (Dec 2026) is a native rewrite in Go; Linux support arrived in v2.2.0 on 2026-12-23. No account, sync or telemetry. On Wayland it cannot identify the source app and copies instead of pasting. Installers are unsigned on Windows and not notarized on macOS ([repo](https://github.com/EcoPasteHub/EcoPaste), [releases](https://github.com/EcoPasteHub/EcoPaste/releases)). Most-wanted issue is cross-device sync (#62); users also asked for the popup not to take focus, "like Win+V" (#28, #1094) ([issues](https://github.com/EcoPasteHub/EcoPaste/issues?q=is%3Aissue+sort%3Areactions-%2B1-desc)).
- **PasteBar**: free, but CC BY-NC (not an OSI open source licence); macOS and Windows only, no Linux; Tauri 2; 20 to 44 MB; passcode lock but no stated encryption ([repo](https://github.com/PasteBar/PasteBarApp)).
- **Clipboard (Jackson / Slackadays)**: GPL-3.0 command-line tool, no GUI. The README says development "cannot continue" without C++ help ([repo](https://github.com/Slackadays/Clipboard)).

## Conclusions

**1. Table stakes.** A global hotkey that opens a searchable list instantly; type-to-filter; Enter pastes straight into the previous app; text, rich text, images and files; pins; history that survives restart; per-app exclusion plus honouring the password-manager "concealed" markers; pause capture; paste as plain text; auto-clear by age or count; no account. Each of these is either standard in Maccy, Ditto, CopyQ, Raycast and EcoPaste, or the top complaint about the built-ins that lack it.

**2. What they all get wrong.**
- History is stored in plain text. Ditto has three open encryption requests; Maccy's store is unencrypted (unverified). Raycast says it encrypts locally ([Raycast](https://www.raycast.com/core-features/clipboard-history)) but is closed source.
- Memory and speed degrade with images and large clips (Maccy #384 and #1080, Klipper bug 493425, Clipboard Indicator freezes).
- Linux on Wayland is unreliable everywhere: capture depends on the compositor, GNOME needs an extension, and direct paste often falls back to copy only.
- The popup steals focus (CopyQ, EcoPaste, Ditto #324) where Win+V does not.
- Nobody is good on all three systems: the best apps are single-platform, CopyQ is powerful but not pretty, PasteBar skips Linux.
- Password exclusion relies on the copying app opting in, and it leaks ([HN](https://news.ycombinator.com/item?id=31867121), [GNOME Discourse](https://discourse.gnome.org/t/how-come-gnome-does-not-have-a-clipboard-manager/37904)).

**3. What would make someone switch.** The same fast, good-looking app on all three systems; a small installer (Maccy and Ditto are about 5 MB, the Tauri and Qt apps 18 to 44 MB); flat memory with images; encrypted history; a popup at the caret or cursor that does not take focus; reliable direct paste; honest Wayland behaviour stated up front; free with no subscription, since subscriptions are the main complaint about Paste.

**4. Leave out of version 1.** Cloud or cross-device sync (most requested, but it conflicts with local-only and draws distrust); AI paste; scripting and plugins; snippet boards and collections; a built-in editor; OCR and media transcoding; regex search (plain substring or fuzzy covers it); LAN sharing. GNOME's own user test found only one participant actually used a clipboard board ([GNOME Discourse](https://discourse.gnome.org/t/how-come-gnome-does-not-have-a-clipboard-manager/37904)), which argues for a very plain first version.

**5. The name.** No app called "OddClipboard" or "Odd Clipboard" was found. GitHub repository search returns 0 results ([search](https://github.com/search?q=oddclipboard&type=repositories)), and two web searches returned only unrelated clipboard apps. The nearest name is `ODClipboard`, a class in Apple's discontinued OpenDoc framework. Not checked: trademark registers, domain availability, and direct searches inside the Microsoft Store, Mac App Store, Flathub and Snap Store.
