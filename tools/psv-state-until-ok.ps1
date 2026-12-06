param([int]$Max = 6)
# Run VitaPong save/load until one restore succeeds (after-1s same=3), keeping screenshots.
$root = "C:\Users\wxj85\Desktop\RetroTool"
$env:RETROTOOL_KSTATE = "1"
$env:RETROTOOL_CORE_LOG = "1"
$env:RETROTOOL_SUPPRESS_DIALOGS = "1"
for ($i = 1; $i -le $Max; $i++) {
    $dir = "$root\screenshots\psv-pong-ok$i"
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item "$root\notes\core.log" -ErrorAction SilentlyContinue
    & "$root\tools\bin\PspSoakTest.exe" "$root\TestRoms\PSV\Homebrew\VitaPong.vpk" `
        "$root\cores\SONY_PLAYSTATION_VITA\core\vita3k_libretro.dll" `
        --secs 30 --click "4:1473:803" --save-at 12 --load-at 22 `
        --shot-dir $dir --shot-every 1 *> $null
    $log = Get-Content "$root\notes\core.log"
    $d = ($log | Select-String "kstate\[after-1s\]: same=") | Select-Object -First 1
    $u = ($log | Select-String "unserialize: restored") | Select-Object -First 1
    $ok = $d -and ($d.Line -match "same=3 ")
    Write-Host ("run {0}: same3={1}  {2}" -f $i, $ok, ($(if ($u) { ($u.Line -replace '^.*unserialize: ', '') } else { '' })))
    if ($ok) {
        Write-Host ("SUCCESS keeps shots in {0}" -f $dir)
        break
    }
}
