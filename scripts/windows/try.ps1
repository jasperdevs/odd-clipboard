# Installs OddClipboard as somebody new would, uses it, updates it and removes it again. Takes pictures of what it shows.
# Only for GitHub Actions: it needs the clipboard, the keyboard and the screen.
#
#   scripts/windows/try.ps1 <folder with the new version> <folder with version 0.0.1> <folder for the pictures>
param([Parameter(Mandatory)] [string] $New, [Parameter(Mandatory)] [string] $Old, [Parameter(Mandatory)] [string] $Pictures)

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'This uses the clipboard and the keyboard. It only runs on GitHub Actions.' }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace Try -Name Keys -MemberDefinition '[DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, System.UIntPtr extra);'
New-Item -ItemType Directory -Force $Pictures | Out-Null

# Like a keyboard. SendKeys of Windows Forms blocks the keys of all other programs while it sends its own, and so now and
# then what OddClipboard presses to paste.
function Send-Keys([byte[]] $Keys) {
    foreach ($up in 0, 2) {
        foreach ($key in $up ? $Keys[($Keys.Count - 1)..0] : $Keys) { [Try.Keys]::keybd_event($key, 0, $up, [UIntPtr]::Zero); Start-Sleep -Milliseconds 30 }
    }
}
($New, $Old, $Pictures) = ($New, $Old, $Pictures | ForEach-Object { (Resolve-Path $_).Path })

$place = "$env:LOCALAPPDATA\JasperDevs.OddClipboard"
$app = "$place\current\OddClipboard.exe"
$data = "$env:LOCALAPPDATA\OddClipboard"
$run = 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'
$env:ODDCLIPBOARD_UPDATES = $New
$env:ODDCLIPBOARD_MEASURE = '1'

function Save-Screen([string] $Name) {
    $area = [Windows.Forms.SystemInformation]::VirtualScreen
    $picture = [Drawing.Bitmap]::new($area.Width, $area.Height)
    $canvas = [Drawing.Graphics]::FromImage($picture)
    try { $canvas.CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size) } catch { "TRY no picture: $_" }
    $picture.Save("$Pictures\$Name.png")
    $canvas.Dispose(); $picture.Dispose()
}

function Wait-For([string] $What, [scriptblock] $Test, [int] $Seconds = 30) {
    $time = [Diagnostics.Stopwatch]::StartNew()
    while (-not (& $Test)) {
        if ($time.Elapsed.TotalSeconds -gt $Seconds) {
            Save-Screen 'failed'
            Get-ChildItem "$data\logs" -ErrorAction SilentlyContinue | Get-Content
            throw "TRY failed: $What"
        }
        Start-Sleep -Milliseconds 200
    }
    Write-Host "TRY ok: $What ($([int]$time.ElapsedMilliseconds) ms)"
}

# New Windows machines ask about privacy, and now and then whether to install Linux, above every other window.
Stop-Process -Name WWAHost -Force -ErrorAction SilentlyContinue
New-Item 'HKCU:\Console\%%Startup' -Force | New-ItemProperty -Name DelegationConsole -Value '{B23D10C0-E52E-411E-9D5B-C09FDF709C7D}' -Force | Out-Null
$null = Start-ThreadJob { while ($true) { Stop-Process -Name wsl -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 300 } }

function Get-App { Get-Process OddClipboard -ErrorAction SilentlyContinue }
# Set after installing, to what a new terminal finds.
function Send-Command { & oddclipboard @args; if ($LASTEXITCODE) { Write-Host "TRY oddclipboard $args ended with $LASTEXITCODE" } }
function Read-History { oddclipboard list 50 2>&1 | Out-String }

# Pastes the text with these words into a window of another program.
function Test-Paste([string] $Name, [scriptblock] $Open) {
    $file = Join-Path $env:RUNNER_TEMP "$Name.txt"
    Remove-Item $file -ErrorAction SilentlyContinue
    # The Start menu of a new Windows machine is open by itself, and would get the keys.
    Send-Keys 0x1B
    Start-Sleep 1
    $window = Start-Process python -ArgumentList 'scripts/check/target.py', $file -NoNewWindow -PassThru
    try {
        Wait-For "$Name`: the other window is there" { Test-Path $file }
        Start-Sleep 1
        & $Open
        Start-Sleep 2
        foreach ($letter in [char[]]'ZOE') { Send-Keys ([byte]$letter) }
        Start-Sleep 1
        Save-Screen $Name
        Send-Keys 0x0D
        Start-Sleep 2
        # Something flashed up just then and got it. The window is still open. If it were not, this would only be a new line.
        if ((Get-Content $file -Raw -Encoding utf8) -notmatch 'Zoë') { Write-Host 'TRY Enter once more'; Send-Keys 0x0D }
        Wait-For "$Name`: pasted" { (Get-Content $file -Raw -Encoding utf8) -match 'Zoë' } 10
    } finally { Stop-Process $window -Force -ErrorAction SilentlyContinue }
}

