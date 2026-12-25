# Research

What was found before building, and what it led to. The full notes with every link are in
[research-competition.md](research-competition.md) and [research-platform.md](research-platform.md).

## Why OddSnap works

From its README, website, blog, settings and source ([odd-snap](https://github.com/jasperdevs/odd-snap), [getoddsnap.com](https://getoddsnap.com/)):

- **It does the job before it asks for anything.** One shortcut, then you are doing it. No account, no first page of options.
- **It is small and says how small.** The numbers are on the first screen of the website and were measured.
- **It looks like it belongs.** Windows, GNOME and macOS each get their own title bars, controls and fonts from the same source.
- **The words are plain.** Short sentences that say what happens. "Click the box to choose other keys."
- **It is honest about limits.** What a system does not allow is written next to the feature.
- **The website shows the thing.** The demo at the top works, and every feature has a picture of the real app.

So OddClipboard uses the same parts, the same words and the same way of showing itself, and adds as little as possible.

## What people use now

- **Built in.** Win+V keeps [25 entries](https://support.microsoft.com/en-us/windows/using-the-clipboard-30375039-ce71-9fe4-5b30-21b7aab6b13f), up to 4 MB each, and forgets them at a restart unless pinned. It has no search. Spotlight on macOS 26 has a history that is off at first. GNOME has none.
- **Windows.** [Ditto](https://github.com/sabrogden/Ditto) is small, free and well liked. People ask for encryption and complain about the many settings.
- **Mac.** [Maccy](https://github.com/p0deje/Maccy) is the free favorite. Its most wanted fix is [memory that grows](https://github.com/p0deje/Maccy/issues/384). Paste is the prettiest, and people dislike its subscription.
- **Linux.** [CopyQ](https://copyq.readthedocs.io/en/latest/known-issues.html) does the most. On GNOME with Wayland it needs an extension.
- **All three.** [EcoPaste](https://github.com/EcoPasteHub/EcoPaste) is the closest in spirit.

## What they get wrong, and what we do

| Problem | OddClipboard |
| --- | --- |
| The history is a plain file that every program can read | Encrypted, with a key the system holds |
| Memory grows with every picture | Pictures stay on the disk; the list has a small one, and only while the window is open |
| You have to know what you are looking for | Search forgives typing mistakes and reads the words in pictures |
| Passwords are only safe when the password manager marks them | Marked ones are never kept. Card numbers and keys are recognized too, never reach the disk and go after ten minutes |
| Pages of settings | Five short pages, and defaults that need no change |
| Wayland works "sometimes" | The app and the website say what works on which desktop |

## Left out on purpose

Sync between computers (it needs a server or an open port, and the promise is that nothing leaves the computer), scripts and
plugins, AI, and folders of boards. Groups, snippets and pins cover what most people did with those.

## What the systems decide

- **Windows** tells programs about every copy, and password managers mark theirs with
  [`ExcludeClipboardContentFromMonitorProcessing`](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats).
  Win+V belongs to Windows, so OddClipboard takes it with a keyboard hook, only while it runs. The hook looks at nothing but the chosen keys.
- **macOS** tells nobody, so everyone looks at a counter a few times a second. Marks are agreed on at [nspasteboard.org](https://nspasteboard.org/).
  Pressing ⌘V in another program needs the Accessibility permission. Without it, OddClipboard copies and you press ⌘V.
- **X11** works fully.
- **Wayland** hides the clipboard from programs in the background unless the desktop has
  [data-control](https://wayland.app/protocols/ext-data-control-v1). KDE, Sway, Hyprland, COSMIC and niri do, GNOME does not. There the
  copy still reaches programs of X, which is how OddClipboard sees it.
