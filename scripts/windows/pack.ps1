# Builds OddClipboard for Windows and makes what people download, and the files automatic updates use.
#
#   scripts/windows/pack.ps1 win-x64|win-arm64 <folder for the result> [-Older <folder>]
#
# Needs the .NET SDK, Rust, Python and "dotnet tool install -g vpk --version 0.0.1298". With -Older it also makes a package of
# version 0.0.1 there, for try.ps1. To sign, set WINDOWS_SIGN_THUMBPRINT to that of a certificate in the user's store.
param([Parameter(Mandatory)] [string] $Rid, [Parameter(Mandatory)] [string] $Out, [string] $Older)

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../..')
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup[0].Version
$processor = $Rid -replace '^win-', ''
$publish = "artifacts/build-$Rid"
Remove-Item $publish -Recurse -Force -ErrorAction SilentlyContinue

dotnet publish src/OddClipboard/OddClipboard.csproj -c Release -r $Rid -p:PublishSingleFile=true -o $publish
if ($LASTEXITCODE) { throw 'The build failed.' }

# The command for the terminal. In a folder of its own, because Windows takes oddclipboard.exe and OddClipboard.exe for one file.
$target = @{ 'win-x64' = 'x86_64-pc-windows-msvc'; 'win-arm64' = 'aarch64-pc-windows-msvc' }[$Rid]
Push-Location command
cargo build --release --locked --target $target
Pop-Location
if ($LASTEXITCODE) { throw 'The command could not be built.' }
New-Item -ItemType Directory -Force "$publish/command" | Out-Null
Copy-Item "command/target/$target/release/oddclipboard.exe" "$publish/command/"

function New-Package([string] $PackVersion, [string] $Folder) {
    New-Item -ItemType Directory -Force $Folder | Out-Null
    $options = @(
        'pack', '--packId', 'JasperDevs.OddClipboard', '--packVersion', $PackVersion, '--packDir', $publish, '--mainExe', 'OddClipboard.exe',
        '--packTitle', 'OddClipboard', '--packAuthors', 'jasperdevs', '--icon', 'src/OddClipboard/Assets/oddclipboard.ico',
        '--channel', $Rid, '--runtime', $Rid, '--releaseNotes', 'docs/CHANGELOG.md', '--outputDir', $Folder,
        # .NET is not part of the download. Setup installs it when it is missing.
        '--framework', "net10.0-$processor-desktop"
    )
    if ($env:WINDOWS_SIGN_THUMBPRINT) {
        $options += '--signParams', "/fd SHA256 /sha1 $env:WINDOWS_SIGN_THUMBPRINT /tr https://timestamp.digicert.com /td SHA256"
    }
    vpk @options
    if ($LASTEXITCODE) { throw 'The package could not be made.' }
}

New-Package $version $Out
python scripts/release/names.py $Out $Rid $version
if ($LASTEXITCODE) { throw 'The files could not be named.' }
if ($Older) { New-Package '0.0.1' $Older }
Get-ChildItem $Out | Format-Table Name, Length
