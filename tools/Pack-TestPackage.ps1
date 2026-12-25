param(
    [string]$Source = 'C:\Users\wxj85\Desktop\RetroTool',
    [string]$Target = 'C:\Users\wxj85\Desktop\TT模拟器'
)

$ErrorActionPreference = 'Stop'
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$r2 = Join-Path $Source 'dist\test-20261206\TT-Emulator-test-20261206-full-r2'
if (-not (Test-Path $r2)) { throw "缺少 r2 参考包：$r2" }

if (Test-Path $Target) {
    $backupDir = 'C:\Users\wxj85\Desktop\RetroTool-backups'
    New-Item -ItemType Directory -Force $backupDir | Out-Null
    $backup = Join-Path $backupDir ("TT模拟器-before-fullbios-" + $stamp)
    Write-Host "备份已有目录 -> $backup"
    Move-Item $Target $backup
}
New-Item -ItemType Directory -Force $Target | Out-Null

function Copy-One([string]$relative, [string]$fromRoot = $Source) {
    $from = Join-Path $fromRoot $relative
    $to = Join-Path $Target $relative
    if (-not (Test-Path $from)) { Write-Warning "缺少 $relative"; return }
    New-Item -ItemType Directory -Force (Split-Path -Parent $to) | Out-Null
    Copy-Item $from $to -Force
}

Write-Host '复制前端与运行库...'
$rootFiles = @(
    'RetroTool.exe', 'RetroTool.exe.config', 'NAudio.dll', 'Concentus.dll', 'SDL2.dll',
    'System.Buffers.dll', 'System.Memory.dll', 'System.Numerics.Vectors.dll',
    'System.Runtime.CompilerServices.Unsafe.dll', 'cores.manifest.json', 'LICENSE'
)
foreach ($f in $rootFiles) { Copy-One $f }

$runtimeFiles = @(
    'concrt140.dll', 'MSVCP140.dll', 'MSVCP140_ATOMIC_WAIT.dll',
    'VCRUNTIME140.dll', 'VCRUNTIME140_1.dll', 'vulkan-1.dll'
)
foreach ($f in $runtimeFiles) { Copy-One $f $r2 }

Write-Host '复制 assets...'
& robocopy (Join-Path $Source 'assets') (Join-Path $Target 'assets') /E /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "assets 复制失败：$LASTEXITCODE" }

Write-Host '复制全部核心与 BIOS（排除游戏安装/缓存/用户数据）...'
$excludeDirs = @(
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\dev_hdd0',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\dev_hdd1',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\savestates',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\cache',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\config',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\log',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\captures',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\GuiConfigs',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\Icons',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\patches',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\ppu_progs',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\spu_progs',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\shaderlog',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\sounds',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\dev_bdvd',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\games',
    'cores\SONY_PLAYSTATION_3\bios\rpcs3\dev_usb000',
    'cores\SONY_PLAYSTATION_VITA\bios\vita3k\ux0',
    'cores\SONY_PLAYSTATION_VITA\bios\vita3k\cache',
    'cores\SONY_PLAYSTATION_VITA\bios\vita3k\data',
    'cores\SONY_PLAYSTATION_VITA\bios\vita3k\libretro_pkg',
    'cores\SONY_PLAYSTATION_VITA\bios\vita3k\log',
    'cores\SONY_PLAYSTATION_VITA\bios\vita3k\config',
    'cores\SONY_PLAYSTATION_VITA\bios\vita3k\patch',
    'cores\SONY_PLAYSTATION_VITA\bios\vita3k\icons',
    'cores\NINTENDO_WII_U\bios\Cemu\shaderCache',
    'cores\MICROSOFT_XBOX_360\bios\Xenia-Edge\cache',
    'cores\MICROSOFT_XBOX_360\bios\Xenia-Edge\cache0',
    'cores\MICROSOFT_XBOX_360\bios\Xenia-Edge\cache1',
    'cores\MICROSOFT_XBOX_360\bios\Xenia-Edge\content',
    'cores\MICROSOFT_XBOX_360\bios\Xenia-Edge\install',
    'cores\MICROSOFT_XBOX\bios\xemu',
    'cores\SONY_PLAYSTATION_2\bios\pcsx2',
    'cores\SEGA_DREAMCAST\bios\dc',
    'cores\SHARP_X68000\bios\keropi'
) | ForEach-Object { Join-Path $Source $_ }
$excludeFiles = @(
    '*.log', '*.tmp', '*.bak*', '*.orig', '*.pdb', '*.ilk', '*.exp', '*.lib', '*.obj',
    '*.dmp', '*.raw', 'storage_location.txt', 'dc_nvmem.bin', 'xbox_eeprom.bin'
)
$rcArgs = @(
    (Join-Path $Source 'cores'), (Join-Path $Target 'cores'),
    '/E', '/XJ', '/R:1', '/W:1', '/NFL', '/NDL', '/NJH', '/NJS', '/NP', '/XD'
) + $excludeDirs + @('/XF') + $excludeFiles
& robocopy @rcArgs | Out-Null
if ($LASTEXITCODE -ge 8) { throw "cores 复制失败：$LASTEXITCODE" }

