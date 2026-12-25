# Arcade ROM sweep: run a sample per board folder with RetroTool --smoke and
# collect pass/fail, resolution, missing ROMs and key panel.
#   powershell -File tools\arcade-sweep.ps1 [-Root <roms root>] [-Report <tsv>]
param(
    [string]$Root = 'C:\Users\wxj85\Desktop\RetroTool\TestRoms\ARCADE\roms',
    [string]$Report = 'C:\Users\wxj85\Desktop\RetroTool\notes\reports\arcade-rom-sweep-20261213.tsv'
)
$ErrorActionPreference = 'Stop'
$proj = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $proj 'RetroTool.exe'
$notes = Join-Path $proj 'notes'

$samples = [ordered]@{
    'NeoGeo' = @('mslug','mslug2','mslug3','mslugx','kof98','kof2002','kof2003','samsho2','samsho5','garou','2020bb','svc')
    'Cps1'   = @('ffight','dino','knights','punisher','1941','ghouls','sf2','sf2ce','wof')
    'Cps2'   = @('ssf2','ddsom','msh','mvsc','progear','gigawing','dimahoo','avsp','sfa3','xmvsf')
}

$env:RETROTOOL_CORE_LOG = '1'
$rows = New-Object System.Collections.Generic.List[string]
$rows.Add("board`trom`tresult`tav`tmissing`tpanel")
$summary = @()
foreach ($board in $samples.Keys) {
    $pass = 0; $fail = 0; $skip = 0
    foreach ($name in $samples[$board]) {
        $zip = Join-Path $Root (Join-Path $board ($name + '.zip'))
        if (-not (Test-Path $zip)) { $skip++; Write-Host ("skip {0}/{1} (not found)" -f $board,$name); continue }
        Remove-Item (Join-Path $notes 'core.log') -ErrorAction SilentlyContinue
        Remove-Item (Join-Path $notes 'arcade-input.log') -ErrorAction SilentlyContinue
        & $exe --smoke $zip | Out-Null
        $av = ''
        $info = Join-Path $proj 'smoke-info.txt'
        if (Test-Path $info) { $m = Select-String -Path $info -Pattern '^av='; if ($m) { $av = $m.Line.Trim() } }
        $coreLog = Join-Path $notes 'core.log'
        $started = $false; $missing = @()
        if (Test-Path $coreLog) {
            $lines = Get-Content $coreLog
            $started = [bool]($lines | Where-Object { $_ -match 'Driver successfully started' })
            $missing = @($lines | Where-Object { $_ -match 'is required' } | ForEach-Object { ($_ -replace '^.*\[E\] \[FBNeo\] ','').Trim() })
        }
        $panel = ''
        $ai = Join-Path $notes 'arcade-input.log'
        if (Test-Path $ai) {
            $pl = Get-Content $ai | Where-Object { $_ -match 'panel=' } | Select-Object -First 1
            if ($pl) { $panel = ($pl -replace '^.*panel=','').Trim() }
        }
        $ok = $started -and ($missing.Count -eq 0)
        if ($ok) { $pass++ } else { $fail++ }
        $res = if ($ok) { 'PASS' } else { 'FAIL' }
        $miss = if ($missing.Count -eq 0) { '' } else { ($missing -join ' ; ') }
        $rows.Add(("{0}`t{1}`t{2}`t{3}`t{4}`t{5}" -f $board,$name,$res,$av,$miss,$panel))
        Write-Host ("{0,-8} {1,-10} {2}  {3}" -f $board,$name,$res,$av)
    }
    $summary += [pscustomobject]@{ Board=$board; Pass=$pass; Fail=$fail; Skip=$skip }
}
$tsv = ($rows -join "`r`n") + "`r`n"
[System.IO.File]::WriteAllText($Report, $tsv, (New-Object System.Text.UTF8Encoding($false)))
$summary | Format-Table -AutoSize
Write-Host ("report=" + $Report)
