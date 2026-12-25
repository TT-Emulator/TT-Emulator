# NDS 联机 · LAN 延迟下的“大厅驻留”最小活性测试。
# 只驱动到双方进入 2/8 大厅，不再发送后续菜单按键：
# 这样两端都停在联机通信循环里，不会因固定帧号按键脚本与慢帧错位而误判链路。
param(
    [string]$Rom = '',
    [string]$Core = '',
    [int]$Secs = 60,
    [int]$DelayMs = 0,
    [int]$JitterMs = 0,
    [int]$TimeoutMs = 0,
    [int]$MaxMs = 0,
    [string]$Label = 'lanlive',
    [int]$PortBase = 51700
)
$ErrorActionPreference='Stop'
$R = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($Rom)) { $Rom = Join-Path $R 'TestRoms\NDS\024.马里赛车DS(简)(汉)(廖小强).nds' }
if ([string]::IsNullOrEmpty($Core)) { $Core = Join-Path $R 'cores\NINTENDO_DS\core\melondsds_libretro.dll' }
$probe = Join-Path $R 'tools\bin\NdsLinkProbe.exe'
if (-not (Test-Path $probe)) { throw "缺少同步探针：$probe" }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $R ("_scratch\lanlive-" + $Label + "-" + $stamp)
New-Item -ItemType Directory -Force $out | Out-Null

# 取已验证能进大厅的完整脚本；把 1800 帧以后的全部按键推迟 100000 帧，等于
# 两边约 1800 帧进入 2/8 大厅后不再有任何菜单操作（不依赖改动后的探针分支）。
$s1='600:DOWN:5,660:A:5,1150:A:5,2500:A:5,2800:A:5,3100:A:5,3400:A:5,3700:A:5,4000:A:5,4800:DOWN:3,4870:DOWN:3,4940:DOWN:3,5010:DOWN:3,5080:DOWN:3,5150:DOWN:3,5300:A:5,5700:A:5,6100:A:5,6300:A:5,6600:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400'
$s2='600:DOWN:5,660:A:5,1450:A:5,1540:A:5,1630:A:5,1720:A:5,1810:A:5,1900:A:5,3400:A:5,3700:A:5,4000:A:5,4600:A:5,5000:A:5,6300:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400'
function Shift-LatePresses([string]$script, [int]$stop) {
    $parts = $script.Split(',') | ForEach-Object {
        $f = $_.Split(':')
        if ([int]$f[0] -gt $stop) { $f[0] = [string]([int]$f[0] + 100000) }
        $f -join ':'
    }
    return $parts -join ','
}
$s1 = Shift-LatePresses $s1 1800
$s2 = Shift-LatePresses $s2 1800
$t1='900:128x351:8'
$t2='1200:128x215:8'
$feOpts=@('--opt','melonds_number_of_screen_layouts=2','--opt','melonds_screen_layout2=top-bottom','--opt','melonds_screen_gap=0','--opt','melonds_show_cursor=disabled','--opt','melonds_audio_interpolation=cubic')

$env:RETROTOOL_MP_STATS=$null
$env:RETROTOOL_NDSLINK_DELAY_MS="$DelayMs"
$env:RETROTOOL_NDSLINK_JITTER_MS="$JitterMs"
if($TimeoutMs -gt 0) { $env:RETROTOOL_MP_RECV_TIMEOUT_MS="$TimeoutMs" } else { $env:RETROTOOL_MP_RECV_TIMEOUT_MS=$null }
if($MaxMs -gt 0) { $env:RETROTOOL_MP_RECV_TIMEOUT_MAX_MS="$MaxMs" } else { $env:RETROTOOL_MP_RECV_TIMEOUT_MAX_MS=$null }