# Does something while another program is in front, and these words have to be in it afterwards.
function Test-Arrives([string] $Name, [string] $Words, [scriptblock] $Do) {
    $file = Join-Path $env:RUNNER_TEMP "$Name.txt"
    Remove-Item $file -ErrorAction SilentlyContinue
    $window = Start-Process python -ArgumentList 'scripts/check/target.py', $file -NoNewWindow -PassThru
    try {
        Wait-For "$Name`: the other window is there" { Test-Path $file }
        Start-Sleep 1
        & $Do
        Wait-For "$Name`: arrived" { (Get-Content $file -Raw -Encoding utf8) -match $Words } 10
    } finally { Stop-Process $window -Force -ErrorAction SilentlyContinue }
}

# Install
$setup = Get-ChildItem $Old -Filter '*Setup*.exe' | Select-Object -First 1
$time = [Diagnostics.Stopwatch]::StartNew()
Start-Process $setup.FullName -ArgumentList '--silent' -Wait
Wait-For 'installed' { Test-Path $app }
Write-Host "TRY installing took $([int]$time.Elapsed.TotalSeconds) s"
Wait-For 'in the Start menu' { Get-ChildItem "$env:APPDATA\Microsoft\Windows\Start Menu\Programs" -Recurse -Filter 'OddClipboard.lnk' }

# A new terminal has the path from here.
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
[Console]::OutputEncoding = [Text.UTF8Encoding]::new()
Wait-For 'the command is found in a new terminal' { (Get-Command oddclipboard -ErrorAction SilentlyContinue).Source -eq "$place\current\command\oddclipboard.exe" }

# First start
if (-not (Get-App)) { Start-Process $app }
Wait-For 'started' { Get-App }
Start-Sleep 6
Save-Screen '1-first-start'
Wait-For 'starts with Windows' { (Get-ItemProperty $run -ErrorAction SilentlyContinue).OddClipboard }
Send-Command quit
Wait-For 'closed' { -not (Get-App) }

# With settings, in the background
$settings = Get-Content "$data\settings.json" -Raw | ConvertFrom-Json -AsHashtable
$settings['IsSetUp'] = $true
$settings | ConvertTo-Json -Depth 9 | Set-Content "$data\settings.json" -Encoding utf8
Start-Process $app -ArgumentList '--background'
Wait-For 'running in the background' { Get-Content "$data\logs\*.log" -Raw | Select-String 'Ready after[\s\S]*Ready after' }
Set-Clipboard 'Zoë ordered three plants'
Start-Sleep 1
Set-Clipboard 'https://example.com/a?utm_source=x'
Start-Sleep 1
$note = [Drawing.Bitmap]::new(640, 200)
$canvas = [Drawing.Graphics]::FromImage($note)
$canvas.Clear([Drawing.Color]::White)
$canvas.DrawString('Watering plan', [Drawing.Font]::new('Segoe UI', 40), [Drawing.Brushes]::Black, 40, 50)
[Windows.Forms.Clipboard]::SetImage($note)
Wait-For 'the copies are in the history' { (Read-History) -match 'plants' }
Wait-For 'words in a picture are found' { (oddclipboard search watering 2>&1 | Out-String) -match 'Watering' }
Test-Paste '2-command' { Send-Command open }
Test-Paste '3-shortcut' {
    Send-Keys 0x5B, 0x56
}
# The console of a program that runs now and then comes to the front for a moment. The window has to stay. Once before,
# out of sight: the first one on a new machine takes seconds.
Start-Process cmd -ArgumentList '/c', 'ping -n 1 127.0.0.1 >nul' -WindowStyle Hidden -Wait
Test-Paste '3-flash' {
    Send-Command open
    Start-Sleep 1
    Start-Process cmd -ArgumentList '/c', 'ping -n 1 127.0.0.1 >nul' -Wait
}
Write-Host "TRY $(Get-Content "$data\logs\*.log" | Select-String 'Something flashed up')"
$copies = oddclipboard list 50 --json | ForEach-Object { $_ | ConvertFrom-Json }
$plants = ($copies | Where-Object text -like '*plants*').id
$link = ($copies | Where-Object text -like '*example.com*').id
Test-Arrives '3-in-turn' 'Zoë ordered three plants[\s\S]*https://example\.com' {
    Send-Command paste $plants $link --in-turn
    Start-Sleep 2
    Send-Keys 0x11, 0x56
    Start-Sleep 2
    Save-Screen '3-in-turn'
    Send-Keys 0x11, 0x56
}
Test-Arrives '3-type' 'Zoë ordered three plants' { Send-Command paste $plants --type }
# The keys of the shortcut stay down, V goes to the second one, and letting go pastes it.
Test-Arrives '3-hold' 'https://example\.com' {
    [Try.Keys]::keybd_event(0x5B, 0, 0, [UIntPtr]::Zero)
    foreach ($i in 1, 2) { Send-Keys 0x56; Start-Sleep 1 }
    Save-Screen '3-hold'
    [Try.Keys]::keybd_event(0x5B, 0, 2, [UIntPtr]::Zero)
}
Send-Command open settings
Start-Sleep 3
Save-Screen '4-settings'
Send-Command quit
Wait-For 'closed again' { -not (Get-App) }

