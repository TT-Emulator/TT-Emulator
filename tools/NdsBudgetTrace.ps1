# NDS 联机 · 时间预算只读 trace 运行器（ttver4 experiment）
# 与 NdsAcceptance.ps1 相同的探针/脚本；额外给 P1/P2 各自设置 RETROTOOL_MP_BUDGET_LOG（核心 ttver4 会写事件日志）。
# 不开 RETROTOOL_MP_STATS（stderr 每秒刷屏有嫌疑）。
param(
    [string]$Rom = '',
    [string]$Core = 'C:\dev\melondsds-build-budget\src\libretro\melondsds_libretro.dll',
    [int]$Secs = 120,
    [string]$Label = 'trace',
    [int]$PortBase = 50500
)
$ErrorActionPreference='Stop'
$R = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($Rom)) { $Rom = Join-Path $R 'TestRoms\NDS\024.马里赛车DS(简)(汉)(廖小强).nds' }
$probe = Join-Path $R 'tools\bin\NdsLinkProbe.exe'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $R ("_scratch\budget-" + $Label + "-" + $stamp)
New-Item -ItemType Directory -Force $out | Out-Null

$s1='600:DOWN:5,660:A:5,1150:A:5,2500:A:5,2800:A:5,3100:A:5,3400:A:5,3700:A:5,4000:A:5,4800:DOWN:3,4870:DOWN:3,4940:DOWN:3,5010:DOWN:3,5080:DOWN:3,5150:DOWN:3,5300:A:5,5700:A:5,6100:A:5,6300:A:5,6600:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400'
$t1='900:128x351:8,2000:128x350:8,4400:128x340:8,4500:128x350:8,4600:128x360:8,4700:128x370:8'
$s2='600:DOWN:5,660:A:5,1450:A:5,1540:A:5,1630:A:5,1720:A:5,1810:A:5,1900:A:5,3400:A:5,3700:A:5,4000:A:5,4600:A:5,5000:A:5,6300:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400'
$t2='1200:128x215:8'

$env:RETROTOOL_MP_STATS=$null
$env:RETROTOOL_MP_BUDGET_LOG = Join-Path $out 'p1.budget.log'
$env:RETROTOOL_MP_REPLY_LOG = Join-Path $out 'p1.reply.log'
$p1=Start-Process -FilePath $probe -ArgumentList @('--rom',('"'+$Rom+'"'),'--role','1','--port',"$PortBase",'--secs',"$Secs",'--core',('"'+$Core+'"'),'--load-save','--script',('"'+$s1+'"'),'--touch',('"'+$t1+'"'),'--frame-csv',('"'+$out+'\p1.csv"'),'--shot-every','600','--shot-dir',('"'+$out+'\p1"'),'--log',('"'+$out+'\p1.log"')) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p1.out.txt" -RedirectStandardError "$out\p1.err.txt"
Start-Sleep -Milliseconds 400
$env:RETROTOOL_MP_BUDGET_LOG = Join-Path $out 'p2.budget.log'
$env:RETROTOOL_MP_REPLY_LOG = Join-Path $out 'p2.reply.log'
$p2=Start-Process -FilePath $probe -ArgumentList @('--rom',('"'+$Rom+'"'),'--role','2','--port',"$PortBase",'--secs',"$Secs",'--core',('"'+$Core+'"'),'--load-save','--script',('"'+$s2+'"'),'--touch',('"'+$t2+'"'),'--frame-csv',('"'+$out+'\p2.csv"'),'--shot-every','600','--shot-dir',('"'+$out+'\p2"'),'--log',('"'+$out+'\p2.log"')) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p2.out.txt" -RedirectStandardError "$out\p2.err.txt"
$env:RETROTOOL_MP_BUDGET_LOG=$null
$env:RETROTOOL_MP_REPLY_LOG=$null
$p1.WaitForExit(($Secs+80)*1000) | Out-Null; $p2.WaitForExit(($Secs+80)*1000) | Out-Null
if (-not $p1.HasExited) { try { $p1.Kill() } catch {} }
if (-not $p2.HasExited) { try { $p2.Kill() } catch {} }

function Measure-Role($csv, $role) {
    $rows = Import-Csv $csv
    if (-not $rows) { return $null }
    $join = $null
    foreach ($r in $rows) {
        if ($role -eq 1) { if ([int]$r.np_in -ge 50) { $join = [int]$r.frame; break } }
        else { if ([int]$r.np_out -ge 50) { $join = [int]$r.frame; break } }
    }
    if ($null -eq $join) { return [pscustomobject]@{ Join=$null; N=0; LinkEnd=$false } }
    # P2 can spend its last recorded frame waiting after P1 has already exited
    # (observed: one 16.7s shutdown tail frame). It is not gameplay; exclude
    # frames >1s from steady-state stats and report the count separately.
    $tailOutliers = @($rows | Where-Object { [int]$_.frame -ge ($join + 120) -and [double]$_.frame_ms -gt 1000 }).Count
    $sel = $rows | Where-Object { [int]$_.frame -ge ($join + 120) -and [double]$_.frame_ms -le 1000 }
    $ms = @(); foreach ($r in $sel) { $ms += [double]$r.frame_ms }
    if ($ms.Count -eq 0) { return [pscustomobject]@{ Join=$join; N=0; LinkEnd=$false } }
    $s = $ms | Sort-Object
    $last = 0; $lastFrame = 0
    foreach ($r in $rows) { $v=[int]$r.np_in; if ($v -gt $last) { $last=$v; $lastFrame=[int]$r.frame } }
    $total = [int]$rows[-1].frame
    [pscustomobject]@{ Join=$join; N=$ms.Count; Avg=[math]::Round((($ms | Measure-Object -Average).Average),2); P99=[math]::Round($s[[math]::Min($s.Count-1,[math]::Floor($ms.Count*0.99))],2); Gt33=($ms | Where-Object { $_ -gt 33 }).Count; LinkEnd=($lastFrame -ge ($total - 30)); Total=$total; LastIn=$lastFrame; TailOutliers=$tailOutliers }
}
$m1=Measure-Role "$out\p1.csv" 1; $m2=Measure-Role "$out\p2.csv" 2
"output=$out"
        "P1 join=$($m1.Join) n=$($m1.N) avg=$($m1.Avg) p99=$($m1.P99) gt33=$($m1.Gt33) linkEnd=$($m1.LinkEnd) total=$($m1.Total) tailOutliers=$($m1.TailOutliers)"
        "P2 join=$($m2.Join) n=$($m2.N) avg=$($m2.Avg) p99=$($m2.P99) gt33=$($m2.Gt33) linkEnd=$($m2.LinkEnd) total=$($m2.Total) tailOutliers=$($m2.TailOutliers)"
        Get-ChildItem $out -Filter '*.budget.log' | ForEach-Object { "{0} lines={1} bytes={2}" -f $_.Name,(Get-Content $_.FullName | Measure-Object -Line).Lines,$_.Length }
        Get-ChildItem $out -Filter '*.reply.log' | ForEach-Object { "{0} lines={1} bytes={2}" -f $_.Name,(Get-Content $_.FullName | Measure-Object -Line).Lines,$_.Length }
