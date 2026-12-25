# Measures OddClipboard next to other apps on the same computer, all from outside and in the same way.
# Only for GitHub Actions: it installs programs, and needs the clipboard and the keyboard.
#
#   scripts/check/compare.ps1 <folder with the published OddClipboard>
param([Parameter(Mandatory)] [string] $Ours)

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'This uses the clipboard and the keyboard. It only runs on GitHub Actions.' }
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
public static class Look
{
    delegate bool Each(IntPtr window, IntPtr extra);
    struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr extra);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Box box);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int what, out int value, int size);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);

    // A window of this process that people see: not hidden, not cloaked, not the one pixel some apps keep.
    public static bool IsOpen(uint wanted)
    {
        bool found = false;
        EnumWindows((window, extra) =>
        {
            uint process; Box box; int cloaked;
            GetWindowThreadProcessId(window, out process);
            if (process != wanted || !IsWindowVisible(window) || IsIconic(window) || !GetWindowRect(window, out box)) return true;
            if (box.Right - box.Left < 100 || box.Bottom - box.Top < 100 || box.Left < -10000) return true;
            if (DwmGetWindowAttribute(window, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            found = true;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    public static void Press(byte[] keys)
    {
        foreach (var key in keys) keybd_event(key, 0, 0, UIntPtr.Zero);
        for (int i = keys.Length - 1; i >= 0; i--) keybd_event(keys[i], 0, 2, UIntPtr.Zero);
    }

    public static bool Wait(uint process, bool open, int ms)
    {
        timeBeginPeriod(1);
        var time = Stopwatch.StartNew();
        while (IsOpen(process) != open)
        {
            if (time.ElapsedMilliseconds > ms) return false;
            Thread.Sleep(1);
        }
        return true;
    }

    // From the last key going down until the window is there.
    public static double Open(uint process, byte[] keys)
    {
        var time = Stopwatch.StartNew();
        Press(keys);
        return Wait(process, true, 3000) ? time.Elapsed.TotalMilliseconds : -1;
    }
}
'@

function Get-Middle($Numbers) { $sorted = @($Numbers | Sort-Object); if ($sorted.Count) { $sorted[[int][Math]::Floor(($sorted.Count - 1) / 2)] } else { -1 } }
# New Windows machines ask about privacy, and now and then whether to install Linux, above every other window.
Stop-Process -Name WWAHost -Force -ErrorAction SilentlyContinue
New-Item 'HKCU:\Console\%%Startup' -Force | New-ItemProperty -Name DelegationConsole -Value '{B23D10C0-E52E-411E-9D5B-C09FDF709C7D}' -Force | Out-Null
$null = Start-ThreadJob { while ($true) { Stop-Process -Name wsl -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 300 } }
[Windows.Forms.SendKeys]::SendWait('{ESC}')

function Get-File([string] $Repo, [string] $Pattern) {
    gh release download --repo $Repo --pattern $Pattern --dir others --clobber
    Get-ChildItem others -Filter $Pattern | Select-Object -First 1
}

# Their own installers and packages, from their own releases.
$ditto = Get-File 'sabrogden/Ditto' 'DittoPortable_*.zip'
Expand-Archive $ditto others/ditto -Force
$copyq = Get-File 'hluk/CopyQ' 'copyq-*-setup.exe'
Start-Process $copyq.FullName -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CURRENTUSER' -Wait
$oddsnap = Get-File 'jasperdevs/odd-snap' 'App-OddSnap-Portable-x64.zip'
Expand-Archive $oddsnap others/oddsnap -Force
$copyqExe = @("$env:LOCALAPPDATA\Programs\CopyQ\copyq.exe", "$env:ProgramFiles\CopyQ\copyq.exe", "${env:ProgramFiles(x86)}\CopyQ\copyq.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1

New-Item -ItemType Directory -Force "$env:LOCALAPPDATA\OddClipboard" | Out-Null
'{"IsSetUp":true,"OpenModifiers":8,"OpenKey":86}' | Set-Content "$env:LOCALAPPDATA\OddClipboard\settings.json"
New-Item -ItemType Directory -Force "$env:APPDATA\OddSnap" | Out-Null
'{"HasCompletedSetup":true}' | Set-Content "$env:APPDATA\OddSnap\settings.json"
$oursExe = (Resolve-Path "$Ours\OddClipboard.exe").Path
$apps = @(
    @{ Name = 'OddClipboard'; Exe = $oursExe; Arguments = @('--background'); Keys = [byte[]](0x5B, 0x56) }
    @{ Name = 'OddClipboard with 10,000 more'; Exe = $oursExe; Arguments = @('--background'); Keys = [byte[]](0x5B, 0x56); Fill = $true }
    @{ Name = 'Ditto'; Exe = (Get-ChildItem others/ditto -Recurse -Filter Ditto.exe | Select-Object -First 1).FullName; Arguments = @(); Keys = [byte[]](0x11, 0xC0) }
    @{ Name = 'CopyQ'; Exe = $copyqExe; Arguments = @(); Keys = [byte[]](0x11, 0x10, 0x31) }
    @{ Name = 'OddSnap'; Exe = (Get-ChildItem others/oddsnap -Recurse -Filter OddSnap.exe | Where-Object DirectoryName -like '*current').FullName; Arguments = @(); Keys = $null }
)

$results = foreach ($app in $apps) {
    $name = $app.Name
    Write-Host "== $name, $($app.Exe)"
    if (-not $app.Exe) { Write-Host "COMPARE ${name}: not found"; continue }
    try {
        if ($app.Fill) {
            '{"IsSetUp":true,"OpenModifiers":8,"OpenKey":86,"KeepItems":0,"KeepDays":0}' | Set-Content "$env:LOCALAPPDATA\OddClipboard\settings.json"
            dotnet run -c Release --project src/OddClipboard.Speed -- 10000 --fill "$env:LOCALAPPDATA\OddClipboard"
        }
        $starts = foreach ($i in 1..6) {
            $time = [Diagnostics.Stopwatch]::StartNew()
            $process = if ($app.Arguments) { Start-Process $app.Exe -ArgumentList $app.Arguments -PassThru } else { Start-Process $app.Exe -PassThru }
            $null = $process.WaitForInputIdle(30000)
            $time.Elapsed.TotalMilliseconds
            Start-Sleep 4
            if ($i -lt 6) { Stop-Process $process -Force; $process.WaitForExit(); Start-Sleep 1 }
        }
        if ($name -eq 'CopyQ') {
            & $app.Exe 'setCommands([{name: "Show", isGlobalShortcut: true, globalShortcuts: ["ctrl+shift+1"], cmd: "copyq: toggle()", enable: true}])' | Out-Null
            Start-Sleep 2
        }

        # The same hundred copies for everyone.
        foreach ($i in 1..100) { [Windows.Forms.Clipboard]::SetText("Copy number $i of the comparison, with a few words in it."); Start-Sleep -Milliseconds 120 }
        Start-Sleep 5

        $opens = @()
        if ($app.Keys) {
            foreach ($i in 1..20) {
                $ms = [Look]::Open($process.Id, $app.Keys)
                if ($ms -ge 0) { $opens += $ms }
                Start-Sleep -Milliseconds 700
                if ([Look]::IsOpen($process.Id)) { [Look]::Press([byte[]](0x1B)); if (-not [Look]::Wait($process.Id, $false, 1500)) { [Look]::Press($app.Keys); $null = [Look]::Wait($process.Id, $false, 1500) } }
                Start-Sleep -Milliseconds 700
            }
        }

        Start-Sleep 45
        $process.Refresh()
        $before = $process.TotalProcessorTime
        Start-Sleep 60
        $process.Refresh()
        $busy = ($process.TotalProcessorTime - $before).TotalMilliseconds
        $counter = Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$($process.Id)"
        $row = [ordered]@{
            app = $name
            startFirstMs = [int]$starts[0]; startMs = [int](Get-Middle $starts[1..5])
            opened = $opens.Count; openFirstMs = if ($opens.Count) { [int]$opens[0] } else { -1 }; openMs = [int](Get-Middle $opens); openSlowestMs = if ($opens.Count) { [int]($opens | Measure-Object -Maximum).Maximum } else { -1 }
            memoryMb = [Math]::Round($counter.WorkingSetPrivate / 1MB, 1); allMemoryMb = [Math]::Round($process.WorkingSet64 / 1MB, 1); reservedMb = [Math]::Round($process.PrivateMemorySize64 / 1MB, 1)
            cpuMsInAMinute = [int]$busy
        }
        Write-Host "COMPARE $($row | ConvertTo-Json -Compress)"
        [pscustomobject]$row
    } catch { Write-Host "COMPARE ${name}: $_" }
    finally { if ($process -and -not $process.HasExited) { Stop-Process $process -Force }; Start-Sleep 2 }
}
$results | Format-Table | Out-String -Width 250
"## Next to other apps`n`n``````json`n$($results | ConvertTo-Json)`n``````" | Add-Content $env:GITHUB_STEP_SUMMARY
exit 0 # a job of this script still runs
