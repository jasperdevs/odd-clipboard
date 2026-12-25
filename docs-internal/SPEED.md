# Speed

What was measured, how to repeat it, and what is not reached yet. All numbers are from release builds. Pages and texts for
people take theirs from between the marks. Each table has its own pair, and the most important one comes first.

<!-- speed -->
| Finding a word with a typing mistake among 10,000 copies | Time |
|---|---|
| OddClipboard 0.1.0 | 4.6 ms |

Measured on December 25, 2026, on a computer of GitHub Actions with 4 threads of an AMD EPYC 7763 and Windows Server 2025. The word is "cofee". The middle of 15 searches.
<!-- /speed -->

<!-- speed -->
| From the shortcut to the open window | Time |
|---|---|
| OddClipboard 0.1.0 | 45 ms |
| CopyQ 17.0.0 | 31 ms |
| Ditto 3.25.113.0 | 3 ms |

Measured on December 25, 2026, on a computer of GitHub Actions with 4 threads of an AMD EPYC 9V45 and Windows Server 2025. All three with the same 100 copies and their usual settings, one after the other. The middle of 20 openings. Ditto and CopyQ are quicker here.
<!-- /speed -->

<!-- speed -->
| Keeping a screenshot in 4K, with its small picture for the list | Time |
|---|---|
| OddClipboard 0.1.0 | 56 ms |

Measured on December 25, 2026, on a computer of GitHub Actions with 4 threads of an AMD EPYC 7763 and Windows Server 2025, with a made-up screenshot of 3840 x 2160. The middle of 5 times.
<!-- /speed -->

