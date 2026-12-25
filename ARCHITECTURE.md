# Architecture

OddClipboard is a small engine without windows, and windows on top of it that are written once for all systems.

```
src/OddClipboard.Core           the engine: history, search, privacy rules, changes to text, and each system's clipboard
src/OddClipboard                the windows, and the Windows app (WPF)
src/OddClipboard.Desktop        the Linux and macOS app: compiles the same windows again, on OddSnap's toolkit
src/OddClipboard.Toolkit        compiles OddSnap's toolkit from the submodule
command                         oddclipboard.exe for the terminals of Windows, in Rust
core                            the heavy work of the engine in Rust: search and pictures. border/ and csharp/ are the family's
src/OddClipboard.Speed          measures the main jobs. See docs-internal/SPEED.md
src/OddClipboard.SystemCheck    uses the real clipboard and keyboard. Refuses to run anywhere but on GitHub Actions
src/*.Tests                     the engine; every window and the keyboard on each system's look
external/odd-snap               OddSnap, for the parts of the family. See docs-internal/SHARED-CODE.md
```

## From a copy to the list

1. `IClipboard` (`Platform/Windows`, `Mac`, `Linux`) says that something was copied and reads it once, in every format worth
   keeping. It runs on a thread of its own, tries again when a program holds the clipboard, and skips what OddClipboard put there itself.
2. `Recorder` decides: marked as secret, from a program that is left out, paused, too large, the same as the last one. What
   `SecretFinder` recognizes as a card number or a key is kept in memory only, for a few minutes.
3. `History` keeps what the list and the search need in memory, and the copy itself in a SQLite file. Every part is
   encrypted with AES-GCM (`Vault`). The key is held by the system (`IKeyStore`).
4. `Searcher` looks through everything in memory at each letter, exact words first, then words with typing mistakes. That
   is done in Rust (`core/engine/src/search.rs`), which keeps the texts ready to search until the app has rested for a while.
5. `Pasting` puts the copy back with all its formats, and `IPaster` presses the keys in the window that was in front.

## C# and Rust

Windows, settings, the clipboard, the history file, and updates are C#. What takes long is Rust: search, and turning
pictures from the clipboard into PNG and back. `core/engine/src/lib.rs` lists the functions that C# can call, and
`core/csharp/Odd.Core` calls them. An error or a panic in Rust arrives in C# as an `EngineException`. The library is
built along with the apps, so Rust has to be there, and `cargo` runs by itself.

The C# code from before is in `src/OddClipboard.Tests/Before`. `SameAsBeforeTests` holds the two against each other, with
every letter of Unicode, made-up histories, and every kind of picture file.

## Rules

- **The engine has no windows.** Everything it does can be tested without a screen, and most of it without a system.
- **Nothing leaves the computer.** The only request is for the list of releases (`Updates.cs`), and it can be turned off.
- **The log never contains what was copied.**
- **A history that can't be read is put aside, never deleted.** Without a key the app keeps copies in memory only and says so.
- **Files that end in `.Windows.cs`** are only for Windows and have a counterpart in `src/OddClipboard.Desktop`.
- **Colors, sizes and motion come from OddSnap.** A new control is made of its parts (`UI/Parts.cs`), not beside them.
- **Texts** are English in the code, go through `Parts.T(…)`, and are the keys of `Localization/*.json`.

## Where the key is

| System | Place | What that means |
| --- | --- | --- |
| Windows | DPAPI, tied to the user's account | Other accounts and other computers can't open the history |
| macOS | The login keychain | Same. It is stored with macOS' own `security` tool, so other programs of the same user could ask that tool for it |
| Linux | The keyring (Secret Service) | Same as long as the keyring is locked with the login |
| Linux without a keyring | A file only the user can read | Protects against a copied history file, not against someone with the whole folder. The settings say so |

No desktop system hides data from programs that already run as the same user, so this is about lost disks, backups and
other accounts.

## Trying it without a clipboard

`ODDCLIPBOARD_STANDIN=1` gives the app a clipboard of its own that is connected to nothing, and `ODDCLIPBOARD_DATA` another folder.
Tests always use both. `ODDCLIPBOARD_TEST_PICTURES` saves a picture of every window.

```
dotnet test src/OddClipboard.Tests
dotnet test src/OddClipboard.Desktop.Tests
```

## The command line

`src/OddClipboard.Core/Commands` has a list of all commands (`CommandList.cs`). The help, the completions, and
[docs/COMMANDS.md](docs/COMMANDS.md) are made from it, and tests hold [docs/FEATURES.md](docs/FEATURES.md) against the
windows. After changing a command, run the tests once with `UPDATE_COMMANDS=1`.

- **While the app is open**, it does what a command says, so there is only one history and one set of settings. The words
  and the output go through a pipe that only this user can open (`Talk` in `CommandIo.cs`, `SingleInstance.cs`).
- **While it is closed**, the command does it alone (`ClosedPlace`). To change something it first takes the lock that also
  keeps a second app from starting.
- **On Windows** a program with windows can't write into the terminal that started it. So there is a small one that can,
  `command/`. It passes on the words, and starts `OddClipboard.exe --serve` for a single command while the app is closed.
- **On Mac and Linux** the app itself is the command.

## Releases

The version is in `Directory.Build.props`. Pushing the tag `v` plus that number runs all tests, makes the packages for six
systems, installs, updates and removes each of them (`package.yml`), and publishes them (`release.yml`).
