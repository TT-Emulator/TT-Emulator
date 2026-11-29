# PSP（PPSSPP）一键验收：核心/资源 → 画面 → 按键 → 设置 → 即时存档 → SAVEDATA → 性能。
# 需要先准备 C:\dev\_psp\roms\ 下的 homebrew：
#   HelloWorldPSP.pbp、savedata.elf（来自 github.com/hrydgard/pspautotests/tree/master/demos）
# 用法：pwsh -File tools\PspAcceptance.ps1
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$core = 'cores\SONY_PLAYSTATION_PORTABLE\core\ppsspp_libretro.dll'
$hello = 'C:\dev\_psp\roms\HelloWorldPSP.pbp'
$savedata = 'C:\dev\_psp\roms\savedata.elf'
$fail = 0
$log = New-Object System.Text.StringBuilder

function Say([string]$s) {
    Write-Host $s
    [void]$log.AppendLine($s)
}
function Check([bool]$ok, [string]$name) {
    if ($ok) { Say "[ok]   $name" } else { Say "[FAIL] $name"; $script:fail++ }
}

Say ("PSP acceptance @ " + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))
Check (Test-Path $core) ("核心存在：" + $core)
Check (Test-Path 'cores\SONY_PLAYSTATION_PORTABLE\bios\PPSSPP\compat.ini') 'PPSSPP 资源存在（cores\SONY_PLAYSTATION_PORTABLE\bios\PPSSPP\compat.ini）'
Check (Test-Path $hello) ("homebrew 存在：" + $hello)
Check (Test-Path $savedata) ("savedata homebrew 存在：" + $savedata)

# 1) 核心 + 画面
$out = & .\tools\PspProbe.exe $core $hello 180 2>&1 | Out-String
Check ($out -match 'loaded=True') '核心加载 homebrew'
Check ($out -match 'bmp=480x272') '画面位图 480x272'
Check ($out -match 'av=480x272') 'AV 480x272（真机）'
Check ($out -match 'gl=[34]\.') 'OpenGL 上下文可用'

# 2) 按键映射（真实 MainForm）
$out = & .\tools\PspInputTest.exe $hello $core 2>&1 | Out-String
Check ($out -match 'RESULT: PASS') '按键 12/12（A○/B×/X△/Y□/L/R/Start/Select/十字）'

# 3) 设置页
$out = & .\PspSettingsTest.exe 2>&1 | Out-String
Check ($out -match 'RESULT: PASS') 'PSP 设置页 24/24'

# 4) 即时存档 + 跨进程读档
$out = & .\tools\PspStateTest.exe $hello $core 2>&1 | Out-String
Check ($out -match 'RESULT: PASS') '即时存档（SaveState/LoadState）'
$out = & .\tools\PspStateTest.exe $hello $core --load 2>&1 | Out-String
Check ($out -match 'RESULT: PASS') '跨进程读档（重开后再读）'
Remove-Item ([IO.Path]::ChangeExtension($hello, '.rhs')) -ErrorAction SilentlyContinue

# 5) memstick SAVEDATA
$out = & .\tools\PspSavedataTest.exe $core $savedata 2>&1 | Out-String
Check ($out -match 'RESULT: PASS') 'SAVEDATA 存→关核心→重开读'

# 6) 性能（真实主窗口 5 秒）
$out = & .\tools\PspSpeedTest.exe $hello $core --secs 5 2>&1 | Out-String
$m = [regex]::Match($out, 'avg_emu=\s*([0-9.]+)')
$fps = 0.0
if ($m.Success) { $fps = [double]$m.Groups[1].Value }
Check ($fps -ge 58.0) ("性能 avg_emu=" + $fps.ToString('0.0') + "（>=58）")
$badLong = [regex]::Matches($out, '(?m)^\s*(?:[2-9]|[1-9][0-9]+)s emu=.*?long=\s*[1-9]')
Check ($badLong.Count -eq 0) ("无长帧（第 2 秒起 long=0；异常行 " + $badLong.Count + "）")
$m2 = [regex]::Match($out, 'core_fps=([0-9.]+)')
if ($m2.Success) { Say ("[info] core_fps=" + $m2.Groups[1].Value) }

# 7) 真实游戏（桌面有山脊赛车 2 ISO 时才跑）
$rr2 = 'C:\Users\wxj85\Desktop\psy-ridr2.iso'
if (Test-Path $rr2) {
    $out = & .\tools\PspProbe.exe $core $rr2 600 --shot '_scratch\psp-ridr2.png' 2>&1 | Out-String
    Check ($out -match 'loaded=True') '真实游戏：Ridge Racer 2 加载'
    Check ($out -match 'bmp=480x272') '真实游戏：画面 480x272'
    $raceState = 'C:\dev\_psp\rr2-race.state'
    if (Test-Path $raceState) {
        $out = & .\tools\PspRaceTest.exe $rr2 $core --state $raceState 2>&1 | Out-String
        Check ($out -match 'RESULT: PASS') '真实游戏：比赛 59.9fps / 0 长帧（race state）'
    } else {
        Say '[info] 没有 C:\dev\_psp\rr2-race.state，跳过真实比赛帧率'
    }
} else {
    Say '[info] 桌面没有 psy-ridr2.iso，跳过真实游戏验收'
}

# 8) 战神：斯巴达之魂（需要 Fast Memory 关；只验加载与画面）
$gow = 'C:\Users\wxj85\Desktop\nrp-gowgosa.iso'
if (Test-Path $gow) {
    $out = & .\tools\PspProbe.exe $core $gow 600 --fastmem-off --shot '_scratch\gow-probe.png' 2>&1 | Out-String
    Check ($out -match 'loaded=True') '战神：斯巴达之魂加载'
    Check ($out -match 'bmp=480x272') '战神：画面 480x272'
} else {
    Say '[info] 桌面没有 nrp-gowgosa.iso，跳过战神验收'
}

$result = if ($fail -eq 0) { 'PSP ACCEPTANCE: PASS' } else { 'PSP ACCEPTANCE: FAIL (' + $fail + ')' }
Say $result
$log.ToString() | Set-Content '_scratch\psp-acceptance-last.txt' -Encoding UTF8
exit $(if ($fail -eq 0) { 0 } else { 1 })
