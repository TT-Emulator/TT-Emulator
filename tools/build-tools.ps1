# 重新编译 tools\bin 里“内嵌 src\*.cs”的测试/验收工具。
# 改过 src\ 之后必须跑一次，否则工具里是旧代码（本轮踩过：PspSoakTest 用旧 MainForm 测出错误结论）。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File tools\build-tools.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$roslyn = 'C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
if (-not (Test-Path $roslyn)) { $roslyn = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe' }
if (-not (Test-Path $roslyn)) { throw "找不到 csc.exe" }

$src = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
$refs = @(
    (Join-Path $root 'NAudio.dll'),
    'System.Windows.Forms.dll', 'System.Drawing.dll', 'System.IO.Compression.dll'
)
$tools = @(
    @{ main = 'RetroTool.XboxHddGen';        src = 'tools\XboxHddGen.cs';        out = 'tools\bin\XboxHddGen.exe' },
    @{ main = 'RetroTool.XboxHddTest';       src = 'tools\XboxHddTest.cs';       out = 'tools\bin\XboxHddTest.exe' },
    @{ main = 'RetroTool.XboxHddUiSmoke';    src = 'tools\XboxHddUiSmoke.cs';    out = 'tools\bin\XboxHddUiSmoke.exe' },
    @{ main = 'RetroTool.XboxSettingsShot';  src = 'tools\XboxSettingsShot.cs';  out = 'tools\bin\XboxSettingsShot.exe' },
    @{ main = 'RetroTool.FirmwareCheckTest'; src = 'tools\FirmwareCheckTest.cs'; out = 'tools\bin\FirmwareCheckTest.exe' },
    @{ main = 'RetroTool.FirmwareSettingsShot'; src = 'tools\FirmwareSettingsShot.cs'; out = 'tools\bin\FirmwareSettingsShot.exe' },
    @{ main = 'RetroTool.PspSoakTest';       src = 'tools\PspSoakTest.cs';       out = 'tools\bin\PspSoakTest.exe' },
    @{ main = 'RetroTool.TwoPlayerTest';     src = 'tools\TwoPlayerTest.cs';     out = 'tools\bin\TwoPlayerTest.exe' },
    @{ main = 'RetroTool.SettingsTabsTest';  src = 'tools\SettingsTabsTest.cs';  out = 'tools\bin\SettingsTabsTest.exe' },
    @{ main = 'RetroTool.WiiUKeyInfoTest';  src = 'tools\WiiUKeyInfoTest.cs';  out = 'tools\bin\WiiUKeyInfoTest.exe' },
    @{ main = 'RetroTool.CoreOptionsDump';  src = 'tools\CoreOptionsDump.cs';  out = 'tools\bin\CoreOptionsDump.exe' },
    @{ main = 'RetroTool.SdlSensorProbe';  src = 'tools\SdlSensorProbe.cs';  out = 'tools\bin\SdlSensorProbe.exe' },
    @{ main = 'RetroTool.ControllerProbe';  src = 'tools\ControllerProbe.cs';  out = 'tools\bin\ControllerProbe.exe' },
    @{ main = 'RetroTool.AudioEndpointProbe';  src = 'tools\AudioEndpointProbe.cs';  out = 'tools\bin\AudioEndpointProbe.exe' },
    @{ main = 'RetroTool.DualSenseHidProbe';  src = 'tools\DualSenseHidProbe.cs';  out = 'tools\bin\DualSenseHidProbe.exe' },
    @{ main = 'RetroTool.GamepadProbeTest';  src = 'tools\GamepadProbeTest.cs';  out = 'tools\bin\GamepadProbeTest.exe' }
)

$failed = 0
foreach ($t in $tools) {
    $out = Join-Path $root $t.out
    $args = @('/nologo', '/target:exe', '/platform:x64', '/langversion:latest', '/unsafe', '/codepage:65001',
        "/main:$($t.main)", "/out:$out", (Join-Path $root $t.src)) + $src
    foreach ($r in $refs) { $args += "/r:$r" }
    & $roslyn $args 2>&1 | Where-Object { $_ -notmatch 'warning' } | Select-Object -First 6
    if ($LASTEXITCODE -ne 0) {
        Write-Host "[FAIL] $($t.out)"
        $failed++
    } else {
        Write-Host "[ok]   $($t.out)"
    }
}
if ($failed -gt 0) { throw "$failed 个工具编译失败" }
Copy-Item (Join-Path $root 'NAudio.dll') (Join-Path $root 'tools\bin\NAudio.dll') -Force -ErrorAction SilentlyContinue
Write-Host "all tools rebuilt."