$p1=Start-Process -FilePath $probe -ArgumentList (@('--rom',('"'+$Rom+'"'),'--role','1','--port',"$PortBase",'--secs',"$Secs",'--core',('"'+$Core+'"'),'--load-save','--script',('"'+$s1+'"'),'--touch',('"'+$t1+'"'),'--frame-csv',('"'+$out+'\p1.csv"'),'--shot-every','600','--shot-dir',('"'+$out+'\p1"'),'--log',('"'+$out+'\p1.log"')) + $feOpts) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p1.out.txt" -RedirectStandardError "$out\p1.err.txt"
Start-Sleep -Milliseconds 400
$p2=Start-Process -FilePath $probe -ArgumentList (@('--rom',('"'+$Rom+'"'),'--role','2','--port',"$PortBase",'--secs',"$Secs",'--core',('"'+$Core+'"'),'--load-save','--script',('"'+$s2+'"'),'--touch',('"'+$t2+'"'),'--frame-csv',('"'+$out+'\p2.csv"'),'--shot-every','600','--shot-dir',('"'+$out+'\p2"'),'--log',('"'+$out+'\p2.log"')) + $feOpts) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p2.out.txt" -RedirectStandardError "$out\p2.err.txt"
$env:RETROTOOL_NDSLINK_DELAY_MS=$null
$env:RETROTOOL_NDSLINK_JITTER_MS=$null
$env:RETROTOOL_MP_RECV_TIMEOUT_MS=$null
$env:RETROTOOL_MP_RECV_TIMEOUT_MAX_MS=$null
$p1.WaitForExit(($Secs+80)*1000) | Out-Null; $p2.WaitForExit(($Secs+80)*1000) | Out-Null
if (-not $p1.HasExited) { try { $p1.Kill() } catch {} }
if (-not $p2.HasExited) { try { $p2.Kill() } catch {} }

function Measure-Live($csv) {
    $rows = Import-Csv $csv
    if (-not $rows) { return [pscustomobject]@{ N=0; LastInFrame=0; LastOutFrame=0; Total=0; Active=$false; InEnd=0; OutEnd=0 } }
    $lastIn=0; $lastInFrame=0; $lastOut=0; $lastOutFrame=0
    foreach($r in $rows) {
        if([int]$r.np_in -gt $lastIn) { $lastIn=[int]$r.np_in; $lastInFrame=[int]$r.frame }
        if([int]$r.np_out -gt $lastOut) { $lastOut=[int]$r.np_out; $lastOutFrame=[int]$r.frame }
    }
    $total=[int]$rows[-1].frame
    $tail=$rows | Where-Object { [int]$_.frame -ge ($total-180) }
    $inStart=if($tail.Count){[int]$tail[0].np_in}else{0}
    $outStart=if($tail.Count){[int]$tail[0].np_out}else{0}
    [pscustomobject]@{
        N=$rows.Count; Total=$total; LastInFrame=$lastInFrame; LastOutFrame=$lastOutFrame
        InEnd=($lastIn - $inStart); OutEnd=($lastOut - $outStart)
        Active=($lastInFrame -ge ($total-10)) -and ($lastOutFrame -ge ($total-10))
    }
}
$m1=Measure-Live "$out\p1.csv"; $m2=Measure-Live "$out\p2.csv"
"core=$Core"
"delay_each_direction_ms=$DelayMs jitter_ms=$JitterMs"
"recv_timeout_ms=$TimeoutMs recv_timeout_max_ms=$MaxMs (0=core default)"
"output=$out"
"P1 total=$($m1.Total) lastIn=$($m1.LastInFrame) lastOut=$($m1.LastOutFrame) tailIn+=$($m1.InEnd) tailOut+=$($m1.OutEnd) active=$($m1.Active)"
"P2 total=$($m2.Total) lastIn=$($m2.LastInFrame) lastOut=$($m2.LastOutFrame) tailIn+=$($m2.InEnd) tailOut+=$($m2.OutEnd) active=$($m2.Active)"
if($m1.Active -and $m2.Active) { "RESULT = ACTIVE" } else { "RESULT = STOPPED" }
