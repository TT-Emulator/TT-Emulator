# SS（世嘉土星 / Beetle Saturn）一键验收：
#   核心/BIOS → 平台识别 → 真实主窗口画面与帧率 → 按键 1P/2P → 设置页 → 即时存档/倒带。
# 素材：TestRoms\SS\Castlevania-SOTN-SS.cue（由 E:\baidudownload\恶魔城月下夜想曲日版.mdx 转出）
# 用法：pwsh -File tools\SsAcceptance.ps1
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$core = 'cores\SEGA_SATURN\core\mednafen_saturn_libretro.dll'
$rom = 'TestRoms\SS\Castlevania-SOTN-SS.cue'
$fail = 0
$log = New-Object System.Text.StringBuilder

function Say([string]$s) {
    Write-Host $s
    [void]$log.AppendLine($s)
}
function Check([bool]$ok, [string]$name) {
    if ($ok) { Say "[ok]   $name" } else { Say "[FAIL] $name"; $script:fail++ }
}

Say ("SS acceptance @ " + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))
Check (Test-Path $core) ("核心存在：" + $core)
Check (Test-Path 'cores\SEGA_SATURN\bios\sega_101.bin') '日版 BIOS：cores\SEGA_SATURN\bios\sega_101.bin'
Check (Test-Path $rom) ("测试镜像存在：" + $rom)
Check (Test-Path 'TestRoms\SS\Castlevania-SOTN-SS.m3u') '多盘索引 m3u 存在'

# 1) 核心级：加载 + 画面 + 存档能力
$out = & .\tools\bin\CoreTest.exe $core $rom 2>&1 | Out-String
Check ($out -match 'game loaded') '核心加载镜像'
Check ($out -match 'geometry 352x240') 'AV 352×240（Saturn）'
Check ($out -match 'savestate round-trip: ok') '核心存档 serial/unserial 往返'
Check ($out -match 'save ram size: 32768') '后备内存 32 KB'

# 2) 真实主窗口：帧率 / 长帧 / 音频
$out = & .\tools\bin\PspSoakTest.exe $rom $core --secs 25 2>&1 | Out-String
$m = [regex]::Match($out, 'avg_fps=\s*([0-9.]+)')
$fps = 0.0
if ($m.Success) { $fps = [double]$m.Groups[1].Value }
Check ($fps -ge 58.0) ("真实主窗口 avg_fps=" + $fps.ToString('0.0') + "（>=58）")
$m2 = [regex]::Match($out, 'longRunsTotal=\s*([0-9]+)')
$long = 999
if ($m2.Success) { $long = [int]$m2.Groups[1].Value }
Check ($long -le 1) ("长帧（>20ms）=" + $long + "（<=1）")
Check ($out -match 'clicks=0') '音频 clicks=0'
Check ($out -match 'RESULT: PASS') '浸泡测试 PASS'

# 3) 按键 1P/2P + 平台识别
$out = & .\tools\bin\TwoPlayerTest.exe $rom ss 2>&1 | Out-String
Check ($out -match 'RESULT: PASS') '按键映射（A/B/C/X/Y/Z/L/R/Mode + 1P/2P）'

# 4) 设置页 / 键位页 / 全机种页
$out = & .\tools\bin\SsSettingsTest.exe 2>&1 | Out-String
Check ($out -match 'checks=PASS') 'SS 设置页（BIOS/区域/卡带/核心）'
$out = & .\tools\bin\KeySettingsTest.exe 2>&1 | Out-String
Check ($out -match 'fails=0') '键位页（含 SS 14 项）'
$out = & .\tools\bin\SettingsTabsTest.exe 2>&1 | Out-String
Check ($out -match 'fails=0') '系统设置全部机种页'

# 5) 即时存档 + 倒带快照
$out = & .\tools\bin\SsStateTest.exe $rom $core 2>&1 | Out-String
Check ($out -match '平台 = SS') '平台识别 = SS'
Check ($out -match 'checks=PASS') '即时存档 / 读档 / 倒带快照 / 32KB 后备内存'

$result = if ($fail -eq 0) { 'SS ACCEPTANCE: PASS' } else { 'SS ACCEPTANCE: FAIL (' + $fail + ')' }
Say $result
$log.ToString() | Set-Content '_scratch\ss-acceptance-last.txt' -Encoding UTF8
exit $(if ($fail -eq 0) { 0 } else { 1 })
