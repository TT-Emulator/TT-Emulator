# Arcade board input-table probe (no copyrighted ROM needed):
# create an EMPTY zip named after a romset, let FBNeo load the driver, read the
# nSwitchCode table from notes\arcade-input.log, and print the panel mapping.
#   powershell -File tools\arcade-table-probe.ps1 [-Names ffight,sf2,mslug,kov,kov3]
# Empty zip = PK\x05\x06 + 18 zero bytes; FBNeo trusts the file name, so it inits
# the driver's inputs (it will show a red "missing ROM" screen, which is fine here).
param(
    [string]$Names = 'ffight,sf2,mslug,kov,kov3,mslug,neogeo'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$temp = Join-Path $env:TEMP 'rt-arcade-table'
New-Item -ItemType Directory -Force $temp | Out-Null
$empty = [byte[]](80, 75, 5, 6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)
$logPath = Join-Path $root 'notes\arcade-input.log'
$exe = Join-Path $root 'RetroTool.exe'

foreach ($raw in $Names.Split(',')) {
    $n = $raw.Trim()
    if (-not $n) { continue }
    $zip = Join-Path $temp ($n + '.zip')
    [System.IO.File]::WriteAllBytes($zip, $empty)
    Remove-Item $logPath -ErrorAction SilentlyContinue
    & $exe --smoke $zip | Out-Null
    $line = Get-Content $logPath -ErrorAction SilentlyContinue |
        Where-Object { $_ -match 'panel=' } | Select-Object -First 1
    if ($line) { Write-Host ("{0}: {1}" -f $n, $line) }
    else { Write-Host ("{0}: (no log)" -f $n) }
}
Write-Host ("log=" + $logPath)
