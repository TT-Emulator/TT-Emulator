# 重新编译 tools\bin 里“内嵌 src\*.cs”的测试/验收工具。
# 改过 src\ 之后必须跑一次，否则工具里是旧代码（本轮踩过：PspSoakTest 用旧 MainForm 测出错误结论）。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File tools\build-tools.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$bin = Join-Path $root 'tools\bin'
if (-not (Test-Path $bin)) { New-Item -ItemType Directory -Force $bin | Out-Null }
$roslyn = 'C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
if (-not (Test-Path $roslyn)) { $roslyn = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe' }
if (-not (Test-Path $roslyn)) { throw "找不到 csc.exe" }

$src = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
$refs = @(
    (Join-Path $root 'NAudio.dll'),
    (Join-Path $root 'Concentus.dll'),
    (Join-Path $root 'System.Memory.dll'),
    (Join-Path $root 'System.Buffers.dll'),
    (Join-Path $root 'System.Numerics.Vectors.dll'),
    (Join-Path $root 'System.Runtime.CompilerServices.Unsafe.dll'),
    'System.Windows.Forms.dll', 'System.Drawing.dll', 'System.IO.Compression.dll'
)
$tools = @(
    @{ main = 'RetroTool.XboxHddGen';        src = 'tools\XboxHddGen.cs';        out = 'tools\bin\XboxHddGen.exe' },
    @{ main = 'RetroTool.XboxHddTest';       src = 'tools\XboxHddTest.cs';       out = 'tools\bin\XboxHddTest.exe' },
    @{ main = 'RetroTool.XboxHddUiSmoke';    src = 'tools\XboxHddUiSmoke.cs';    out = 'tools\bin\XboxHddUiSmoke.exe' },
    @{ main = 'RetroTool.XboxSettingsShot';  src = 'tools\XboxSettingsShot.cs';  out = 'tools\bin\XboxSettingsShot.exe' },
    @{ main = 'RetroTool.FirmwareCheckTest'; src = 'tools\FirmwareCheckTest.cs'; out = 'tools\bin\FirmwareCheckTest.exe' },
    @{ main = 'RetroTool.FirmwareSettingsShot'; src = 'tools\FirmwareSettingsShot.cs'; out = 'tools\bin\FirmwareSettingsShot.exe' },
    # 2026-12-01：PspSoakTest 必须带 DPI manifest，否则进程被 DPI 虚拟化，
    # 在 4K/300% 机器上窗口只有 1280×649，4K 最大化问题根本测不出来（踩过）。
    @{ main = 'RetroTool.PspSoakTest';       src = 'tools\PspSoakTest.cs';       out = 'tools\bin\PspSoakTest.exe'; manifest = $true },
    @{ main = 'RetroTool.TwoPlayerTest';     src = 'tools\TwoPlayerTest.cs';     out = 'tools\bin\TwoPlayerTest.exe' },
    @{ main = 'RetroTool.SettingsTabsTest';  src = 'tools\SettingsTabsTest.cs';  out = 'tools\bin\SettingsTabsTest.exe' },
    @{ main = 'RetroTool.WiiUKeyInfoTest';  src = 'tools\WiiUKeyInfoTest.cs';  out = 'tools\bin\WiiUKeyInfoTest.exe' },
    @{ main = 'RetroTool.CoreOptionsDump';  src = 'tools\CoreOptionsDump.cs';  out = 'tools\bin\CoreOptionsDump.exe' },
    @{ main = 'RetroTool.SdlSensorProbe';  src = 'tools\SdlSensorProbe.cs';  out = 'tools\bin\SdlSensorProbe.exe' },
    @{ main = 'RetroTool.ControllerProbe';  src = 'tools\ControllerProbe.cs';  out = 'tools\bin\ControllerProbe.exe' },
    @{ main = 'RetroTool.AudioEndpointProbe';  src = 'tools\AudioEndpointProbe.cs';  out = 'tools\bin\AudioEndpointProbe.exe' },
    @{ main = 'RetroTool.DualSenseHidProbe';  src = 'tools\DualSenseHidProbe.cs';  out = 'tools\bin\DualSenseHidProbe.exe' },
    @{ main = 'RetroTool.GamepadProbeTest';  src = 'tools\GamepadProbeTest.cs';  out = 'tools\bin\GamepadProbeTest.exe' },
    # 2026-12-04：PSV 即时存档暂停回归 + 贴图闪烁探针（两者都要 PerMonitorV2，否则 300% DPI 下坐标/尺寸错）
    @{ main = 'RetroTool.PsvPauseTest';       src = 'tools\PsvPauseTest.cs';       out = 'tools\bin\PsvPauseTest.exe'; manifest = $true },
    @{ main = 'RetroTool.TextureFlickerProbe'; src = 'tools\TextureFlickerProbe.cs'; out = 'tools\bin\TextureFlickerProbe.exe'; manifest = $true },
    # 2026-12-06：光盘镜像识别回归 + 真机手柄布局回归 + 键位配置迁移
    @{ main = 'RetroTool.DiscIdentifyTest';   src = 'tools\DiscIdentifyTest.cs';   out = 'tools\bin\DiscIdentifyTest.exe' },
    @{ main = 'RetroTool.ControllerLayoutTest'; src = 'tools\ControllerLayoutTest.cs'; out = 'tools\bin\ControllerLayoutTest.exe' },
    @{ main = 'RetroTool.KeyLayoutNormalize'; src = 'tools\KeyLayoutNormalize.cs'; out = 'tools\bin\KeyLayoutNormalize.exe' },
    @{ main = 'RetroTool.KeySettingsTest';    src = 'tools\KeySettingsTest.cs';    out = 'tools\bin\KeySettingsTest.exe' },
    @{ main = 'RetroTool.LanguageTest';       src = 'tools\LanguageTest.cs';       out = 'tools\bin\LanguageTest.exe' }
)

$failed = 0
foreach ($t in $tools) {
    $out = Join-Path $root $t.out
    $args = @('/nologo', '/target:exe', '/platform:x64', '/langversion:latest', '/unsafe', '/codepage:65001',
        "/main:$($t.main)", "/out:$out", (Join-Path $root $t.src)) + $src
    if ($t.manifest) { $args += "/win32manifest:" + (Join-Path $root 'app.manifest') }
    foreach ($r in $refs) { $args += "/r:$r" }
    & $roslyn $args 2>&1 | Where-Object { $_ -notmatch 'warning' } | Select-Object -First 6
    if ($LASTEXITCODE -ne 0) {
        Write-Host "[FAIL] $($t.out)"
        $failed++
    } else {
        Write-Host "[ok]   $($t.out)"
    }
}
if ($failed -gt 0) { throw "$failed tools failed" }
Copy-Item (Join-Path $root 'NAudio.dll') (Join-Path $root 'tools\bin\NAudio.dll') -Force -ErrorAction SilentlyContinue
Write-Host "all tools rebuilt."
