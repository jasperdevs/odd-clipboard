"""Gives the files that vpk made the names they have in a release, and takes earlier versions out of the list.

names.py <folder> <system> <version>. The names of the downloads never change, so that links to the newest one work:
the website, the README and installed copies use them.
"""
import json
import pathlib
import sys

folder, system, version = pathlib.Path(sys.argv[1]), sys.argv[2], sys.argv[3]
processor = system.split("-")[1]

names = {}
for kind in ("full", "delta"):
    for file in folder.glob(f"JasperDevs*-{kind}.nupkg"):
        if f"-{version}-" in file.name:
            names[file.name] = f"OddClipboard-Update-{version}-{system}-{kind}.nupkg"
            file.replace(folder / names[file.name])

for pattern, name in (("*-Setup.exe", f"App-OddClipboard-Setup-{processor}.exe"), ("*-Portable.zip", f"App-OddClipboard-Portable-{processor}.zip")):
    if system.startswith("win"):
        [file] = [file for file in folder.glob(pattern) if not file.name.startswith("App-")]
        file.replace(folder / name)

feed = folder / f"releases.{system}.json"
content = json.loads(feed.read_text(encoding="utf-8-sig"))
content["Assets"] = [asset for asset in content["Assets"] if asset["Version"] == version]
for asset in content["Assets"]:
    asset["FileName"] = names.get(asset["FileName"], asset["FileName"])
    if not (folder / asset["FileName"]).exists():
        raise SystemExit(f"{asset['FileName']} is missing")
if not content["Assets"]:
    raise SystemExit("The list of updates is empty.")
feed.write_text(json.dumps(content), encoding="utf-8")

# Only what a release needs stays.
for file in folder.iterdir():
    if not (file.name.startswith("App-") or f"Update-{version}-" in file.name or file == feed):
        file.unlink()
    elif file.name.startswith("App-") or "-full." in file.name:
        print(f"SIZE {file.name}: {file.stat().st_size / 1_000_000:.1f} MB")
