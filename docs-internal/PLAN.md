# Plan

What is done, what is next, and what was decided on the way. Kept current.

## State

| Step | State |
| --- | --- |
| Research | Done: [RESEARCH.md](RESEARCH.md) |
| Engine with tests | Done |
| Everything from the command line | Done, tried on every system with each package |
| Windows of the app on the three systems, dark and light | Done, pictures looked at |
| Real clipboard and pasting on Windows, macOS, X11, GNOME and Sway | Done, checked on every push |
| Pasting on KDE Plasma with Wayland | Copies are checked. Pasting is not: the runner's KDE has no portal for it |
| Packages, installed, updated and used on Actions, and removed on Windows | Done for all six |
| Website | Done: [jasperdevs.github.io/odd-clipboard](https://jasperdevs.github.io/odd-clipboard/) |
| Two reviews by someone who did not build it | Done, all 24 and 11 findings fixed |
| Speed measured, slowest parts in Rust | Done: [SPEED.md](SPEED.md) |
| Compared with five other apps, and what was missing built | Done: [COMPARED.md](COMPARED.md) |
| Release 0.1.0 | Waits for the owner |

## Decisions

- **Sharing goes through a folder, not through a server.** Any folder that all computers have will do, and everything in it is
  encrypted. No scripts and no AI in it, because the commands do that. See [COMPARED.md](COMPARED.md).
- **Win+V on Windows.** People already know it. Setup says so, and OddClipboard gives it back when it closes.
- **What looks like a secret** (card numbers, private keys, access keys) can still be pasted for ten minutes, but is never
  written to the disk. Never keeping it at all is a switch.
- **1,000 copies, 90 days, 512 MB** at first. Pins, groups and snippets never go by themselves.
- **Removing the app keeps the history,** because a reinstall is the most common reason to remove it. Settings can delete it.
- **.NET is not in the Windows download.** Setup gets it from Microsoft when it is missing. It keeps the installer at 10 MB.
- **The command line does everything the window does.** The open app does the work, so there is one history. On Windows a
  small program in Rust talks to it, 320 KB, because a program with windows can't write into a terminal.
- **`paste` needs the open app,** and on Linux `copy` does too: there the clipboard is gone with the program that filled it.

## Later

- More languages, once the texts have settled.
- A domain of its own, signed packages, winget, Homebrew, Flathub and the Microsoft Store, which need the owner.
