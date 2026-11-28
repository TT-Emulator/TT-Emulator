# tools — 测试工具与脚本

- `*.cs`：测试工具源码，和项目一起编译。
- `bin\`：已编译的测试工具 `.exe`（原在项目根目录，2026-11-28 整理时移入）。
- `launchers\`：联机启动 `.bat`，已改成从本目录回到项目根启动 `RetroTool.exe`。
- `InstallClassicCores.ps1`、`UpdateTestRomManifest.ps1` 等维护脚本留在 `tools\`。

## 运行方式

从**项目根目录**运行，工作目录保持根目录，例如：

```powershell
.\tools\bin\PspSoakTest.exe "TestRoms\PS\Castlevania-SOTN-CHS.cue" cores\pcsx_rearmed_libretro.dll --secs 20
.\tools\bin\TwoPlayerTest.exe "TestRoms\FC\Contra.nes" fc
.\tools\bin\SettingsTabsTest.exe
```

`tools\bin\` 内有 `cores`、`system`、`saves`、`config`、`assets`、`TestRoms`、`notes`
目录联接（junction），指回项目根目录。原因是这些工具用 `AppDomain.CurrentDomain.BaseDirectory`
找核心/BIOS/存档；不建联接的话，移到 `tools\bin` 后会找不到。

> 不要单独复制 `tools\bin` 到别的目录，junction 会失效。需要打包时复制整个项目根目录。
