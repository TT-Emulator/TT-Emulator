# 【已归档/不是当前交付口径】2026-12-20 晚起 NDS 联机回到 ttver1 同步直跑；本脚本用 NdsLinkAsyncProbe（需 ttver2/3 retro_tt_mp_cancel）
# 对当前交付的 ttver1 核心会 FATAL：lacks retro_tt_mp_cancel。保留仅作 ttver2/3 实验记录。正式验收入口 = tools\NdsAcceptance.ps1。
# NDS 联机验收脚本（ttver3 低延迟异步 worker，探针双实例，180 秒进比赛）
# 用法：
#   powershell -ExecutionPolicy Bypass -File tools\NdsAcceptance.ps1
#   -Core D:\path\melondsds_libretro.dll -Secs 180 -Label myrun
# 结果写到 _scratch\accept-<label>-<时间>\ ，并打印 PASS/FAIL 摘要。
#
# ttver2/ttver3（2026-12-20）后的口径变化：
# - 探针换成 tools\bin\NdsLinkAsyncProbe.exe：后台 worker 跑 retro_run，呈现线程固定 60Hz。
# - 旧脚本统计的 frame_ms 是同步 retro_run 的耗时；异步后它只会卡 worker，不再卡呈现，
#   所以那个指标不再代表玩家感受到的卡顿。新指标：
#     underJoin / underSteady = 呈现 tick 到点时还没有新模拟帧的次数（=屏幕重复旧帧）。
#     tickAvg/tickP99/tickMax   = 呈现 tick 的实际间隔（固定 60Hz 排帧开销）。
#     workerSlow               = worker 单帧 >20ms 次数，只作诊断：由 30 帧缓冲吸收。
# - ttver3 用户复测反馈：ttver2 的 lead30≈500ms 太离谱 + 入会成功率低；改为 lead4≈67ms +
#   核心 base6/max12。低延迟不再要求“零缺口”，改为低延迟预算：入会/稳态窗口各 <=30 次缺口
#   （实测 lead4 稳态约 21~26 次/150s≈0.15 次/秒；lead30 是 0 次但延迟不可接受）。
# - PASS：双方链路到结束、真实比赛截图、入会/稳态窗口呈现缺口均 <=StableUnderLimit（默认30）。
param(
    [string]$Rom = '',
    [string]$Core = '',
    [int]$Secs = 180,
    [string]$Label = 'run',
    [int]$PortBase = 49300,
    [int]$Lead = 4,
    [int]$StableUnderLimit = 30
)
$ErrorActionPreference='Stop'
$R = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($Rom)) { $Rom = Join-Path $R 'TestRoms\NDS\024.马里赛车DS(简)(汉)(廖小强).nds' }
if ([string]::IsNullOrEmpty($Core)) { $Core = Join-Path $R 'cores\NINTENDO_DS\core\melondsds_libretro.dll' }
$probe = Join-Path $R 'tools\bin\NdsLinkAsyncProbe.exe'
if (-not (Test-Path $probe)) { throw "缺少异步探针：$probe（先跑 tools\build-tools.ps1）" }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $R ("_scratch\accept-" + $Label + "-" + $stamp)
New-Item -ItemType Directory -Force $out | Out-Null

# 已证实能走到真实比赛的脚本；P2 在 1450 首次选组后增加 5 次间隔重试，
# 避免首次入会失败（游戏报错/回列表）时脚本卡住 30~50 秒。
$s1='600:DOWN:5,660:A:5,1150:A:5,2500:A:5,2800:A:5,3100:A:5,3400:A:5,3700:A:5,4000:A:5,4800:DOWN:3,4870:DOWN:3,4940:DOWN:3,5010:DOWN:3,5080:DOWN:3,5150:DOWN:3,5300:A:5,5700:A:5,6100:A:5,6300:A:5,6600:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400'
$t1='900:128x351:8,2000:128x350:8,4400:128x340:8,4500:128x350:8,4600:128x360:8,4700:128x370:8'
$s2='600:DOWN:5,660:A:5,1450:A:5,1540:A:5,1630:A:5,1720:A:5,1810:A:5,1900:A:5,3400:A:5,3700:A:5,4000:A:5,4600:A:5,5000:A:5,6300:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400'
$t2='1200:128x215:8'

$env:RETROTOOL_MP_STATS='1'
$p1=Start-Process -FilePath $probe -ArgumentList @('--rom',('"'+$Rom+'"'),'--role','1','--port',"$PortBase",'--secs',"$Secs",'--core',('"'+$Core+'"'),'--load-save','--lead',"$Lead",'--script',('"'+$s1+'"'),'--touch',('"'+$t1+'"'),'--frame-csv',('"'+$out+'\p1.csv"'),'--shot-every','600','--shot-dir',('"'+$out+'\p1"'),'--log',('"'+$out+'\p1.log"')) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p1.out.txt" -RedirectStandardError "$out\p1.err.txt"
Start-Sleep -Milliseconds 400
$p2=Start-Process -FilePath $probe -ArgumentList @('--rom',('"'+$Rom+'"'),'--role','2','--port',"$PortBase",'--secs',"$Secs",'--core',('"'+$Core+'"'),'--load-save','--lead',"$Lead",'--script',('"'+$s2+'"'),'--touch',('"'+$t2+'"'),'--frame-csv',('"'+$out+'\p2.csv"'),'--shot-every','600','--shot-dir',('"'+$out+'\p2"'),'--log',('"'+$out+'\p2.log"')) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p2.out.txt" -RedirectStandardError "$out\p2.err.txt"
$p1.WaitForExit(($Secs+80)*1000) | Out-Null; $p2.WaitForExit(($Secs+80)*1000) | Out-Null
if (-not $p1.HasExited) { try { $p1.Kill() } catch {} }
if (-not $p2.HasExited) { try { $p2.Kill() } catch {} }

