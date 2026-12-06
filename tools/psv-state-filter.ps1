param(
    [int]$Times = 6,
    [string]$Keep = "",
    [string]$Only = "",
    [int]$SaveAt = 12,
    [int]$LoadAt = 20,
    [int]$Secs = 26
)
# Run VitaPong save/load N times with a page-name filter and report the success rate.
# Success = the guest is still alive after loading (rewind-calib changed_pages > 30).
$root = "C:\Users\wxj85\Desktop\RetroTool"
$env:RETROTOOL_KSTATE = "1"
$env:RETROTOOL_CORE_LOG = "1"
$env:RETROTOOL_SUPPRESS_DIALOGS = "1"
if ($Keep) { $env:RETROTOOL_STATE_KEEP = $Keep } else { Remove-Item Env:RETROTOOL_STATE_KEEP -ErrorAction SilentlyContinue }
if ($Only) { $env:RETROTOOL_STATE_ONLY = $Only } else { Remove-Item Env:RETROTOOL_STATE_ONLY -ErrorAction SilentlyContinue }
Write-Host ("KEEP=[{0}] ONLY=[{1}]" -f $Keep, $Only)

$ok = 0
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
    if ($alive) { $ok++ }
    $kept = ""
    if ($unser -and $unser.Line -match "keptByName=(\d+)") { $kept = $Matches[1] }
    Write-Host ("run {0}: alive={1,-5} changed={2,-6} kept={3}" -f $i, $alive, ($changed -join ","), $kept)
}
Write-Host ("PASS {0}/{1}" -f $ok, $Times)
