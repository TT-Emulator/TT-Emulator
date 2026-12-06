param(
    [int]$Times = 3,
    [int]$SaveAt = 12,
    [int]$LoadAt = 22,
    [int]$Secs = 30
)
# Repeat VitaPong save/load and count how often the guest is still alive after load.
# Metric: rewind-calibration samples after the load; alive if changed_pages > 30.
$ErrorActionPreference = "Continue"
$root = "C:\Users\wxj85\Desktop\RetroTool"
$env:RETROTOOL_KSTATE = "1"
$env:RETROTOOL_CORE_LOG = "1"
$env:RETROTOOL_SUPPRESS_DIALOGS = "1"

$rows = @()
for ($i = 1; $i -le $Times; $i++) {
    Remove-Item "$root\notes\core.log" -ErrorAction SilentlyContinue
    & "$root\tools\bin\PspSoakTest.exe" "$root\TestRoms\PSV\Homebrew\VitaPong.vpk" `
        "$root\cores\SONY_PLAYSTATION_VITA\core\vita3k_libretro.dll" `
        --secs $Secs --click "4:1473:803" --save-at $SaveAt --load-at $LoadAt *> $null

    $log = Get-Content "$root\notes\core.log" -ErrorAction SilentlyContinue
    $calib = $log | Select-String "rewindcalib:" | ForEach-Object { $_.Line }
    $unser = ($log | Select-String "unserialize: restored") | Select-Object -First 1
    $diff = ($log | Select-String "kstate\[after-1s\]: same=") | Select-Object -First 1
    $changed = @()
    if ($calib.Count -ge 2) {
        foreach ($c in $calib[-2..-1]) {
            if ($c -match "changed=(\d+)") { $changed += [int]$Matches[1] }
        }
    }
    $alive = ($changed.Count -gt 0) -and (($changed | Measure-Object -Maximum).Maximum -gt 30)
    $rows += [pscustomobject]@{
        run     = $i
        alive   = $alive
        changed = ($changed -join ",")
        unser   = if ($unser) { ($unser.Line -replace "^.*unserialize: ", "") } else { "" }
        after   = if ($diff) { ($diff.Line -replace "^.*after-1s\]: ", "") } else { "" }
    }
    Write-Host ("run {0}: alive={1} changed={2}" -f $i, $alive, ($changed -join ","))
}
Write-Host ""
$rows | Format-List
$ok = ($rows | Where-Object { $_.alive }).Count
Write-Host ("PASS {0}/{1}" -f $ok, $Times)