The runs: [51731449863](https://github.com/jasperdevs/odd-clipboard/actions/runs/51731449863) for all of this, and
[51731754981](https://github.com/jasperdevs/odd-clipboard/actions/runs/51731754981) for the packages.

## Next to other apps

One computer (EPYC 9V45, 4 threads, Windows Server 2025), all measured from outside in the same way:

| | OddClipboard | With 10,000 more copies | Ditto | CopyQ | OddSnap |
|---|---|---|---|---|---|
| Shortcut to open window, middle of 20 | 45 ms | 43 ms | **3 ms** | 31 ms | |
| The first time after the start | 95 ms | **19 ms** | 89 ms | 43 ms | |
| Start until it takes input, middle of 5 | 229 ms | 228 ms | **16 ms** | 173 ms | 206 ms |
| The first start on that computer | 1721 ms | | **32 ms** | 633 ms | 225 ms |
| Memory of its own, as in Task Manager | 5.2 MB | 14.5 MB | **2.4 MB** | 7.9 MB | 6.5 MB |
| Memory it reserved | 43 MB | 59 MB | **4 MB** | 13 MB | 26 MB |
| Processor in a minute of waiting | 0 ms | 0 ms | 0 ms | 0 ms | 0 ms |

- Ditto wins almost everywhere here, because it uses Windows' own controls and nothing else.
- Maccy, the best known one on a Mac, wasn't measured. The Macs of GitHub are hard to get.
- Searching wasn't compared, because it can't be measured from outside.
- The computers of GitHub are not all the same, so only numbers of one run can be compared. In four runs, CopyQ took 31 to
  47 ms, and Ditto 2 to 4 ms.

## The main jobs, before and after Rust

10,000 made-up copies, four languages, on the EPYC 7763 with Windows. The middle of 5 to 15 times. Both give the same
results, compared by a hash of all hits with their scores, and `SameAsBefore` in the tests goes on comparing them.

| | C# | Rust |
|---|---|---|
| Reading the history from the disk | 124 ms | the same code |
| The first search, which prepares all texts | 182 ms | 57 ms |
| "meeting thursday" | 4.8 ms | 2.0 ms |
| "cofee" | 7.7 ms | 4.6 ms |
| "adress berlin" | 8.6 ms | 5.7 ms |
| "invoice 42" | 4.5 ms | 2.0 ms |
| "gardn weekned" | 7.1 ms | 4.8 ms |
| Nothing found | 3.1 ms | 1.4 ms |
| Each letter while typing "yesterday report" | 4.6 ms | 2.5 ms |
| 4K picture: PNG and thumbnail | 276 ms | 56 ms |
| 4K picture: thumbnail of a PNG | 152 ms | 50 ms |
| 4K picture: back to a bitmap, for pasting | 133 ms | 49 ms |
| 4K picture: from the clipboard to the encrypted disk | 483 ms | 255 ms |
| 4K picture: from the disk, for pasting | 5.0 ms | the same code |

On Linux it is alike: "cofee" 5.4 and 3.0 ms, PNG and thumbnail 235 and 62 ms. The PNG files are as large as before,
4.2 MB for this one. The library has 0.7 MB.

**What stays in C#:** the history on the disk. It's SQLite and the AES of the system, which are both not C# already.

## The packages

From installing and using each one on Actions:

| | Download | Ready, started before | The first start ever | Window, first and later | Memory of its own |
|---|---|---|---|---|---|
| Windows x64 | 10.6 MB | 340 to 430 ms | 2.7 s | 91, 39 ms | 3 MB |
| Windows Arm | 10.3 MB | 550 to 740 ms | 11 s | 119, 15 to 31 ms | 4 MB |
| Linux x64 | 50.1 MB | 551 ms | 0.9 s | 50, 2 ms | 44 MB |
| Linux Arm | 48.0 MB | 454 ms | 0.8 s | 45, 1 ms | 45 MB |
| Mac Apple silicon | 58.9 MB | 507 to 580 ms | 1.3 s | 658, 39 ms | 119 MB |
| Mac Intel | 62.2 MB | 670 to 890 ms | 6.1 s | 634, 48 ms | 39 MB |

A command takes 23 ms on Windows while the app is open and 197 to 244 ms while it is closed. On Linux it takes 230 and
336 ms without FUSE, where the AppImage unpacks itself first, on the Intel Mac 237 and 383 ms, and on the one with Apple silicon
124 and 185 ms.

## Goals that are not reached

- **The window is not there as soon as Ditto's.** Its rows are ready before the shortcut is pressed, after each copy and
  each closing. Before that it took 76 ms on a computer where CopyQ took 47, and now 45 ms where CopyQ takes 31. What is left
  is WPF showing the window, on computers without a graphics card. The goal for every answer, 100 ms, is met.
- **The very first start on a computer takes 1.7 to 2.7 s,** and 11 s on the Arm computers. The goal is 1.5 s. The log
  shows that most of it is loading WPF and its styles, from files that Windows never read before. It happens once.
- **The first start on the Intel Mac** is slow in the same way, 6.1 s.
- **On Linux and the Intel Mac it needs 39 to 45 MB,** and the goal is 35. It draws with Avalonia there and brings its own
  .NET.
- **On Apple silicon it needs 119 MB,** more than three times the goal. 103 MB of it is memory taken straight from
  the system, as .NET does, and about 9 MB is what the app keeps itself. Why it is so much more than on Intel is not known yet.
- **It wakes once a minute** for the copies that may only stay for minutes and for the days that are over. In eight
  measured minutes it took 0 ms six times, and 16 and 47 ms once each.
- **The computer of the owner** was in use by other programs all the time, so its numbers are not in the tables. On an Intel
  Core Ultra 7 265K at half its load the window took 10 to 13 ms, and before it was made ready 31 to 93 ms.

## How to repeat it

- The main jobs, on any system, without touching the clipboard:
  `dotnet run -c Release --project src/OddClipboard.Speed -- 10000 --before`
- Next to the other apps: start the workflow `Speed` on GitHub. `scripts/check/compare.ps1` downloads them from their own
  releases, and uses the clipboard and the keyboard, so it refuses to run anywhere else.
- The packages: the workflow `Packages`. `ODDCLIPBOARD_MEASURE=1` makes the app write its times into its log.
- `src/OddClipboard.Tests/SpeedTests.cs` fails when a main job gets many times slower. It has room for slow computers.
