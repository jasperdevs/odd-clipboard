#!/usr/bin/env bash
# Builds OddClipboard for Linux or macOS and makes what people download, and the files automatic updates use.
#
#   scripts/desktop/pack.sh linux-x64|linux-arm64|osx-arm64|osx-x64 [folder for the result]
#
# Linux packages can be made on every system, those for macOS only on a Mac. Needs the .NET SDK and
# "dotnet tool install -g vpk --version 0.0.1298".
#
# OLDER=folder also makes a package of version 0.0.1 there, for scripts/desktop/try.sh.
#
# Without a certificate a Mac asks people to allow OddClipboard in System Settings. To sign, set MAC_SIGN_APP to the name of
# the "Developer ID Application" certificate and MAC_NOTARY_PROFILE to a notarytool profile, and MAC_KEYCHAIN when they
# are not in the usual keychain. 
set -euo pipefail

rid=${1:?which system: linux-x64, linux-arm64, osx-arm64 or osx-x64}
cd "$(dirname "$0")/../.."
out=${2:-artifacts/$rid}
work=artifacts/build-$rid
version=${VERSION:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props | head -1)}
processor=${rid#*-}

rm -rf "$work"
mkdir -p "$out"
# On a Mac all of .NET goes into the one program. Its loose files would have their signatures in attributes, which an
# update loses, and then macOS says that OddClipboard is not signed.
single=false
[[ $rid = osx-* ]] && single=true
dotnet publish src/OddClipboard.Desktop -c Release -r "$rid" --self-contained -p:PublishSingleFile=$single -p:DebugType=none -p:Version="$version" -o "$work/publish"

options=(--packId JasperDevs.OddClipboard --packVersion "$version" --packTitle OddClipboard --packAuthors jasperdevs --mainExe OddClipboard
    --channel "$rid" --runtime "$rid" --releaseNotes docs/CHANGELOG.md --outputDir "$out")

case $rid in
linux-*)
    vpk '[linux]' pack "${options[@]}" --packDir "$work/publish" --icon src/OddClipboard/Assets/oddclipboard_square.png --categories 'Utility'
    mv "$out"/JasperDevs*.AppImage "$out/App-OddClipboard-Linux-$processor.AppImage"
    ;;
osx-*)
    app=$work/OddClipboard.app
    mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
    cp -R "$work/publish/." "$app/Contents/MacOS/"
    mv "$app/Contents/MacOS/Localization" "$app/Contents/Resources/"
    ln -s ../Resources/Localization "$app/Contents/MacOS/Localization"
    # The same for the file in which vpk writes the version. It writes through the link.
    echo "-" > "$app/Contents/Resources/sq.version"
    ln -s ../Resources/sq.version "$app/Contents/MacOS/sq.version"
    ls -l "$app/Contents/MacOS"
    # macOS gives its newest look, Liquid Glass, only to programs that say they were made for it. This number is where
    # it looks, and the one of .NET is older. The first number is the oldest macOS that OddClipboard starts on.
    vtool -set-build-version macos 12.0 26.0 -replace -output "$app/Contents/MacOS/OddClipboard" "$app/Contents/MacOS/OddClipboard"
    cp src/OddClipboard.Desktop/Assets/oddclipboard.icns "$app/Contents/Resources/"
    sed "s/@VERSION@/$version/" scripts/desktop/Info.plist > "$app/Contents/Info.plist"
    # "-" signs without a certificate, so that the program runs under the same rules everywhere.
    options+=(--noInst --signAppIdentity "${MAC_SIGN_APP:--}" --signEntitlements scripts/desktop/OddClipboard.entitlements)
    [ -z "${MAC_NOTARY_PROFILE:-}" ] || options+=(--notaryProfile "$MAC_NOTARY_PROFILE")
    [ -z "${MAC_KEYCHAIN:-}" ] || options+=(--keychain "$MAC_KEYCHAIN")
    vpk pack "${options[@]}" --packDir "$app"

    # The download: a disk image with OddClipboard and the Applications folder to drag it to.
    image=$out/App-OddClipboard-Mac-$processor.dmg
    mkdir "$work/image"
    ditto -x -k "$out"/*-Portable.zip "$work/image"
    rm "$out"/*-Portable.zip
    ln -s /Applications "$work/image/Applications"
    hdiutil create -volname OddClipboard -srcfolder "$work/image" -fs HFS+ -format ULFO -ov "$image"
    if [ -n "${MAC_SIGN_APP:-}" ]; then
        codesign --sign "$MAC_SIGN_APP" --timestamp ${MAC_KEYCHAIN:+--keychain "$MAC_KEYCHAIN"} "$image"
    fi
    if [ -n "${MAC_NOTARY_PROFILE:-}" ]; then
        xcrun notarytool submit "$image" --wait --keychain-profile "$MAC_NOTARY_PROFILE" ${MAC_KEYCHAIN:+--keychain "$MAC_KEYCHAIN"}
        xcrun stapler staple "$image"
        spctl --assess --type open --context context:primary-signature --verbose "$image"
    fi
    ;;
*)
    echo "OddClipboard has no package for $rid here." >&2
    exit 1
    ;;
esac

python3 scripts/release/names.py "$out" "$rid" "$version"
ls -l "$out"

# For try.sh: the same once more as if it were an old version, to see it update itself.
if [ -n "${OLDER:-}" ]; then
    mkdir -p "$OLDER"
    options=("${options[@]/#$version/0.0.1}")
    options=("${options[@]/#$out/$OLDER}")
    case $rid in
    linux-*) vpk '[linux]' pack "${options[@]}" --packDir "$work/publish" --icon src/OddClipboard/Assets/oddclipboard_square.png --categories 'Utility' ;;
    osx-*) vpk pack "${options[@]}" --packDir "$app" ;;
    esac
fi
