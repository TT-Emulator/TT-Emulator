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
    # 2026-12-13：设置页逐页截图 + 重叠/越界检查（全机种），按键设置页截图
    @{ main = 'RetroTool.SettingsPagesShot'; src = 'tools\SettingsPagesShot.cs'; out = 'tools\bin\SettingsPagesShot.exe' },
    @{ main = 'RetroTool.SettingsPagesShot'; src = 'tools\SettingsPagesShot.cs'; out = 'tools\bin\SettingsPagesShotDpi.exe'; manifest = $true },
    @{ main = 'RetroTool.KeyPagesShot';      src = 'tools\KeyPagesShot.cs';      out = 'tools\bin\KeyPagesShot.exe' },
    @{ main = 'RetroTool.KeyPagesShot';      src = 'tools\KeyPagesShot.cs';      out = 'tools\bin\KeyPagesShotDpi.exe'; manifest = $true },
    # PerMonitorV2 版本：在 300% DPI 下跑同一套设置页检查（不带 manifest 的进程会被系统虚拟化成 100%）
    @{ main = 'RetroTool.SettingsShot';      src = 'tools\SettingsShot.cs';      out = 'tools\bin\SettingsShotDpi.exe'; manifest = $true },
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
    # 2026-12-13：街机面板映射（按键数 → 1~8 号槽位、核心描述符 → RetroPad 按钮位）
    @{ main = 'RetroTool.ArcadeInputTest';   src = 'tools\ArcadeInputTest.cs';   out = 'tools\bin\ArcadeInputTest.exe' },
    @{ main = 'RetroTool.ArcadeRouteProbe';  src = 'tools\ArcadeRouteProbe.cs';  out = 'tools\bin\ArcadeRouteProbe.exe' },
    # 2026-12-13：街机 ROM 内容识别（改名也能认）+ FBNeo DAT → 索引生成器
    @{ main = 'RetroTool.ArcadeRomIndexTest'; src = 'tools\ArcadeRomIndexTest.cs'; out = 'tools\bin\ArcadeRomIndexTest.exe' },
    # 2026-12-13：街机即时存档（FBNeo serialize/roundtrip + 槽位链路）
    @{ main = 'RetroTool.ArcadeStateTest'; src = 'tools\ArcadeStateTest.cs'; out = 'tools\bin\ArcadeStateTest.exe' },
    @{ main = 'RetroTool.BuildArcadeIndex';   src = 'tools\BuildArcadeIndex.cs';   out = 'tools\bin\BuildArcadeIndex.exe' },
    @{ main = 'RetroTool.KeyLayoutNormalize'; src = 'tools\KeyLayoutNormalize.cs'; out = 'tools\bin\KeyLayoutNormalize.exe' },
    @{ main = 'RetroTool.KeySettingsTest';    src = 'tools\KeySettingsTest.cs';    out = 'tools\bin\KeySettingsTest.exe' },
    @{ main = 'RetroTool.LanguageTest';       src = 'tools\LanguageTest.cs';       out = 'tools\bin\LanguageTest.exe' },
    # 2026-12-06：机种解包/安装数据目录（默认 程序目录\game\<机种>；自定义 + junction）
    @{ main = 'RetroTool.PlatformDataTest';   src = 'tools\PlatformDataTest.cs';   out = 'tools\bin\PlatformDataTest.exe' },
    @{ main = 'RetroTool.DataDirUiTest';      src = 'tools\DataDirUiTest.cs';      out = 'tools\bin\DataDirUiTest.exe' },
    @{ main = 'RetroTool.DataDirApply';       src = 'tools\DataDirApply.cs';       out = 'tools\bin\DataDirApply.exe' },
    # 2026-12-10：PCE 读档乱按键取证（前端是否送键）、DualSense 麦克风音频帧过滤、
    # WS/C 落地验收（倒带/即时存档）。
    @{ main = 'RetroTool.PceStateProbe';      src = 'tools\PceStateProbe.cs';      out = 'tools\bin\PceStateProbe.exe' },
    @{ main = 'RetroTool.PadReportProbe';     src = 'tools\PadReportProbe.cs';     out = 'tools\bin\PadReportProbe.exe' },
    @{ main = 'RetroTool.HidEnumProbe';       src = 'tools\HidEnumProbe.cs';       out = 'tools\bin\HidEnumProbe.exe' },
    @{ main = 'RetroTool.MicDisableProbe';    src = 'tools\MicDisableProbe.cs';    out = 'tools\bin\MicDisableProbe.exe' },
    @{ main = 'RetroTool.MicGuardProbe';      src = 'tools\MicGuardProbe.cs';      out = 'tools\bin\MicGuardProbe.exe' },
    @{ main = 'RetroTool.WsAcceptance';       src = 'tools\WsAcceptance.cs';       out = 'tools\bin\WsAcceptance.exe'; manifest = $true },
    # 2026-12-10锛歸iiu 鍙岀獥鍙?PAD 鐙珛 + Both (Full) 鍚堝抚 + 6 杞?楹﹀厠椋庡帰妫€
    @{ main = 'RetroTool.WiiUDualProbe';      src = 'tools\WiiUDualProbe.cs';      out = 'tools\bin\WiiUDualProbe.exe' },
    # 2026-12-13：WiiU 原生软键盘（Cemu ImGui）是否真的画进 PAD 画面 + 鼠标点键位
    @{ main = 'RetroTool.WiiUNativeKbdProbe'; src = 'tools\WiiUNativeKbdProbe.cs'; out = 'tools\bin\WiiUNativeKbdProbe.exe' },
    @{ main = 'RetroTool.WiiUScreenGeometryTest'; src = 'tools\WiiUScreenGeometryTest.cs'; out = 'tools\bin\WiiUScreenGeometryTest.exe' },
    @{ main = 'RetroTool.WiiUSettingsShot';   src = 'tools\WiiUSettingsShot.cs';   out = 'tools\bin\WiiUSettingsShot.exe'; manifest = $true },
    @{ main = 'RetroTool.WinShotAll';         src = 'tools\WinShotAll.cs';         out = 'tools\bin\WinShotAll.exe'; manifest = $true },
    # 2026-12-15：3DO / Atari 2600 / N-Gage 新机种识别探测（文件/目录入口）
    @{ main = 'RetroTool.NewPlatformProbe';   src = 'tools\NewPlatformProbe.cs';   out = 'tools\bin\NewPlatformProbe.exe' },
    # 2026-12-19：3DS 倒带快照耗时标定 + 连续载入多平台后 3DS 性能探针
    @{ main = 'RetroTool.ThreeDsSerialBench'; src = 'tools\ThreeDsSerialBench.cs'; out = 'tools\bin\ThreeDsSerialBench.exe' },
    @{ main = 'RetroTool.ThreeDsRewindProbe'; src = 'tools\ThreeDsRewindProbe.cs'; out = 'tools\bin\ThreeDsRewindProbe.exe' },
    @{ main = 'RetroTool.ThreeDsDriveProbe'; src = 'tools\ThreeDsDriveProbe.cs'; out = 'tools\bin\ThreeDsDriveProbe.exe' },
    @{ main = 'RetroTool.ThreeDsRaceStateProbe'; src = 'tools\ThreeDsRaceStateProbe.cs'; out = 'tools\bin\ThreeDsRaceStateProbe.exe' },
    @{ main = 'RetroTool.ThreeDsLocalLinkProbe'; src = 'tools\ThreeDsLocalLinkProbe.cs'; out = 'tools\bin\ThreeDsLocalLinkProbe.exe' },
    @{ main = 'RetroTool.ThreeDsLocalLinkUiTest'; src = 'tools\ThreeDsLocalLinkUiTest.cs'; out = 'tools\bin\ThreeDsLocalLinkUiTest.exe' },
    @{ main = 'RetroTool.MultiLoadPerfProbe'; src = 'tools\MultiLoadPerfProbe.cs'; out = 'tools\bin\MultiLoadPerfProbe.exe' },
    # 2026-12-20：PS1 合成的 Mode2/Form1 EDC/ECC 真盘对照自检 + melonDS DS 载入后的实际选项导出
    @{ main = 'RetroTool.Ps1EccTest';        src = 'tools\Ps1EccTest.cs';        out = 'tools\bin\Ps1EccTest.exe' },
    @{ main = 'RetroTool.NdsOptionsDump';    src = 'tools\NdsOptionsDump.cs';    out = 'tools\bin\NdsOptionsDump.exe' },
    @{ main = 'RetroTool.SettingsFeatureTest'; src = 'tools\SettingsFeatureTest.cs'; out = 'tools\bin\SettingsFeatureTest.exe' },
    @{ main = 'RetroTool.FixedCoreCheck';      src = 'tools\FixedCoreCheck.cs';     out = 'tools\bin\FixedCoreCheck.exe' },
    # 2026-12-20 联机回归：真实 ToggleNdsDualLink 菜单入口（P1 重载 + 启动 P2 子进程）不再崩
    @{ main = 'RetroTool.NdsLinkReloadTest';  src = 'tools\NdsLinkReloadTest.cs'; out = 'tools\bin\NdsLinkReloadTest.exe' },
    # 2026-12-20 ttver2 NDS 联机异步模拟：后台 worker + 呈现 tick 探针 / 静默真实 MainForm 生命周期冒烟
    @{ main = 'RetroTool.NdsLinkAsyncProbe';  src = 'tools\NdsLinkAsyncProbe.cs'; out = 'tools\bin\NdsLinkAsyncProbe.exe' },
    @{ main = 'RetroTool.NdsAsyncUiSmoke';    src = 'tools\NdsAsyncUiSmoke.cs';   out = 'tools\bin\NdsAsyncUiSmoke.exe' },
    # 2026-12-20 联机策略：GBA/NDS/3DS 任一联机开启时自动关闭倒带
    @{ main = 'RetroTool.LocalLinkRewindTest'; src = 'tools\LocalLinkRewindTest.cs'; out = 'tools\bin\LocalLinkRewindTest.exe' }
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
