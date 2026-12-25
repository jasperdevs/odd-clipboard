# Shared code

OddClipboard is part of the OddSnap family and uses its windows, controls, icons and motion. They are not copied: the
submodule `external/odd-snap` is pinned to a commit of its `main`, and the projects here compile files out of it. Never
change anything inside the submodule or push to it. To move to a newer OddSnap, check out the commit you want in the
submodule, run all tests, and look at the pictures they make.

`src/Shared.props` lists the files both versions use, `OddClipboard.csproj` those only for Windows, and
`OddClipboard.Desktop.csproj` those only for Linux and macOS. `OddClipboard.Toolkit.csproj` compiles all of OddSnap's
toolkit, the parts of WPF that draw on Linux and macOS.

## Files with a version of their own

These would be shared if they did not have screenshots, OddSnap's name or its settings in them. When OddSnap changes
one, look whether the change belongs here too.

| Here | OddSnap's | Why |
| --- | --- | --- |
| `src/OddClipboard.Desktop/Platform/Portal.cs` | `Platform/Linux/Portal.cs` | The app's name and which permissions it asks for |
| `…/Platform/GnomeShortcuts.cs`, `KdeShortcuts.cs` | same names | They store OddSnap's own shortcuts by name |
| `…/Platform/LinuxDesktop.cs` | same name | Names of the icon and the desktop file; no screen capture |
| `…/UI/SettingsWindow.Desktop.cs` | same name | The page list of another app |
| `src/OddClipboard/UI/SettingsWindow.xaml` | same name | Only the frame: sidebar, search, page and title bar. The pages are built in code |
| `src/OddClipboard/UI/SetupWindow.cs` | `SetupWizard` | Other questions, same layout |
| `src/OddClipboard/UI/WhatsNewWindow.cs`, `MessageWindow.cs` | `WhatsNewWindow`, `ToastWindow` | Theirs know about pictures and uploads |
| `src/OddClipboard/UI/Tray*.cs`, `AppLogo.cs`, `Services/StartEntry*.cs`, `Services/Updates.cs`, `Services/Log.cs` | parts of `App/`, `InstallService`, `UpdateService`, `AppDiagnostics` | Small, and full of OddSnap's name |
| `src/OddClipboard.Toolkit/Fonts/build-icons.py` | same name | Adds the icons only OddClipboard has, drawn in the same way |
| `src/OddClipboard/Shared/Shims.cs`, `OddClipboard.Desktop/Shims.Desktop.cs` | – | Empty stand-ins for classes the shared files mention, such as `AppLogo` |
| `assets/logo/make.py` | – | The family's tile and our green, with our shape |
| Scripts in `scripts/desktop`, `scripts/windows` | `scripts/desktop`, `release.yml` | Same steps, other names |

The class of the app is still called `OddSnap.App`, because the shared `App.xaml` belongs to a class of that name.

## The engine in Rust

`core/border`, `core/csharp`, and the workflow `core.yml` come from `odd-suite/core`. `core/engine` is ours. Two things
that `odd-suite` could take over:

- **The library needs the C runtime inside.** Without `core/.cargo/config.toml` (`+crt-static`) it doesn't load on a
  Windows that has no Visual C++ runtime. The file is hidden, so it's easily left out when copying.
- **The checksum of a PNG** is quicker with `simd-adler32` than with a loop of our own.

## Found here, and true for OddSnap too

- **A Mac app is no longer signed as a whole after an update.** `codesign --verify --deep --strict` is fine for the
  download, but says "code object is not signed at all" after Velopack updated it. Signatures of files that are not Mach-O,
  such as `.dll` and `.json` in `Contents/MacOS`, are kept in attributes of the file, and the update package loses them.
  Here .NET goes into the one program (`PublishSingleFile`), and the texts and Velopack's `sq.version` into
  `Contents/Resources`, with a link in their old place. OddSnap checks only the download, so it doesn't notice.
- **Icons that `MacIcons` doesn't know are circles** in the sidebar and the menus of a Mac, for example `\uEA18` (a shield)
  and `\uE70B` (a note). OddClipboard takes others there.

## The command line

`odd-suite/cli` has code for commands that all Odd apps can use. OddClipboard follows its rules
(`odd-suite/design/command-line.md`) but not its code, for two reasons:

- **The open app does the work.** `Odd.Commands` reads files and pipes of its own process: relative names start in the
  folder of the process, and answers come from its console. Here the terminal is that of another process, so the folder,
  the pipes, and the questions go through a pipe (`ICommandIo`).
- **Numbers below zero are words.** Hidden copies have them, and `Odd.Commands` takes `-5` for an option unless the command
  takes everything with a dash.

It could be shared if `Terminal` got a folder and if it could ask through something else than a reader.

## Traps

- The toolkit needs `LangVersion` `preview`; the shared windows do not compile with it. So only the toolkit has it.
- `LocalizationService.ApplyTo` remembers the first text of every control and puts it back when the window loads. Windows
  that change their texts must translate while building instead (`Parts.T`, `Parts.Read`).
- The checkout has Windows line ends.
