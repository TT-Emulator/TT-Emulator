# NDS Wi-Fi service experiment runner (run from Windows PowerShell 5.1).
# ASCII-only so it works without a UTF-8 BOM.
param(
    [string]$Rom = '',
    [string]$Core = 'C:\dev\melondsds-build-budget\src\libretro\melondsds_libretro.dll',
    [string]$ServiceExe = 'C:\dev\wifi-service-build\r88-default\RetroToolNdsWifiService.exe',
    [int]$Secs = 30,
    [string]$Label = 'r98',
    [int]$PortBase = 56800,
    [int]$DelayMs = 8,
    [switch]$NoService,
    [switch]$KeepEnv,
    [switch]$Trace,
    [switch]$ExchOnly,
    [string]$Script1 = '600:DOWN:5,660:A:5,1150:A:5,2500:A:5,2800:A:5,3100:A:5,3400:A:5,3700:A:5,4000:A:5,4800:DOWN:3,4870:DOWN:3,4940:DOWN:3,5010:DOWN:3,5080:DOWN:3,5150:DOWN:3,5300:A:5,5700:A:5,6100:A:5,6300:A:5,6600:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400',
    [string]$Touch1 = '900:128x351:8,2000:128x350:8,4400:128x340:8,4500:128x350:8,4600:128x360:8,4700:128x370:8',
    [string]$Script2 = '600:DOWN:5,660:A:5,1450:A:5,1540:A:5,1630:A:5,1720:A:5,1810:A:5,1900:A:5,3400:A:5,3700:A:5,4000:A:5,4600:A:5,5000:A:5,6300:A:5,6900:A:5,7600:A:5,8200:A:5,8800:A:2400',
    [string]$Touch2 = '1200:128x215:8',
    [int]$ShotEvery = 600
)
$ErrorActionPreference = 'Stop'
$R = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($Rom)) {
    $romItem = Get-ChildItem -LiteralPath (Join-Path $R 'TestRoms\NDS') -Filter '024.*.nds' | Select-Object -First 1
    if (-not $romItem) { throw 'MKDS test ROM not found' }
    $Rom = $romItem.FullName
}
$probe = Join-Path $R 'tools\bin\NdsLinkProbeDiag.exe'
if (-not (Test-Path -LiteralPath $probe)) { throw "missing probe: $probe" }
if (-not (Test-Path -LiteralPath $Core)) { throw "missing core: $Core" }
if (-not $NoService -and -not (Test-Path -LiteralPath $ServiceExe)) { throw "missing service: $ServiceExe" }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $R ("_scratch\sync-$Label-$stamp")
New-Item -ItemType Directory -Force $out | Out-Null
$summary = Join-Path $R ("_scratch\$Label-$stamp.out.txt")

# Keep the experimental path explicit.  The baseline service (r88) only uses
# these for its blocking MP transfer; the opt-in state-machine path is enabled
# by the caller through the environment when a candidate is tested.
if (-not $KeepEnv) {
    $env:RETROTOOL_WIFI_SERVICE_HW = '1'
    $env:RETROTOOL_NDSLINK_DELAY_MS = "$DelayMs"
    $env:RETROTOOL_MP_VT_REPLY = '0'
    $env:RETROTOOL_MP_REPLY_MAX_AGE = '1024'
    $env:RETROTOOL_WIFI_SERVICE_PACE = $null
    $env:RETROTOOL_WIFI_SERVICE_LEAD_US = $null
    $env:RETROTOOL_MP_STATS = $null
    $env:RETROTOOL_DEBUG = '1'
}
if ($ExchOnly) {
    $env:RETROTOOL_WIFI_SERVICE_BUDGET_DIR = $null
    $env:RETROTOOL_WIFI_SERVICE_EXCH_DIR = $out
} elseif ($Trace) {
    $env:RETROTOOL_WIFI_SERVICE_BUDGET_DIR = $out
    $env:RETROTOOL_WIFI_SERVICE_EXCH_DIR = $out
} else {
    $env:RETROTOOL_WIFI_SERVICE_BUDGET_DIR = $null
    $env:RETROTOOL_WIFI_SERVICE_EXCH_DIR = $null
}

$feOpts = @('--opt','melonds_number_of_screen_layouts=2','--opt','melonds_screen_layout2=top-bottom',
            '--opt','melonds_screen_gap=0','--opt','melonds_show_cursor=disabled',
            '--opt','melonds_audio_interpolation=cubic')
$svc1 = $null; $svc2 = $null
if (-not $NoService) {
    $map1 = "Local\RTWS_${PortBase}_${stamp}_1"
    $map2 = "Local\RTWS_${PortBase}_${stamp}_2"
    $svc1 = Start-Process -FilePath $ServiceExe -ArgumentList @('--map',$map1,'--role','1','--seconds',($Secs+80),'--parent-pid',$PID,'--udp-port',($PortBase+200)) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\svc1.out.txt" -RedirectStandardError "$out\svc1.err.txt"
    $svc2 = Start-Process -FilePath $ServiceExe -ArgumentList @('--map',$map2,'--role','2','--seconds',($Secs+80),'--parent-pid',$PID,'--udp-port',($PortBase+200)) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\svc2.out.txt" -RedirectStandardError "$out\svc2.err.txt"
    Start-Sleep -Milliseconds 150
    $env:RETROTOOL_WIFI_SERVICE_MAP = $map1
}

