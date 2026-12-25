# NDS 联机 · 同步直跑（11-28 ttver1 稳定路线，2026-12-20 晚起的正式口径）验收脚本
# 与历史 NdsAcceptance（同步探针 NdsLinkProbe）同口径：逐帧量 retro_run 的 frame_ms。
# 用法：
#   powershell -ExecutionPolicy Bypass -File tools\NdsAcceptance.ps1 -Secs 180 -Label sync1 -PortBase 50300
# 结果写到 _scratch\sync-<label>-<时间>\ ，并打印 PASS/FAIL 摘要。
# 判定沿用 11-28 的口径：链路保持到结束 + 真实比赛截图 + 入会窗口 >33ms 帧数（预算参数可调）。
param(
    [string]$Rom = '',
    [string]$Core = '',
    [int]$Secs = 180,
    [string]$Label = 'sync',
    [int]$PortBase = 50300,
    [int]$JoinGt33Limit = 30
)
$ErrorActionPreference='Stop'
$R = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($Rom)) { $Rom = Join-Path $R 'TestRoms\NDS\024.马里赛车DS(简)(汉)(廖小强).nds' }
if ([string]::IsNullOrEmpty($Core)) { $Core = Join-Path $R 'cores\NINTENDO_DS\core\melondsds_libretro.dll' }
$probe = Join-Path $R 'tools\bin\NdsLinkProbe.exe'
if (-not (Test-Path $probe)) { throw "缺少同步探针：$probe" }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $R ("_scratch\sync-" + $Label + "-" + $stamp)
New-Item -ItemType Directory -Force $out | Out-Null

# 与历史 180s 验收相同的脚本；P2 加入使用 >=50 包作为入会点（与 12-20 cur1 口径一致）。
$s1='600:DOWN:5,660:A:5,1150:A:5,2500:A:5,2800:A:5,3100:A:5,3400:A:5,3700:A:5,4000:A:5,4800:DOWN:3,4870:DOWN:3,4940:DOWN:3,5010:DOWN:3,5080:DOWN:3,5150:DOWN:3,5300:A:5,5700:A:5,6100:A:5,6300:A:5,6600:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400'
$t1='900:128x351:8,2000:128x350:8,4400:128x340:8,4500:128x350:8,4600:128x360:8,4700:128x370:8'
$s2='600:DOWN:5,660:A:5,1450:A:5,1540:A:5,1630:A:5,1720:A:5,1810:A:5,1900:A:5,3400:A:5,3700:A:5,4000:A:5,4600:A:5,5000:A:5,6300:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400'
$t2='1200:128x215:8'

# 11-28 验收没有开 RETROTOOL_MP_STATS（每秒 fprintf 到重定向 stderr）——不要引入这个变量。
$env:RETROTOOL_MP_STATS=$null
# 补上和真实前端 Link 模式同一组核心选项（探针自己只设了一部分；见 MainForm.ApplyNdsCoreOptions(linkMode:true)）。
$feOpts=@('--opt','melonds_number_of_screen_layouts=2','--opt','melonds_screen_layout2=top-bottom','--opt','melonds_screen_gap=0','--opt','melonds_show_cursor=disabled','--opt','melonds_audio_interpolation=cubic')
$p1=Start-Process -FilePath $probe -ArgumentList (@('--rom',('"'+$Rom+'"'),'--role','1','--port',"$PortBase",'--secs',"$Secs",'--core',('"'+$Core+'"'),'--load-save','--script',('"'+$s1+'"'),'--touch',('"'+$t1+'"'),'--frame-csv',('"'+$out+'\p1.csv"'),'--shot-every','600','--shot-dir',('"'+$out+'\p1"'),'--log',('"'+$out+'\p1.log"')) + $feOpts) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p1.out.txt" -RedirectStandardError "$out\p1.err.txt"
Start-Sleep -Milliseconds 400
$p2=Start-Process -FilePath $probe -ArgumentList (@('--rom',('"'+$Rom+'"'),'--role','2','--port',"$PortBase",'--secs',"$Secs",'--core',('"'+$Core+'"'),'--load-save','--script',('"'+$s2+'"'),'--touch',('"'+$t2+'"'),'--frame-csv',('"'+$out+'\p2.csv"'),'--shot-every','600','--shot-dir',('"'+$out+'\p2"'),'--log',('"'+$out+'\p2.log"')) + $feOpts) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p2.out.txt" -RedirectStandardError "$out\p2.err.txt"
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
    $sel = $rows | Where-Object { [int]$_.frame -ge ($join + 120) }
    $ms = @(); foreach ($r in $sel) { $ms += [double]$r.frame_ms }
    $jsel = $rows | Where-Object { [int]$_.frame -ge $join -and [int]$_.frame -lt ($join + 180) }
    $jms = @(); foreach ($r in $jsel) { $jms += [double]$r.frame_ms }
    if ($ms.Count -eq 0) { return [pscustomobject]@{ Join=$join; N=0; LinkEnd=$false } }
    $s = $ms | Sort-Object
    $last = 0; $lastFrame = 0
    foreach ($r in $rows) { $v=[int]$r.np_in; if ($v -gt $last) { $last=$v; $lastFrame=[int]$r.frame } }
    $total = [int]$rows[-1].frame
    [pscustomobject]@{
        Join=$join; N=$ms.Count;
        Avg=[math]::Round((($ms | Measure-Object -Average).Average),2);
        P99=[math]::Round($s[[math]::Min($s.Count-1,[math]::Floor($ms.Count*0.99))],2);
        Gt33=($ms | Where-Object { $_ -gt 33 }).Count;
        JoinGt33=($jms | Where-Object { $_ -gt 33 }).Count;
        JoinMax=[math]::Round(($jms | Measure-Object -Maximum).Maximum,1);
        Max=[math]::Round(($ms | Measure-Object -Maximum).Maximum,1);
        LinkEnd=($lastFrame -ge ($total - 30));
        LastInFrame=$lastFrame; Total=$total
    }
}

$m1 = Measure-Role (Join-Path $out 'p1.csv') 1
$m2 = Measure-Role (Join-Path $out 'p2.csv') 2
$shot = Join-Path $out 'p1\r1-f9600.png'
$shotOk = (Test-Path $shot) -and ((Get-Item $shot).Length -gt 10000)

$pass = ($m1.N -gt 1200) -and ($m2.N -gt 1200) -and $m1.LinkEnd -and $m2.LinkEnd -and $shotOk `
        -and ($m1.JoinGt33 -le $JoinGt33Limit) -and ($m2.JoinGt33 -le $JoinGt33Limit)
"core      = $Core"
"output    = $out"
"P1 join=$($m1.Join) n=$($m1.N) avg=$($m1.Avg) p99=$($m1.P99) gt33=$($m1.Gt33) joinGt33=$($m1.JoinGt33) joinMax=$($m1.JoinMax) linkEnd=$($m1.LinkEnd)"
"P2 join=$($m2.Join) n=$($m2.N) avg=$($m2.Avg) p99=$($m2.P99) gt33=$($m2.Gt33) joinGt33=$($m2.JoinGt33) joinMax=$($m2.JoinMax) linkEnd=$($m2.LinkEnd)"
"raceShot  = $shotOk ($(if (Test-Path $shot) { (Get-Item $shot).Length } else { 'missing' }))"
if ($pass) { "RESULT    = PASS" } else { "RESULT    = FAIL" }
