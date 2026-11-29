# NDS 联机验收脚本（探针双实例，120 秒，进比赛 + 帧时间分位）
# 用法：
#   powershell -ExecutionPolicy Bypass -File tools\NdsAcceptance.ps1
#   -Core D:\path\melondsds_libretro.dll -Secs 120 -Label myrun
# 结果写到 _scratch\accept-<label>-<时间>\ ，并打印 PASS/FAIL 摘要。
param(
    [string]$Rom = 'D:\模拟器\NDS\rom\002 玛丽 星之卡比汉化版12个 020-031\024.马里赛车DS(简)(汉)(廖小强).nds',
    [string]$Core = '',
    [int]$Secs = 180,
    [string]$Label = 'run',
    [int]$PortBase = 49300
)
$ErrorActionPreference='Stop'
$R = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($Core)) { $Core = Join-Path $R 'cores\NINTENDO_DS\core\melondsds_libretro.dll' }
$probe = Join-Path $R 'tools\NdsLinkProbe.exe'

# 与另一团队互斥：等锁删除、NdsTeam 进程退出
while ((Test-Path 'D:\NdsTeam\_test-active.flag') -or (Get-Process NdsTeam,NdsTeamProbe -ErrorAction SilentlyContinue)) {
    Start-Sleep -Seconds 3
}

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $R ("_scratch\accept-" + $Label + "-" + $stamp)
New-Item -ItemType Directory -Force $out | Out-Null

$s1='600:DOWN:5,660:A:5,1150:A:5,2500:A:5,2800:A:5,3100:A:5,3400:A:5,3700:A:5,4000:A:5,4800:DOWN:3,4870:DOWN:3,4940:DOWN:3,5010:DOWN:3,5080:DOWN:3,5150:DOWN:3,5300:A:5,5700:A:5,6100:A:5,6300:A:5,6600:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400'
$t1='900:128x351:8,2000:128x350:8,4400:128x340:8,4500:128x350:8,4600:128x360:8,4700:128x370:8'
$s2='600:DOWN:5,660:A:5,1450:A:5,3400:A:5,3700:A:5,4000:A:5,4600:A:5,5000:A:5,6300:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400'
$t2='1200:128x215:8'

$p1=Start-Process -FilePath $probe -ArgumentList @('--rom',('"'+$Rom+'"'),'--role','1','--port',"$PortBase",'--secs',"$Secs",'--core',('"'+$Core+'"'),'--load-save','--script',('"'+$s1+'"'),'--touch',('"'+$t1+'"'),'--frame-csv',('"'+$out+'\p1.csv"'),'--shot-every','600','--shot-dir',('"'+$out+'\p1"'),'--log',('"'+$out+'\p1.log"')) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p1.out.txt" -RedirectStandardError "$out\p1.err.txt"
Start-Sleep -Milliseconds 400
$p2=Start-Process -FilePath $probe -ArgumentList @('--rom',('"'+$Rom+'"'),'--role','2','--port',"$PortBase",'--secs',"$Secs",'--core',('"'+$Core+'"'),'--load-save','--script',('"'+$s2+'"'),'--touch',('"'+$t2+'"'),'--frame-csv',('"'+$out+'\p2.csv"'),'--shot-every','600','--shot-dir',('"'+$out+'\p2"'),'--log',('"'+$out+'\p2.log"')) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p2.out.txt" -RedirectStandardError "$out\p2.err.txt"
$p1.WaitForExit(($Secs+80)*1000); $p2.WaitForExit(($Secs+80)*1000)

function Measure-Role($csv, $role) {
    $rows = Import-Csv $csv
    if (-not $rows) { return $null }
    $join = $null
    foreach ($r in $rows) {
        if ($role -eq 1) { if ([int]$r.np_in -gt 0) { $join = [int]$r.frame; break } }
        else { if ([int]$r.np_out -gt 0) { $join = [int]$r.frame; break } }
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
        P99=[math]::Round($s[[int]($ms.Count*0.99)],2);
        Gt33=($ms | Where-Object { $_ -gt 33 }).Count;
        JoinGt33=($jms | Where-Object { $_ -gt 33 }).Count;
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
        -and ($m1.JoinGt33 -le 5) -and ($m2.JoinGt33 -le 5)
"core      = $Core"
"output    = $out"
"P1 join=$($m1.Join) n=$($m1.N) avg=$($m1.Avg) p99=$($m1.P99) gt33=$($m1.Gt33) joinGt33=$($m1.JoinGt33) linkEnd=$($m1.LinkEnd)"
"P2 join=$($m2.Join) n=$($m2.N) avg=$($m2.Avg) p99=$($m2.P99) gt33=$($m2.Gt33) joinGt33=$($m2.JoinGt33) linkEnd=$($m2.LinkEnd)"
"raceShot  = $shotOk ($(if (Test-Path $shot) { (Get-Item $shot).Length } else { 'missing' }))"
if ($pass) { "RESULT    = PASS" } else { "RESULT    = FAIL" }