function Start-Probe($role, $script, $touch, $map) {
    if ($map) { $env:RETROTOOL_WIFI_SERVICE_MAP = $map } else { $env:RETROTOOL_WIFI_SERVICE_MAP = $null }
    $argList = @('--rom',('"'+$Rom+'"'),'--role',"$role",'--port',"$PortBase",'--secs',"$Secs",
              '--core',('"'+$Core+'"'),'--load-save','--script',('"'+$script+'"'),
              '--touch',('"'+$touch+'"'),'--frame-csv',('"'+$out+'\p'+$role+'.csv"'),
              '--shot-every',"$ShotEvery",'--shot-dir',('"'+$out+'\p'+$role+'"'),
              '--log',('"'+$out+'\p'+$role+'.log"')) + $feOpts
    return Start-Process -FilePath $probe -ArgumentList $argList -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\p$role.out.txt" -RedirectStandardError "$out\p$role.err.txt"
}

$p1 = Start-Probe 1 $Script1 $Touch1 $map1
Start-Sleep -Milliseconds 400
$p2 = Start-Probe 2 $Script2 $Touch2 $map2
$env:RETROTOOL_WIFI_SERVICE_MAP = $null
$p1.WaitForExit(($Secs+90)*1000) | Out-Null
$p2.WaitForExit(($Secs+90)*1000) | Out-Null
if (-not $p1.HasExited) { try { $p1.Kill() } catch {} }
if (-not $p2.HasExited) { try { $p2.Kill() } catch {} }
if (-not $NoService) {
    foreach ($svc in @($svc1,$svc2)) { if ($svc) { $svc.WaitForExit(6000) | Out-Null; if (-not $svc.HasExited) { try { $svc.Kill() } catch {} } } }
}

function Measure-Role($csv, $role) {
    $rows = @(Import-Csv -LiteralPath $csv)
    if ($rows.Count -lt 2) { return [pscustomobject]@{ Role=$role; N=0; Fps=0; MeanMs=0; P99Ms=0; Gt33=0; Total=0; LinkEnd=$false } }
    $n = $rows.Count
    $wall = @($rows | ForEach-Object { [double]$_.wall_ms })
    $durs = @($rows | ForEach-Object { [double]$_.frame_ms })
    $intervals = New-Object System.Collections.Generic.List[double]
    for ($i=1; $i -lt $n; $i++) { $intervals.Add($wall[$i]-$wall[$i-1]) }
    $s = @($intervals | Sort-Object)
    $span = ($wall[$n-1]-$wall[0])/1000.0
    $fps = if ($span -gt 0) { ($n-1)/$span } else { 0 }
    $p99 = if ($s.Count -gt 0) { $s[[math]::Min($s.Count-1,[int][math]::Floor($s.Count*0.99))] } else { 0 }
    $gt33 = @($intervals | Where-Object { $_ -gt 33.0 }).Count
    # Latest non-zero packet counter frame is a liveness heuristic only; the
    # acceptance checks screenshots and service counters as well.
    $lastFrame = 0; $totalFrames = 0
    foreach ($r in $rows) { $v=[int]$r.np_in + [int]$r.np_out; if ($v -gt 0) { $lastFrame = [int]$r.frame }; $totalFrames=[int]$r.frame }
    [pscustomobject]@{
        Role=$role; N=$n; Fps=[math]::Round($fps,2); MeanMs=[math]::Round((($intervals | Measure-Object -Average).Average),2);
        P99Ms=[math]::Round($p99,2); Gt33=$gt33; MaxMs=[math]::Round(($intervals | Measure-Object -Maximum).Maximum,2);
        AvgRunMs=[math]::Round((($durs | Measure-Object -Average).Average),2); Total=$totalFrames; LinkEnd=($lastFrame -ge ($totalFrames-30))
    }
}

$m1 = Measure-Role "$out\p1.csv" 1
$m2 = Measure-Role "$out\p2.csv" 2
$lines = @(
    "output=$out",
    "core=$Core",
    "service=$ServiceExe",
    "delay_ms=$DelayMs secs=$Secs label=$Label",
    ("P1 " + ($m1 | ConvertTo-Json -Compress)),
    ("P2 " + ($m2 | ConvertTo-Json -Compress)),
    "shots_p1=$((Get-ChildItem -LiteralPath "$out\p1" -Filter '*.png' -ErrorAction SilentlyContinue | Measure-Object).Count)",
    "shots_p2=$((Get-ChildItem -LiteralPath "$out\p2" -Filter '*.png' -ErrorAction SilentlyContinue | Measure-Object).Count)"
)
foreach ($i in 1,2) {
    $so = "$out\svc$i.out.txt"
    if (Test-Path -LiteralPath $so) {
        $all = Get-Content -LiteralPath $so
        $stop = $all | Where-Object { $_ -match '^\[rtws\] stop ' } | Select-Object -First 1
        $blk = $all | Where-Object { $_ -match '^\[rtws\] (blk_reply|blk_misc|mp_diag|mp_stats|resume_wait|lockstep|net_stats|net_delay|begin_frame|peer_gone) ' } | Select-Object -First 16
        if ($stop) { $lines += "svc$i $stop" }
        if ($blk) { $lines += $blk }
    }
}
$lines | Set-Content -LiteralPath $summary -Encoding utf8
$lines | Write-Output