function Measure-Role($csv, $role) {
    $rows = Import-Csv $csv
    if (-not $rows) { return $null }
    # 真实入会点：P1 首次收到 >=50 个包（此前 P2 的探测/加入突发不会达到这个数），P2 首次发出 >=50 个包。
    $join = $null
    foreach ($r in $rows) {
        if ($role -eq 1) { if ([int]$r.np_in -ge 50) { $join = [int]$r.tick; break } }
        else { if ([int]$r.np_out -ge 50) { $join = [int]$r.tick; break } }
    }
    if ($null -eq $join) { return [pscustomobject]@{ Join=$null; N=0; LinkEnd=$false; UnderJoin=0; UnderSteady=0; UnderTotal=0 } }
    $total = [int]$rows[-1].tick
    $jend = [math]::Min($join + 179, $total)
    $send = [math]::Min($join + 119, $total - 1)
    $send = [math]::Max($send, $jend)
    $look = $total - 30
    if ($look -le $send) { $look = $total }

    function CumAt($tick) {
        foreach ($r in $rows) { if ([int]$r.tick -ge $tick) { return [int]$r.under_cum } }
        return [int]$rows[-1].under_cum
    }
    $uJoin0 = CumAt $join
    $uJoin1 = CumAt ($jend + 1)
    $uSteady0 = CumAt $send
    $uSteady1 = CumAt ($look + 1)
    $underJoin = $uJoin1 - $uJoin0
    $underSteady = $uSteady1 - $uSteady0
    $underTotal = [int]$rows[-1].under_cum

    $sel = @($rows | Where-Object { [int]$_.tick -gt $send -and [int]$_.tick -le $look })
    $dts = New-Object System.Collections.Generic.List[double]
    $prevWall = $null
    foreach ($r in $sel) {
        $w = [double]$r.wall_ms
        if ($null -ne $prevWall) { $dts.Add($w - $prevWall) | Out-Null }
        $prevWall = $w
    }
    if ($dts.Count -eq 0) { return [pscustomobject]@{ Join=$join; N=0; LinkEnd=$false; UnderJoin=$underJoin; UnderSteady=$underSteady; UnderTotal=$underTotal } }
    $s = @($dts | Sort-Object)
    $wallSpan = ([double]$sel[-1].wall_ms - [double]$sel[0].wall_ms) / 1000.0
    $emuSpan = ([int]$sel[-1].completed - [int]$sel[0].completed)
    $last = 0; $lastFrame = 0
    foreach ($r in $rows) { $v=[int]$r.np_in; if ($v -gt $last) { $last=$v; $lastFrame=[int]$r.tick } }
    [pscustomobject]@{
        Join=$join; N=$sel.Count;
        TickAvg=[math]::Round((($dts | Measure-Object -Average).Average),2);
        TickP99=[math]::Round($s[[math]::Min($s.Count-1,[int]($s.Count*0.99))],2);
        TickMax=[math]::Round(($dts | Measure-Object -Maximum).Maximum,2);
        UnderJoin=$underJoin; UnderSteady=$underSteady; UnderTotal=$underTotal;
        EmuFps=[math]::Round($emuSpan/[math]::Max(0.001,$wallSpan),2);
        WorkerSlow=[int]$rows[-1].slow_cum;
        LinkEnd=($lastFrame -ge ($total - 30));
        LastInFrame=$lastFrame; Total=$total
    }
}

$m1 = Measure-Role (Join-Path $out 'p1.csv') 1
$m2 = Measure-Role (Join-Path $out 'p2.csv') 2
$shot = Join-Path $out 'p1\r1-f9601.png'
$shotOk = (Test-Path $shot) -and ((Get-Item $shot).Length -gt 10000)

$pass = ($m1.N -gt 1200) -and ($m2.N -gt 1200) -and $m1.LinkEnd -and $m2.LinkEnd -and $shotOk `
        -and ($m1.UnderJoin -le $StableUnderLimit) -and ($m2.UnderJoin -le $StableUnderLimit) `
        -and ($m1.UnderSteady -le $StableUnderLimit) -and ($m2.UnderSteady -le $StableUnderLimit)
"core      = $Core"
"output    = $out"
"lead      = $Lead frames"
"P1 join=$($m1.Join) n=$($m1.N) tickAvg=$($m1.TickAvg) tickP99=$($m1.TickP99) tickMax=$($m1.TickMax) underJoin=$($m1.UnderJoin) underSteady=$($m1.UnderSteady) underTotal=$($m1.UnderTotal) emuFps=$($m1.EmuFps) workerSlow=$($m1.WorkerSlow) linkEnd=$($m1.LinkEnd)"
"P2 join=$($m2.Join) n=$($m2.N) tickAvg=$($m2.TickAvg) tickP99=$($m2.TickP99) tickMax=$($m2.TickMax) underJoin=$($m2.UnderJoin) underSteady=$($m2.UnderSteady) underTotal=$($m2.UnderTotal) emuFps=$($m2.EmuFps) workerSlow=$($m2.WorkerSlow) linkEnd=$($m2.LinkEnd)"
"raceShot  = $shotOk ($(if (Test-Path $shot) { (Get-Item $shot).Length } else { 'missing' }))"
if ($pass) { "RESULT    = PASS" } else { "RESULT    = FAIL" }
