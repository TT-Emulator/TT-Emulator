# 蓝牙手柄体检：一条命令把"无线下到底哪里不对"需要的数据全打出来。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File tools\bt-check.ps1
# 只读，不改任何设置，不需要关游戏（HID 读共享）。
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Line($s) { Write-Host $s }

Line '=== 1) 当前音频播放端点（蓝牙下 DualSense 会以耳机/头戴式端点出现）==='
Get-PnpDevice -Class AudioEndpoint -ErrorAction SilentlyContinue |
    Where-Object { $_.Status -eq 'OK' } |
    ForEach-Object { Line ('  ' + $_.FriendlyName) }

Line ''
Line '=== 2) 设置里保存的音频设备（找不到会回退到系统默认）==='
$settings = Join-Path $root 'config\settings.txt'
if (Test-Path $settings) {
    Select-String -Path $settings -Pattern '^audiodevice=' | ForEach-Object { Line ('  ' + $_.Line) }
} else { Line '  (config\settings.txt 不存在)' }

Line ''
Line '=== 3) 手柄传输方式 + 报告率（有线 250 次/秒、4ms；蓝牙通常更慢）==='
$probe = Join-Path $root 'tools\bin\HidRateProbe.exe'
if (Test-Path $probe) { & $probe 3 } else { Line '  缺少 tools\bin\HidRateProbe.exe' }

Line ''
Line '=== 4) 最近的手柄状态 notes\pad-trace.log（看 连接= 是 有线 还是 蓝牙）==='
$padTrace = Join-Path $root 'notes\pad-trace.log'
if (Test-Path $padTrace) {
    Get-Content $padTrace -Encoding UTF8 -Tail 5 | ForEach-Object { Line ('  ' + $_) }
} else { Line '  (还没有 pad-trace.log：先启动 RetroTool 玩一局，它每 5 秒写一行)' }

Line ''
Line '=== 5) 手柄音频日志 notes\controller-audio.log（蓝牙下应写着 蓝牙连接：跳过 USB 专用报告）==='
$audioLog = Join-Path $root 'notes\controller-audio.log'
if (Test-Path $audioLog) {
    Get-Content $audioLog -Encoding UTF8 -Tail 3 | ForEach-Object { Line ('  ' + $_) }
} else { Line '  (还没有 controller-audio.log)' }

Line ''
Line '=== 6) 输入延迟（若刚跑过游戏且开了 RETROTOOL_RATE_LOG=1）==='
$rateLog = Join-Path $root 'notes\rate.log'
if (Test-Path $rateLog) {
    Get-Content $rateLog -Encoding UTF8 -Tail 1 | ForEach-Object { Line ('  ' + $_) }
} else { Line '  (还没有 rate.log：set RETROTOOL_RATE_LOG=1 后再玩一局)' }

Line ''
Line '把以上输出发回给我即可定位。'
