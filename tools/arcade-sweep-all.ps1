# Full arcade ROM sweep: every zip under <roms>\<board> is loaded with
# RetroTool --smoke; pass/fail, resolution and missing ROMs are recorded.
#   powershell -File tools\arcade-sweep-all.ps1 [-Root <roms root>] [-Report <tsv>]
param(
    [string]$Root = 'C:\Users\wxj85\Desktop\RetroTool\TestRoms\ARCADE\roms',
    [string]$Report = 'C:\Users\wxj85\Desktop\RetroTool\notes\reports\arcade-rom-sweep-all-20261213.tsv'
)
$ErrorActionPreference = 'Stop'
$proj = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $proj 'RetroTool.exe'
$notes = Join-Path $proj 'notes'
$env:RETROTOOL_CORE_LOG = '1'

$rows = New-Object System.Collections.Generic.List[string]
$rows.Add("board`trom`tresult`tav`tmissing")
$summary = @()
foreach ($board in @('NeoGeo','Cps1','Cps2')) {
    $dir = Join-Path $Root $board
    if (-not (Test-Path $dir)) { continue }
    $pass = 0; $fail = 0
    foreach ($zip in (Get-ChildItem $dir -Filter *.zip | Sort-Object Name)) {
        $name = $zip.BaseName
        Remove-Item (Join-Path $notes 'core.log') -ErrorAction SilentlyContinue
        Remove-Item (Join-Path $notes 'arcade-input.log') -ErrorAction SilentlyContinue
        & $exe --smoke $zip.FullName | Out-Null
        $av = ''
        $info = Join-Path $proj 'smoke-info.txt'
        if (Test-Path $info) { $m = Select-String -Path $info -Pattern '^av='; if ($m) { $av = $m.Line.Trim() } }
        $started = $false; $missing = @()
        $coreLog = Join-Path $notes 'core.log'
        if (Test-Path $coreLog) {
            $lines = Get-Content $coreLog
            $started = [bool]($lines | Where-Object { $_ -match 'Driver successfully started' })
            $missing = @($lines | Where-Object { $_ -match 'is required' } | ForEach-Object { ($_ -replace '^.*\[E\] \[FBNeo\] ','').Trim() })
        }
        $ok = $started -and ($missing.Count -eq 0)
        if ($ok) { $pass++ } else { $fail++ }
        $res = if ($ok) { 'PASS' } else { 'FAIL' }
        $miss = if ($missing.Count -eq 0) { '' } else { ($missing -join ' ; ') }
        $rows.Add(("{0}`t{1}`t{2}`t{3}`t{4}" -f $board,$name,$res,$av,$miss))
        Write-Host ("{0,-8} {1,-12} {2} {3}" -f $board,$name,$res,$av)
    }
    $summary += [pscustomobject]@{ Board=$board; Pass=$pass; Fail=$fail }
}
$tsv = ($rows -join "`r`n") + "`r`n"
[System.IO.File]::WriteAllText($Report, $tsv, (New-Object System.Text.UTF8Encoding($false)))
$summary | Format-Table -AutoSize
Write-Host ("report=" + $Report)
