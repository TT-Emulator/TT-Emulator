# Run the multiboot client_data experiment matrix:
#   mode 0 = {FF,cc,FF} (per-slot, absent=FF)   -> mbtest.gba
#   mode 1 = {cc,cc,cc}                          -> mbtest_cd1.gba
#   mode 2 = {cc,0,0}                            -> mbtest_cd2.gba
# For each: BIOS-only slave (join) + master (host), then report the slave's
# EWRAM+C0 words and final screen colour.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$lt = Join-Path $root 'build\link-test'
$probe = Join-Path $root 'BootProbe.exe'
$core = Join-Path $root 'cores\NINTENDO_GAME_BOY\core\mgba_libretro.dll'
$sc = Join-Path $root '_scratch'
Add-Type -AssemblyName System.Drawing

foreach ($mode in 0, 1, 2) {
    $rom = if ($mode -eq 0) { 'mbtest.gba' } else { "mbtest_cd$mode.gba" }
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $lt 'build-mbtest.ps1') -CdMode $mode | Out-Null
    $port = 24920 + $mode
    $slaveOut = Join-Path $sc "cd$mode-slave-out.txt"
    $masterOut = Join-Path $sc "cd$mode-master-out.txt"
    $slavePng = Join-Path $sc "cd$mode-slave.png"
    $masterPng = Join-Path $sc "cd$mode-master.png"

    $env:RETROTOOL_LINK_PORT = "$port"
    $env:RETROTOOL_LINK_ADDRESS = '127.0.0.1'
    $env:RETROTOOL_LINK_MODE = 'join'
    $sp = Start-Process $probe -ArgumentList @($core, '12', $slavePng) -PassThru -NoNewWindow `
        -RedirectStandardError (Join-Path $sc "cd$mode-slave-err.txt") -RedirectStandardOutput $slaveOut
    Start-Sleep -Seconds 3
    $env:RETROTOOL_LINK_MODE = 'host'
    $mp = Start-Process $probe -ArgumentList @($core, '8', $masterPng, (Join-Path $lt $rom)) -PassThru -NoNewWindow `
        -RedirectStandardError (Join-Path $sc "cd$mode-master-err.txt") -RedirectStandardOutput $masterOut
    $mp.WaitForExit(); $sp.WaitForExit()

    $c0 = (Select-String -Path $slaveOut -Pattern 'EWRAM\+C0' | Select-Object -First 1).Line
    $dbg = (Select-String -Path $masterOut -Pattern 'magic=' | Select-Object -First 1).Line
    $col = 'n/a'
    if (Test-Path $slavePng) {
        $b = [System.Drawing.Bitmap]::FromFile($slavePng)
        $c = $b.GetPixel(120, 80)
        $col = "($($c.R),$($c.G),$($c.B))"
        $b.Dispose()
    }
    "=== mode $mode ($rom) ==="
    "  $dbg"
    "  $c0"
    "  slave frame: $col"
}