# As a script. Explorer still works through what starts with Windows on a new machine, and may start OddClipboard in the
# middle of this. Then the commands for the closed app are tried once more.
$watch = Start-ThreadJob {
    while ($true) {
        foreach ($one in Get-CimInstance Win32_Process -Filter "Name='OddClipboard.exe'" | Where-Object CommandLine -like '*--background*') {
            if ((Get-Process -Id $one.ParentProcessId -ErrorAction SilentlyContinue).Name -eq 'explorer') { "$($one.ProcessId)" }
        }
        Start-Sleep -Milliseconds 300
    }
}
Send-Command settings start-with-system off
Wait-For 'does not start with Windows' { -not (Get-ItemProperty $run).OddClipboard }
& "$env:ProgramFiles\Git\bin\bash.exe" scripts/check/commands.sh
if ($LASTEXITCODE -and (Receive-Job $watch)) {
    Write-Host 'TRY Explorer started OddClipboard in between. Once more.'
    if (Get-App) { Send-Command quit }
    Wait-For 'closed before the second time' { -not (Get-App) }
    & "$env:ProgramFiles\Git\bin\bash.exe" scripts/check/commands.sh
}
$failed = $LASTEXITCODE
Stop-Job $watch
if ($failed) { throw 'TRY failed: the commands' }
Send-Command settings start-with-system on
Wait-For 'starts with Windows again' { (Get-ItemProperty $run).OddClipboard }

# Idle
Start-Process $app -ArgumentList '--background'
Start-Sleep 30
$process = Get-App
$private = (Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$($process.Id)").WorkingSetPrivate
Write-Host "TRY memory in the background: $([int]($private / 1MB)) MB (as in Task Manager), $([int]($process.WorkingSet64 / 1MB)) MB with what it shares, $([int]($process.PrivateMemorySize64 / 1MB)) MB reserved"

# Update
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup[0].Version
Send-Command update
Wait-For "updated to $version" { (Get-Content "$place\current\sq.version" -Raw -ErrorAction SilentlyContinue) -match "<version>$([regex]::Escape($version))</version>" } 90
Wait-For 'running again after the update' { Get-App } 60
Start-Sleep 5
Wait-For 'the history is still there' { (Read-History) -match 'plants' }
Save-Screen '5-updated'

# Remove
Start-Process "$place\Update.exe" -ArgumentList '--uninstall', '--silent' -Wait
Wait-For 'removed' { -not (Get-App) -and -not (Test-Path $app) }
Wait-For 'the path is as it was' { [Environment]::GetEnvironmentVariable('Path', 'User') -notmatch 'OddClipboard' }
Wait-For 'no longer starts with Windows' { -not (Get-ItemProperty $run).OddClipboard }
Wait-For 'no longer in the Start menu' { -not (Get-ChildItem "$env:APPDATA\Microsoft\Windows\Start Menu\Programs" -Recurse -Filter 'OddClipboard.lnk') }
Write-Host "TRY after removing: history kept: $(Test-Path "$data\history.db"), left of the program: $((Get-ChildItem $place -Recurse -ErrorAction SilentlyContinue).Name -join ', ')"
Get-Content "$data\logs\*.log" | Select-String 'Ready after|Open after|WARN|ERROR' | ForEach-Object { "TRY log: $($_.Line)" }
Copy-Item "$data\logs" "$Pictures\logs" -Recurse
exit 0 # a job of this script still runs
