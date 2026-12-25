"""Writes the text of a release: the downloads first, then what changed.

body.py <version> <owner/repository> <file to write>
"""
import pathlib
import re
import sys

version, repository, target = sys.argv[1:]
files = f"https://github.com/{repository}/releases/download/v{version}/App-OddClipboard-"

changelog = pathlib.Path("docs/CHANGELOG.md").read_text(encoding="utf-8")
part = re.search(rf"^## \[?v?{re.escape(version)}\b[^\n]*\n(.*?)(?=^## |\Z)", changelog, re.S | re.M)
if not part or not part.group(1).strip():
    raise SystemExit(f"docs/CHANGELOG.md says nothing about {version}.")

text = f"""| Your computer | Download |
| --- | --- |
| Windows, most PCs (x64) | [Installer]({files}Setup-x64.exe) · [Portable]({files}Portable-x64.zip) |
| Windows on Arm | [Installer]({files}Setup-arm64.exe) · [Portable]({files}Portable-arm64.zip) |
| Mac with Apple silicon | [Disk image]({files}Mac-arm64.dmg) |
| Mac with Intel | [Disk image]({files}Mac-x64.dmg) |
| Linux, most computers (x64) | [AppImage]({files}Linux-x64.AppImage) |
| Linux on Arm | [AppImage]({files}Linux-arm64.AppImage) |

Not signed yet, so Windows and macOS warn you the first time. [How to open it](https://github.com/{repository}#the-first-start)

Already installed? Go to **Settings**, **About** and select **Check now**.

## What's new

{part.group(1).strip()}

Found a bug? [Report it here](https://github.com/{repository}/issues/new/choose).
"""
with open(target, "w", encoding="utf-8", newline="\n") as file:
    file.write(text)
