# Plan

What is done, what is next, and what was decided on the way. Kept current.

## State

| Step | State |
| --- | --- |
| Research | Done: [RESEARCH.md](RESEARCH.md) |
| Engine with tests and command line | Done |
| Windows of the app on the three systems, dark and light | Done, pictures looked at |
| Real clipboard and pasting on Windows and X11 | Done, checked on every push |
| Real clipboard and pasting on macOS and each kind of Wayland desktop | Being checked |
| Packages, installed, updated and removed on Actions | Done for Windows x64 and Linux; others being checked |
| Website | Being built |
| Review by someone who did not build it | To do |
| Release 0.1.0 | To do |

## Decisions

- **The first version has no sync, scripts or AI.** See RESEARCH.md.
- **Win+V on Windows.** People already know it. Setup says so, and OddClipboard gives it back when it closes.
- **What looks like a secret** (card numbers, private keys, access keys) can still be pasted for ten minutes, but is never
  written to the disk. Never keeping it at all is a switch.
- **1,000 copies, 90 days, 512 MB** at first. Pins, groups and snippets never go by themselves.
- **Removing the app keeps the history,** because a reinstall is the most common reason to remove it. Settings can delete it.
- **.NET is not in the Windows download.** Setup gets it from Microsoft when it is missing. It keeps the installer at 10 MB.
- **The command line is for developers** and not part of the installer. It only reads.

## Later

- More languages, once the texts have settled.
- winget, Homebrew, Flathub and the Microsoft Store, which need the owner.