Write-Host '复制运行时小工具（不含任何 *Test/*Probe/*Shot）...'
$toolFiles = @(
    'bin\7za.exe', 'bin\wuxrs.exe', 'bin\CoreInfoProbe.exe', 'bin\XboxHddGen.exe',
    'dcvmu-tool.exe', 'vmu-blank.bin'
)
foreach ($f in $toolFiles) { Copy-One ("tools\" + $f) }
Copy-One 'tools\bin\7za-LICENSE.txt' $r2
Copy-One 'tools\3dsdec\README.md'
New-Item -ItemType Directory -Force (Join-Path $Target 'tools\3dsdec\bin') | Out-Null
Copy-Item (Join-Path $Source 'tools\3dsdec\bin\*') (Join-Path $Target 'tools\3dsdec\bin') -Force

Write-Host '清理本机路径和日志...'
foreach ($f in @(
    'cores\SONY_PLAYSTATION_VITA\bios\vita3k\storage_location.txt',
    'cores\NINTENDO_WII_U\bios\Cemu\log.txt',
    'cores\MICROSOFT_XBOX_360\bios\Xenia-Edge\xenia.log'
)) {
    $p = Join-Path $Target $f
    if (Test-Path $p) { Remove-Item $p -Force }
}

$exe = Get-Item (Join-Path $Target 'RetroTool.exe')
$exeHash = (Get-FileHash $exe.FullName -Algorithm SHA256).Hash
$totalMb = [math]::Round(((Get-ChildItem $Target -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 0)

Write-Host '写使用说明与第三方声明...'
$readme = @"
TT 模拟器全核心全 BIOS 测试包（2026-12-06 full-bios）
====================================================

版本
----
RetroTool.exe  $($exe.Length) B
SHA-256        $exeHash
构建           2026-12-06
系统           Windows 10 / 11 64 位；.NET Framework 4.8（系统自带）
许可           GPL-3.0（见 LICENSE）

这个包包含什么
--------------
- 全部 66 个 core DLL（26 个机种页，含备用/别名核心与 Xenia 的 dxil.dll）
- 本机当前可用的全部 BIOS/固件/系统数据（详见 system\README-BIOS.txt）：
  · PS3：dev_flash + PS3UPDAT.PUP
  · PSV：os0 / vs0 + PSVUPDAT.PUP
  · 3DS：sysdata
  · WiiU：keys.txt + key\keys.txt + graphicPacks
  · PS1/PS2/SS/PCE CD/FDS/MSX/X68000/NeoGeo/DC/Xbox 等各自 BIOS
  · Dolphin Sys（NGC/Wii）与 PPSSPP assets（PSP）
- 运行组件：VC++ 2015-2022 app-local 运行库（MSVCP140/VCRUNTIME140/concrt140）、
  vulkan-1.dll、SDL2、NAudio、Concentus、System.*
- 运行时小工具（不是测试工具，程序功能需要）：
  · tools\bin\7za.exe（PSV .vpk/.zip/.7z/.rar 解压）
  · tools\bin\wuxrs.exe（WiiU WUX/WUD → WUA）
  · tools\3dsdec\bin（CIA → CCI / 3DS 解密）
  · tools\bin\CoreInfoProbe.exe（游戏运行中添加核心时的子进程探测）
  · tools\bin\XboxHddGen.exe（新建 Xbox 硬盘镜像）
  · tools\dcvmu-tool.exe（DC VMU 记忆卡管理器）
- assets\icons / sounds / controllers

不包含
------
- ROM / 游戏镜像 / 存档 / 即时存档
- 截图、测试工具（*Test.exe、*Probe.exe、*Shot.exe）、源码、notes、handoff
- 任何本机绝对路径（第一次运行会在程序目录自动生成 game\、saves\、config\）

第一次运行
----------
1. 整个文件夹解压到可写目录（不要放 C:\Program Files，存档/数据要写程序目录）。
2. 双击 RetroTool.exe；Ctrl+O 打开 ROM，或把 ROM 拖进窗口。
3. 设置 → 总设置 → 语言：简体中文 / 繁体中文 / English（重启生效）。
4. 设置页只显示本机已有核心的机种；本包带全部核心，所以 26 页都会出现。

解包/安装数据目录（本版新功能）
------------------------------
- 默认位置：程序目录\game\<机种>，例如 game\PSV、game\PS3、game\3DS、game\WiiU、game\PS1。
- 设置 → 对应机种 → 数据目录，可改成任意本机磁盘；旧数据会自动迁移。
- 固件/BIOS/密钥永远留在 cores\...\bios\，不会搬走。
- 分享包前请把 settings.txt 的 psvdata/ps3data/3dsdata/wiiudata/ps1data 留空。

BIOS / 固件为什么已经能用
--------------------------
本包已经带有测试机上的 BIOS/固件，正常情况开箱即可跑对应机种；
如果某台机器仍报缺文件，设置页会显示具体路径，system\README-BIOS.txt 有逐机种清单。
版权文件仅供熟人测试，不要公开分发、不要上传到网盘/仓库。

已知限制
--------
- PS3/PSV/WiiU/X360 仍是实验状态：性能、音频、存档、稳定性有边界。
- PS3 仍有少量彩色噪点；WiiU 约 47fps；X360 只验到第 1 章过场；
  PSV 即时存档暂停开发；N64 只有 Angrylion 软件渲染；PS2 倒带关闭。
- 没有代码签名，Windows SmartScreen 可能提示。
- 本包约 $totalMb MB（解压后）。

反馈
----
请带：版本（帮助 → 关于）+ 机种 + 核心名 + 游戏名 + 现象/复现 + 日志行
（platform= / av= / fps= / clicks=）。不要附 ROM/BIOS/存档。
"@
[IO.File]::WriteAllText((Join-Path $Target '使用说明.txt'), $readme, (New-Object Text.UTF8Encoding($false)))

$biosReadme = @"
本测试包附带全部 BIOS / 固件 / 系统数据（2026-12-06 full-bios 私测版）
=====================================================================

通用规则
--------
- BIOS 已放在 cores\<机种全称>\bios\；设置 → 该机种页会显示文件名/大小/路径。
- 这是给熟人测试的私包，包含版权文件；不要公开分发或上传。
- 如果某机种报缺文件，设置页“打开系统文件夹”可直接定位。

逐机种（本包已带）
------------------
GB/GBC      cores\NINTENDO_GAME_BOY\bios\ gb_bios.bin / gbc_bios.bin / sgb_bios.bin
GBA         cores\NINTENDO_GAME_BOY_ADVANCE\bios\gba_bios.bin
NDS         cores\NINTENDO_DS\bios\ bios7.bin / bios9.bin / firmware.bin
3DS         cores\NINTENDO_3DS\bios\sysdata\（共享字体/keys/seeddb）
FC/NES      cores\NINTENDO_ENTERTAINMENT_SYSTEM\bios\disksys.rom（FDS）
PCE CD      cores\NEC_PC_ENGINE\bios\syscard3.pce
PS1         cores\SONY_PLAYSTATION\bios\ scph5500/5501/5502.bin
PS2         cores\SONY_PLAYSTATION_2\bios\ scph10000/39001/50003.bin（4 MB）
SS          cores\SEGA_SATURN\bios\ sega_101.bin / mpr-17933.bin
DC          cores\SEGA_DREAMCAST\bios\ dc_boot.bin / dc_flash.bin / dc_flash_wb.bin
MSX         cores\MSX\bios\ MSX.ROM / MSX2.ROM / MSX2P.ROM / DISK.ROM 等
X68000      cores\SHARP_X68000\bios\ iplrom.dat / cgrom.dat / IPLROM*.DAT
NEOGEO      cores\SNK_NEO_GEO\bios\ neogeo.zip / neocdz.zip
Xbox        cores\MICROSOFT_XBOX\bios\ mcpx_1.0.bin / Complex_4627v1.03.bin
NGC/Wii     cores\NINTENDO_GAMECUBE\bios\dolphin-emu\Sys\
PSP         cores\SONY_PLAYSTATION_PORTABLE\bios\PPSSPP\
WiiU        cores\NINTENDO_WII_U\bios\Cemu\keys.txt + bios\key\keys.txt
PS3         cores\SONY_PLAYSTATION_3\bios\rpcs3\dev_flash\ + PS3UPDAT.PUP
PSV         cores\SONY_PLAYSTATION_VITA\bios\vita3k\os0\ / vs0\ + PSVUPDAT.PUP
X360        不需要固件；D3D12\dxil.dll + Ninja Gaiden II patch 已带

注意：PS2 的 memcards、DC 的 VMU、PSV 的 ux0、PS3 的 dev_hdd0、
WiiU 的 shaderCache 都没有打包（属于用户/游戏数据），第一次运行会自动生成。
"@
New-Item -ItemType Directory -Force (Join-Path $Target 'system') | Out-Null
[IO.File]::WriteAllText((Join-Path $Target 'system\README-BIOS.txt'), $biosReadme, (New-Object Text.UTF8Encoding($false)))

$notices = Get-Content (Join-Path $r2 'THIRD-PARTY-NOTICES.txt') -Encoding UTF8
$extra = @"

6) wux-rs — tools\bin\wuxrs.exe
   许可：GPL-3.0；用途：WiiU WUX/WUD → WUA。
   来源：https://github.com/Jan200101/wux-rs

7) 3DS 解密/打包工具 — tools\3dsdec\bin\（makerom / ctrtool / decrypt / seeddb）
   来源：Batch CIA 3DS Decryptor Redux 及其上游；各自保留上游许可。
   用途：CIA → CCI、3DS ROM 解密。seeddb.bin 属于 3DS 系统数据，仅限私测。

8) dcvmu-tool.exe
   用途：DC VMU 记忆卡管理器；来源与许可见上游 Flycast 工具链。
"@
[IO.File]::WriteAllText((Join-Path $Target 'THIRD-PARTY-NOTICES.txt'), (($notices -join "`r`n") + $extra), (New-Object Text.UTF8Encoding($false)))

$ver = @"
RetroTool 测试包版本信息
=======================
包名：TT-Emulator-test-20261206-full-bios
生成：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
RetroTool.exe：$($exe.Length) B
SHA-256：$exeHash
内容：全部核心 + 全部 BIOS/固件/系统数据 + 运行组件 + 运行时小工具
不含：ROM、存档、截图、测试工具、本机绝对路径
"@
[IO.File]::WriteAllText((Join-Path $Target '版本信息.txt'), $ver, (New-Object Text.UTF8Encoding($false)))

Write-Host '生成 SHA256SUMS.txt...'
$lines = New-Object System.Collections.Generic.List[string]
foreach ($f in (Get-ChildItem $Target -Recurse -File | Sort-Object FullName)) {
    if ($f.Name -eq 'SHA256SUMS.txt') { continue }
    $rel = $f.FullName.Substring($Target.Length + 1)
    $h = (Get-FileHash $f.FullName -Algorithm SHA256).Hash
    $lines.Add("$h  $rel")
}
[IO.File]::WriteAllLines((Join-Path $Target 'SHA256SUMS.txt'), $lines, (New-Object Text.UTF8Encoding($false)))

$sum = Get-ChildItem $Target -Recurse -File | Measure-Object Length -Sum
$coreDlls = (Get-ChildItem (Join-Path $Target 'cores') -Recurse -File -Filter *.dll | Measure-Object).Count
Write-Host ""
Write-Host ("完成：{0}" -f $Target)
Write-Host ("文件 {0} 个，{1:N2} GB；core DLL {2} 个；exe {3} B / {4}" -f $sum.Count, ($sum.Sum/1GB), $coreDlls, $exe.Length, $exeHash)
