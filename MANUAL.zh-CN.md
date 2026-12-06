> **说明**：本文是 2026-12-06 之前整理的**详细中文手册**，覆盖存档、倒带、音频、联机、游侠修改等操作细节；
> 平台清单与最新状态以 [README.zh-CN.md](README.zh-CN.md) / [README.md](README.md) / [HANDOFF.md](HANDOFF.md) 为准。
> 个别章节（如高 DPI、核心清单）可能滞后于当前版本。

# RetroTool

> 当前版本、未完成事项和恢复步骤见 [HANDOFF.md](HANDOFF.md)。

一个 Windows 单文件怀旧游戏工具。当前支持 **GBA / GB / GBC / NDS / 3DS / FC / SFC / MD / PCE（含 PCE CD）/ PS1 / SS（世嘉土星）**，
以及 **PSP（PPSSPP）雏形**（2026-11-28：480×272、音频、键盘/摇杆、即时存档、设置页；
已用《山脊赛车 2》进比赛、《战神：斯巴达之魂》进开场战斗，均实机跑出 59.9fps）。

SS（Sega Saturn）2026-11-29 第一版：Beetle Saturn 核心，需 `system\sega_101.bin`（日版）或
`mpr-17933.bin`（美/欧版）；支持 `.cue/.iso/.ccd/.m3u`（`.chd` 先转 CUE），打开 `.mdx` 会先问是否转换；
已用《恶魔城月下夜想曲》日版跑到标题/存档选择，59.8fps、0 长帧；倒带/即时存档/32KB 后备内存可用。
FC / SFC / MD / PCE / PS1 / SS 原生 1P/2P 同屏，不需要开两个窗口；联机线仍仅 GBA 可用。
NDS / 3DS 支持竖屏（顺时针/逆时针 90°）；NDS 双窗口按画面顶边对齐，3DS 按真机比例横中线对齐；
横竖屏不记忆，重启默认横屏（3DS 双窗口偏好单独记忆）。

## 项目目录（2026-11-28 整理，2026-12-06 复核）

- `RetroTool.exe`：当前版本；源码在 `src\`
- **根目录只保留**：`RetroTool.exe`（恰好 1 个）、构建文件（`build.ps1`/`app.manifest`/`*.dll`/`cores.manifest.json`）、
  文档（`HANDOFF.md`/`README.md`/`AGENTS.md`/`项目介绍.md`/`首次运行说明.txt`）和资产目录；
  日志/报告/旧构建/raw 转储不得留在根目录（验收用 `Get-ChildItem -Force`，隐藏文件也要查）
- `tools\bin\`：所有测试工具 `.exe`；`tools\launchers\`：联机启动 `.bat`
- `screenshots\`：截图；`screenshots\legacy\` 是整理前根目录截图，`screenshots\_scratch\` 是原 `_scratch`
- `assets\icons\`：程序图标和各机种图标；`assets\sounds\`：提示音素材
- `notes\reports\`：测试报告/日志；`notes\backups\`：配置/存储迁移前备份
- `历史版本\`：旧 `RetroTool` 按 `v0.8-日期-时间` 归档，每个目录有 `版本信息.txt`
- `TestRoms\`、`cores\`、`system\`、`saves\`、`config\` 保持原位
- 根目录 `_scratch` 是指向 `screenshots\_scratch` 的 junction，旧文档里的 `_scratch\...` 仍可用
- 整理清单：`notes\organize-history-20261128.tsv`、`notes\organize-moved-files-20261128.tsv`、
  `notes\organize-temp-exes-20261129.tsv`、`notes\organize-root-20261206.tsv`
- 真机手柄布局/键位：`handover\3.29-手柄布局与键位真机对照.md`；
  光盘镜像识别：`handover\3.30-光盘镜像识别.md`；界面/按键设置/多语言：`handover\3.31-界面与语言.md`
- 语言：`系统设置 → 总设置 → 语言`（简体中文 / 繁体中文 / English），重启生效；
  也可用环境变量 `RETROTOOL_LANG=en` / `zh-TW` 临时强制。

## 运行要求

- Windows 10 / 11 64 位
- 不需要安装任何东西（.NET Framework 4.8 系统自带）
- PSP / 3DS 需要显卡 OpenGL（本机 NVIDIA 驱动实测可用）

## 已内置

- 核心：`cores\mgba_libretro.dll`（mGBA 0.11-212，MPL-2.0）
- 核心哈希：见 `cores.manifest.json`
- BIOS：`system\gba_bios.bin`
- 其它核心（按需放置）：`cores\melonDS_libretro.dll`（NDS）、`cores\azahar_libretro.dll`（3DS）、
  `cores\ppsspp_libretro.dll`（PSP，需要 `system\PPSSPP\` 资源；缺了会提示 Core system files missing）、
  `cores\mesen_libretro.dll`（FC/NES 主核心，FDS 也用它；备用 `fceumm_libretro.dll`）、
  `cores\snes9x_libretro.dll`（SFC/SNES）、`cores\genesis_plus_gx_libretro.dll`（MD/Genesis）、
  `cores\mednafen_pce_libretro.dll`（PCE HuCard + CD-ROM²）、`cores\pcsx_rearmed_libretro.dll`（PS1 主核心）、
  `cores\swanstation_libretro.dll` / `cores\mednafen_psx_libretro.dll`（PS1 备用）、
  `cores\mednafen_saturn_libretro.dll`（SS，Beetle Saturn）
- FDS 磁碟机：把 BIOS 放到 `system\disksys.rom`（8 KB），设置 → FC/NES 页有“添加 BIOS…”；
  普通 `.nes` 不需要。
- PCE CD：把 `syscard3.pce`（256 KB）放到 `system\`，设置 → PCE/CD 页有“添加 BIOS…”；
  HuCard `.pce` 不需要。
- PS1：把 `scph5501.bin`（美版）或 `scph5500.bin`（日版）/`scph5502.bin`（欧版）放到 `system\`，
  设置 → PS1 页有“添加 BIOS…”；记忆卡在 `saves\MemoryCards\PS\`，可在 PS1 页新建/导入/清空。
  PS1 支持 **L2/R2、L3/R3、左右双摇杆**（DualShock）；键盘默认 L2=Q、R2=E，
  左摇杆 T/G/F/H，右摇杆小键盘 8/5/4/6，L3/R3=`[`/`]`。
  **2048 数据镜像**（`.iso` / MODE1/2048 的 cue，例如 MDX 转出来的）首次载入会自动展开成
  2352 Mode2 缓存（`saves\Cache\PS1\`，约 1.18 倍大小，只需一次），否则 BIOS 会进 CD PLAYER；
  这种镜像当前自动用 PCSX-ReARMed 载入（Beetle PSX 不认合成 2352）。
- SS / 世嘉土星：把 `sega_101.bin`（日版）或 `mpr-17933.bin`（美/欧版）放到 `system\`（各 512 KB），
  设置 → SS 页有“添加 BIOS…”；支持区域/卡带（自动/无/后备内存/1MB/4MB）设置。
  按键按真机 A/B/C/X/Y/Z + L/R + Start/Mode；游戏 BGM/音效在数据轨的 `SD\*.PCM` 里，
  盘上的 CD 音轨只有一张“插入 CD 机才会播”的警告轨，不影响游戏声音。
  每个机种页底部都有“核心”下拉菜单，可选已调试核心；未登记核心显示“暂不支持”。

## 使用

- 双击 `RetroTool.exe`，先显示主界面；从菜单 `文件 → 打开 ROM…`（Ctrl+O）载入游戏。
- 也可以把 `.gba` / `.gb` / `.gbc` / `.nds` / `.3ds` / `.iso` / `.cso` / `.pbp` /
  `.nes` / `.fds` / `.sfc` / `.smc` / `.md` / `.gen` / `.bin` /
  `.pce` / `.sgx` / `.cue` / `.ccd` / `.img` / `.mdx` / `.m3u` 文件拖到主窗口里。
- 或者：`RetroTool.exe "C:\games\游戏.gba"`（命令行直接载入；其它机种同理）。

窗口每次启动都按屏幕工作区（扣掉任务栏）重新计算大小，默认略小于屏幕上下边，不会记忆上次的位置和大小。

打开过一次 ROM 后，文件对话框会自动定位到上次的目录。

## 真游戏测试 ROM 库（TestRoms）

- 项目根目录 `TestRoms\`，按平台分目录；当前有 PSP 山脊赛车 2 / 战神、SFC 恶魔城、FC 魂斗罗/坦克、
  MD 街头霸王 2/炸弹人、NDS 苍月、3DS 马车 7、GBA 马车 Advance/超级街霸 II Turbo Revival、
  GB Wario Land 1/Super Mario Land 1、GBC Wario Land 3/Super Mario Land 2/塞尔达两章、
  PCE Bomberman '93/PC Genjin/Gradius，以及 PSP homebrew。
- PS1 测试镜像：`TestRoms\PS\Castlevania-SOTN-CHS.cue`（汉化版，已到标题）；
  `TestRoms\PS\SilentHill-JP.iso`（寂静岭 SLPM_861.92，PCSX 已进开场；**该 ISO 是 2048 提取，
  丢了 Mode2 Form2 的 STR/XA 数据，片头动画没有音乐；要音乐请用 2352 原盘/CUE+BIN 重新转**）。
- PCE CD 测试镜像：`TestRoms\PCE-CD\CastlevaniaX-RondoOfBlood.cue`（配 `system\syscard3.pce`，已启动到开场）。
- `TestRoms\README.md` 说明目录规则；`TestRoms\manifest.tsv` 记录 SHA-256 与用途。
- 商业 ROM 不进 Git；新 ROM 丢进对应平台目录后，运行
  `powershell -NoProfile -ExecutionPolicy Bypass -File tools\UpdateTestRomManifest.ps1` 更新清单。

## 光盘镜像转换

`文件 → ROM 操作 → 光盘镜像转换…`：

- 源：`.mdx`（Daemon Tools）、`.iso`、`.cue`+`.bin`、`.ccd`+`.img`、`.img`（裸 2352）、`.chd`；
- 目标：ISO、CUE/BIN、CHD（CHD 需要 `chdman.exe` 放程序目录或 `tools\`）；
- MDX（Daemon Tools v2）：解析 64 字节头里的 `footer_offset`，按数据区长度 + ISO PVD 反推
  “数据轨 + CD 音轨”的分界；**转 CUE/BIN 会保留 CD 音轨**（音频 2352/扇区，带 2 秒 pregap），
  例如 Saturn《月下》会得到“数据 204,813 扇区 + 警告音轨 1,070 扇区”两个 bin；
- **ISO 只能保留第一条数据轨**，会丢 CD 音轨（转换时会提示）；PS1/Saturn 有 CD 音轨的游戏请选 CUE/BIN 或 CHD；
- 纯 `.bin` 需要同名 `.cue` 才能知道轨道布局。

## FC / SFC / MD 双人（同屏 2P）

- 这三个机种由核心原生支持 2P（libretro port 1），**不需要开两个 RetroTool 窗口**。
- `设置 → 按键设置…` 选对应机种，右下角“玩家”切 1P/2P；键盘和手柄映射分开保存。
- 2P 默认键盘：方向 `8/5/4/6`，A/B/C = `1/2/3`，Start = `0`；
  SFC 的 X/Y = `7/9`，L/R = `Q/E`，Select = `Back`；
  MD 的 X/Y/Z/Mode = `7/9/8/.`。
- **FC 2P 手柄没有 Select**，2P 页不会出现 Select；MD 默认按 **6 键手柄**：A/B/C/X/Y/Z/Mode + Start，
  没有 Select。
- 2P 手柄走第二个 XInput 手柄（XInput #2）；只有一个手柄时 2P 用键盘即可。
- FDS 磁碟机：`设置 → FC/NES → 添加 BIOS…` 选 `disksys.rom`；菜单 `游戏 → FDS 换面`（F9）切下一面。

## 高 DPI / 4K 电视

程序在 `app.manifest` 里声明了 system DPI aware。Windows 的缩放比例（例如 4K 电视常用 200% / 300%）会真正放大界面，而不是把整个窗口当图片拉伸，所以菜单、标题、对话框里的文字是原生清晰的。

- 界面按 Windows 缩放比例整体放大；窗口比屏幕工作区大时会自动缩到能放下。
- 修改 Windows 的缩放比例后，需要**重启程序**才会按新比例重排（当前不支持运行中跨 DPI 切换）。
- 如果仍然觉得小或大，请先检查 Windows 的“缩放与布局”设置，而不是程序里的缩放模式（那个只管游戏画面）。

## 菜单栏

| 菜单 | 内容 |
|---|---|
| 文件 | 打开 ROM…（Ctrl+O）、ROM 操作（CIA 转 CCI / 3DS 解密 / 光盘镜像转换）、退出 |
| 游戏 | 速度（逐帧 / 10%…200%）、暂停/继续、即时存档 ▸、即时读档 ▸、即时存档管理器… |
| 视图 | 缩放模式（整数倍 / 等比缩放 / 拉伸，带勾选）、全屏 |
| 设置 | 系统设置…（F1：缩放 + 窗口失焦 + 输出设备 + 音量；各机种核心选择；PS 记忆卡）、按键设置…、音量增大、音量减小 |
| 工具 | 游侠修改…、联机（GBA 联机线）… |
| 帮助 | 关于 |

全屏时菜单栏自动隐藏，退出全屏后恢复。

## 默认快捷键

| 键 | GBA |
|---|---|
| 方向键 | 十字键 |
| X | A |
| Z | B |
| A | L |
| S | R |
| Enter | Start |
| 右 Shift | Select |
| Esc | 暂停 / 继续 |
| Ctrl+F1 ~ F12 | 即时存档到槽位 1 ~ 12 |
| Shift+F1 ~ F12 | 从槽位 1 ~ 12 读取 |
| Tab（按住） | 快进 |
| F4 | 逐帧前进一帧 |
| Backspace（按住） | 倒带（60 秒内） |
| Shift+Backspace | 后退一帧 |
| F11 | 全屏 |
| F1 | 打开系统设置 |
| F2 | 快速切换缩放模式 |
| F3 | 游侠修改 |
| Ctrl+↑ / Ctrl+↓ | 音量 +10% / −10% |

## 即时存档（槽位）

- **Ctrl+F1 ~ F12** 存档到对应的 1~12 号槽位，**Shift+F1 ~ F12** 读取对应槽位；不需要先切槽位，也不再占用 Alt 组合。
- 默认 5 个栏位；第一次用 Ctrl+F12 会自动补到 12 个。13~30 号可以用菜单里的“+ 新增栏位”扩展，也可以直接在管理器里“复制存档”到目标序号。
- 12 号以后（13~30）主要用于备用或 GALGAME 分剧情存档：先存在 1~12，再在管理器里复制过去。
- `游戏 → 即时存档` / `即时读档` 的二级菜单每页最多显示 10 个，超过后右侧出现滚动条；打开菜单会自动滚到当前槽位。
- 每次存/读档，标题栏会显示“已存入 3 号槽位（18:20:31）· 可在管理器撤销”这类提示，5 秒后恢复原标题。
- 存档文件里实际有 **31 个槽位**：1~30 是可见槽位，第 31 个是隐藏的“撤销点”，菜单和管理器都不显示。
- 每次存/读档前，程序会先把当前状态（存档时还包括被覆盖槽位的旧内容）写进隐藏槽位；管理器里的“撤销存读”可以把游戏/槽位恢复到操作之前。
- 一个 ROM 的即时存档只写一个文件：ROM 同目录、与 ROM 同名的 `.rhs`（例如 `恶魔城.gba` → `恶魔城.rhs`），里面包含所有槽位、每个槽位的快照和备注。
- 载入 ROM 时自动检查这个文件，有就放进读档菜单备用；如果文件和 ROM 不匹配（SHA-256 不同），会弹窗报错并忽略，不影响继续玩。
- 旧版 `saves\State\GBA\<游戏>\slot_XX.rhs` 会在第一次载入时自动导入，下次保存时写进新的单文件。
- 0.3 版写出的旧 `.rhs`（没有快照/备注）可以直接读，保存时自动升级。

## 即时存档管理器

`游戏 → 即时存档管理器…`，打开时游戏自动暂停。

- 左侧只列出**已经有存档的槽位**：画面快照（缩略图）、槽位号、保存时间、备注；空栏位不显示。
- 点击表头 **槽位 / 保存时间 / 备注** 可以排序，再点一次反向：
  - 槽位：从小到大 / 从大到小。
  - 保存时间：从远到近 / 从近到远。
  - 备注：有备注的优先 / 无备注的优先。
- 选中后右侧显示大图、完整时间和备注，可直接编辑备注（最多 300 字）。
- 按钮：**读取**、**复制存档**、**删除**、**保存备注**、**撤销存读**。
- **撤销存读**：恢复到上一次存/读档之前：
  - 上一次是读档：游戏回到读档前的状态（快照/时间/备注都在）。
  - 上一次是存档：把被覆盖的槽位恢复成原内容；如果原来没有存档，就把这个槽位移除。
  - 撤销只能退一步，撤销后按钮变灰，直到下一次存/读档。
- **复制存档**：输入 1~30 的目标槽位；已有存档会先问是否覆盖。复制出的存档带原快照和原备注：
  - 原存档没有备注：新备注写成“时间 复制于槽位 N”。
  - 原存档有备注：完整保留原备注，后面追加“（时间 复制于槽位 N）”。
- 双击某一行也可以直接读取。
- 备注和快照都写进 `.rhs` 文件，换电脑、换 DSH 会话都不会丢。

## 联机（实验，GBA 联机线）

两台 RetroTool 通过 TCP 模拟 GBA 联机线，用于宝可梦交换/对战、马车多卡这类需要联机线的玩法。

**同一台电脑试**（推荐，两个 bat 各开一个，角色不会串）：

1. 双击 `启动-联机主机.bat`（或把你的 `.gba` 拖到它上面），自动是主机，端口 12345。
2. 双击 `启动-联机加入.bat`（或拖同一个 `.gba`），自动以 `_P2` 存档、连 `127.0.0.1:12345`。
3. 等两边右上角都出现“联机：已连接”，再一起走进通信房间选联机。

也可以手动：`工具 → 联机…` 里选主机/加入。注意两个窗口读同一个 `settings.txt`，如果都靠菜单设置，改完那一个要重载 ROM 才生效。

命令行参数（bat 里的写法）：`RetroTool.exe "游戏.gba" --link-host 12345`、`RetroTool.exe "游戏.gba" --link-join 127.0.0.1:12345`。用命令行时角色在载入 ROM 前就定好了，不需要再点菜单、也不需要重载。

**局域网**：主机那台不用改地址；加入方把地址填成主机的内网 IP（例如 `192.168.1.20`），Windows 防火墙要放行这个 TCP 端口。

注意：

- 加入方的存档自动带 `_P2` 后缀（`<游戏>_P2.sav`、`<ROM>_P2.rhs`），不会覆盖主机的存档；第一次用就是新档。
- 改完联机设置要重新载入 ROM 才生效（核心只在载入时读参数）。
- 连接状态会以“联机：等待加入 / 握手中 / 已连接 / 断开”显示在画面右上角（约 5 秒）和标题栏。
- 联机设置窗口会列出本机局域网地址，局域网联机时把它告诉对方。
- 联机时不要用倒带 / 即时读档，两边状态可能不同步（未验证）。程序里这三个操作（倒带、即时读档、撤销存读）在联机模式下会直接拒绝并提示。
- 目前只支持两人、GBA 有线联机，没有加密和鉴权；只在可信的局域网里用。
- 主机/加入的先后顺序不限：加入方连不上时会每 0.75 秒重试（核心 2026-10-30 修复）。
- **两份存档不能完全相同**：如果 P2 是 P1 的字节级副本（同一个训练家 ID），进通信室会握手失败、黑屏报“通信错误”。换一份不同训练家的存档，或者把 `_P2.sav` 里的训练家 ID 改掉（SaveBlock2 偏移 0x0A，改完要重算扇区校验和）。
- 交换完成后游戏不会退出联机状态，主机仍会被联机拖慢；而且走出通信室可能弹“通信错误”。当前建议：**交换完成后直接关掉两个窗口**（关闭时会把 SRAM 写盘，交换结果保留），再重开单人游戏。
- 2026-10-30 已验证：两份不同训练家的存档在本机完成过一次真实宝可梦交换。

## 缩放模式

| 模式 | 效果 |
|---|---|
| 整数倍 | 只按 1x / 2x / 3x 放大，像素最干净，但会有黑边、拖动时跳变 |
| 等比缩放（默认） | 按窗口大小连续缩放，保持 3:2 比例，拖动窗口时实时跟随 |
| 拉伸 | 填满整个窗口，忽略比例（会变形） |

菜单“视图 → 缩放模式”和 F2 都可以切换。

> PS1 / SS 在**小窗口**（画面 ≤ 约 160 万像素）用 HALFTONE 平滑过滤，减少放大毛刺；
> 更大窗口改用最近邻的快速缩放（GDI+ 双线性在 2287×1769 实测 108ms/帧，会把 60fps 拖到 25fps），
> 像素更锐利。其他机种保持最近邻像素清晰。
> 排查卡顿：设环境变量 `RETROTOOL_PERF_LOG=1`，程序每秒把 fps / 最长帧 / 音频欠载写进 `notes\perf.log`。

## 变速 / 逐帧 / 倒带

`游戏 → 速度`：

| 选项 | 行为 |
|---|---|
| 逐帧 | 游戏暂停，每按一次 `F4` 只前进一帧 |
| 10% ~ 200% | 常驻速度；不手动改回来就一直保持（换 ROM 重置 100%） |
| 100% | 正常速度，恢复音频同步 |

- 逐帧 / 慢放 / 快放时，画面左上角显示帧号、速度和**本帧按下的组合键（按先后顺序）**。
- 同一帧里再次按到组合中已有的键时，**取消之前的整个组合，只保留这次新按下的键**：例 `→ A B` 再按 A → `A`；之后再按 C → `A C`。
- 逐帧模式每一帧是一份**独立输入**：按 F4 执行后组合清空。要让角色连续移动，请用普通速度游玩，或在每一帧重新写入同一个键；逐帧模式不会自动把上一帧的按键延续到下一帧。
- 逐帧模式下，按住方向再按 `F4` 会只让这一帧带上该键；按 F4 前点一下再松开，这一下也会写入本帧。
- `Shift+Backspace` 后退一帧；`Backspace` 按住连续倒带，最多 60 秒，逐帧精确。
- **PS1 / SS 倒带**：1 秒一个检查点、60 秒窗口；序列化留在渲染线程，压缩在后台，实测 60fps
  （SS 状态约 6.3~6.9 MB/次，倒带窗口占内存较多）。
- 倒带是“最近检查点 + 输入重放”，所以能精确回到之前某一帧；手动读档或换 ROM 后历史清零。
- 倒带和逐帧都静音；`Tab` 快进仍然是“按住临时加速”，松手回到当前常驻速度。
- `系统设置 → 变速时声音` 默认“静音”；改成“变调跟随速度”后，慢放会降调、快放会升调。

## 按键自定义

菜单“设置 → 按键设置…”打开（和系统设置分开了，F1 打开的是系统设置）。

选中一项 → 点“按下新键” → 按下你要的键。

- 保存到 `config\keys.txt`，下次启动自动读取。
- 点“恢复默认”可以还原。
- 按键冲突时，功能键（暂停、快进等）优先于游戏按键；Ctrl+F1~F12 / Shift+F1~F12 是固定组合，不在设置里。

缩放、窗口失焦、输出设备、音量在“设置 → 系统设置…”（F1）里。

## 配置文件

```
config\keys.txt      按键绑定
config\settings.txt  缩放模式、窗口失焦行为、音量、输出设备、变速声音、上次打开 ROM 的目录
```

`settings.txt` 示例：

```
scale=Fit
inactive=None
volume=80
audiodevice=
speedaudio=mute
lastRomDir=D:\模拟器\gb&gba\rom
```

- `volume` 是 0~100 的主音量，默认 100。
- `audiodevice` 是输出设备名；留空表示“系统默认设备”。设备名在系统里改了或设备拔掉后，会自动回退到默认设备。
- `speedaudio` 是变速时的声音：`mute`（默认静音）或 `pitch`（变调跟随速度）。
- 删除这两个文件就会回到默认设置。

## 存档位置

即时存档跟着 ROM 走：

```
D:\games\游戏.gba
D:\games\游戏.rhs      ← 即时存档，所有槽位 + 快照 + 备注都在这一个文件里
```

原生存档按机种 + ROM 名放程序目录（2026-11-29 起）：

```
saves\
├─ NINTENDO_GAME_BOY_ADVANCE\<ROM 名>\save1.sav    ← 电池存档（每游戏）
├─ SONY_PLAYSTATION\memorycard1.mcd                 ← PS1 整机一张记忆卡
├─ SEGA_SATURN\memorycard1.sav                      ← Saturn 后备内存（32 KB）
├─ SONY_PLAYSTATION_PORTABLE\memorystick1\PSP\…     ← PSP 整张记忆棒
└─ NINTENDO_3DS\user\Azahar\{nand,sdmc,sysdata}     ← 3DS 整机 user 目录
```

详细规则（哪些机种一张卡、哪些每游戏、多份存档怎么选）见 [handover/4-存储布局.md](handover/4-存储布局.md)。

旧版的 `saves\State\GBA\<游戏名>\slot_XX.rhs` 已经不写了，但首次载入对应 ROM 时会自动导入到新的 `.rhs`。

## 倒带（仅运行时占用内存）

设置 → 各机种页底部可开关倒带，并选 5/10/30/60 秒；下拉项会显示该时长的大致内存占用。
快照只存在内存里，关闭游戏/程序自动释放，不写硬盘。NDS/3DS/PSP 也已支持；它们的快照间隔按状态大小降到 1～2 张/秒，估算见设置页。GBA 联机线、NDS 本地无线联机时自动禁用倒带。

## 关于 Windows 安全提示（重要）

第一次运行可能会看到“Windows 已保护你的电脑”。这不是病毒提示，是 Windows 不认识发布者，原因有两个：

1. 程序没有 **Authenticode 代码签名**。
2. 文件从网上下载，带了“来自 Internet”的标记（Mark-of-the-Web）。

彻底消除只有一条路：**给程序做代码签名**。

- 免费/优惠路径：Certum 的 Open Source Code Signing、SignPath Foundation（都需要项目审核）。
- 付费路径：OV 证书（几百元/年，信誉需要积累）、EV 证书（更贵，但信誉即时生效）。

不签名时，可以这样降低门槛：

- 首次运行点“更多信息 → 仍要运行”。
- 或右键 exe → 属性 → 勾选“解除锁定”。
- 发布页公布 SHA-256，用户自行校验。
- 开源项目也可以让用户自己编译（本地编译的文件没有这个标记）。

## 游侠修改（内存搜索 / 金手指）

致敬金山游侠。按 `F3` 或菜单“工具 → 游侠修改…”。

| 区域 | 地址 | 大小 |
|---|---|---|
| EWRAM | 0x02000000 | 256 KB |
| IWRAM | 0x03000000 | 32 KB |
| VRAM | 0x06000000 | 96 KB |

> mGBA 的标准 `SYSTEM_RAM` 只暴露 32KB 的 IWRAM，大多数游戏变量在 EWRAM。这里通过 libretro 的 `SET_MEMORY_MAPS` 拿到了完整的 EWRAM 地址和指针。

用法：

1. 选区域（默认 EWRAM）、类型（默认 16 位），输入游戏里的数值，点“搜索”。
2. 点回游戏窗口，让数值变化（花钱、受伤），游戏会自动恢复。
3. 点回本窗口，游戏自动暂停，再点“搜索”。之后的搜索会自动筛选“和上次相比变化了”的地址；如果改了输入值，则按新值搜。
4. 重复到只剩几个地址。
5. 点击“当前值”直接改；点击“备注”给它起个名字；勾选最前面的框锁定（每 100ms 写回）。
6. 要搜第二个数值时，可以直接改数值再搜。如果现有候选里一个都匹配不上，会弹“未找到结果”：
   - “作为新搜索”：保留现有地址，把这次输入当成一次全新的搜索。
   - “返回上一步”：不改动列表，回去检查数值。
7. 也可以点“清空”——它只清掉没备注、没锁定的地址，保留你标好的那些。

配置：

- “保存备注”直接保存到程序目录下的 `notes\<ROM名>.yxmod`，不弹对话框。
- “另存为”弹出“输入完整路径”的小窗口，不经过 Windows 文件对话框；可以手输 `D:\...`，也可以点“浏览”选文件夹。
- “载入备注”恢复地址和备注，数值读当前内存，不自动锁定。
- 只保存**有备注的地址**（地址、宽度、备注），不保存锁定值和锁定状态。
- 文件是纯文本，可以手改。

一个备注文件示例：

```
# 游侠修改备注
# game=恶魔城-白夜

[0x02001234]
size=2
note=金钱
```

窗口焦点行为：

- 点到“游侠修改”窗口 → 游戏自动暂停。
- 点到浏览器、桌面等其他窗口 → **保持暂停**。
- 点回游戏窗口 → 自动恢复。

## 音频

- 用 Windows 自带的 `waveOut`，16 位立体声，不依赖第三方库。
- mGBA 输出 65536 Hz；优先用设备的 48000 / 44100 Hz 播放，避免 65536 触发系统重采样带来额外延迟，必要时做线性重采样。
- 缓冲 40ms（4 个 10ms 缓冲块），音频队列目标 30ms，硬上限 120ms。
- 按住 Tab 快进时自动静音，避免加速造成的爆音。
- 周期性调用 `timeBeginPeriod(1)`，提高定时精度，减少队列堆积。

### 输出设备与音量

- `F1` → “系统设置”里选择扬声器 / 耳机 / HDMI / 虚拟声卡；默认是“系统默认设备”。
- 点“刷新”重新枚举设备（插拔 USB 耳机后不用重启）；点“试听”在该设备上放一声短音，确认选对了。
- 音量滑条 0~100%，默认 100%；**松开鼠标后会按当前音量播一声 Windows 风格的和弦琶音（C5→E5→G5→C6）**，方便确认大小；游戏内用 Ctrl+↑ / Ctrl+↓ 调音量不会试听。
- 也可以随时按 **Ctrl+↑ / Ctrl+↓** 每次调 10%，标题栏会提示当前音量。
- 设置保存在 `config\settings.txt`（`volume=` / `audiodevice=`），下次启动自动恢复。
- 切换设备会立即重开音频，不用重启程序；选中的设备打不开时自动回退到系统默认设备。
- 播放中途设备被拔掉：自动停止送数据、改用定时器节奏，约 2 秒后尝试用可用设备重开。
- “窗口失焦 → 音量降到 20%”是在当前主音量基础上乘 20%，不是固定值。

## 延迟探针（内录）

`tools\bin\LatencyProbe.exe` 用 WASAPI 内录默认输出设备：播放一声“咔”，录下系统混音，画出波形并标出播放时刻和检测到的起点。

- 需要同目录的 `NAudio.dll`。
- 它测的是**软件链路**（应用缓冲 + Windows 音频引擎），**不包含**电视/音箱的处理。
- 本机实测约 41ms（三次：40.4 / 41.6 / 41.7）。

如果这个数字正常，但耳朵听到的延迟仍然很大，问题就在电视/音箱侧：

- 开电视的“游戏模式 / Game Mode”
- 音频输出设为 PCM，关掉杜比、虚拟环绕、清晰语音、AV Sync 之类的后处理
- 用耳机直连电脑对比一下，能立刻分辨是电视还是电脑


## 音频延迟测试

运行 `tools\bin\LatencyTest.exe`：

- 按 `空格`：画面闪白 + 播放 1kHz 短音。
- 听“声音”比“闪光”晚多少，就是这套音频路径（含 66ms 缓冲）的延迟。
- `Esc` 退出。

如果这个延迟你觉得偏大，可以把缓冲从 4 块减到 3 块（约 50ms），代价是更容易欠载。

## 窗口失焦行为

设置 → “窗口失焦时”：

| 选项 | 行为 |
|---|---|
| 无改变 | 游戏继续跑，声音继续 |
| 暂停游戏 | 切出自动暂停，切回自动继续（手动暂停的不会被自动恢复） |
| 音量降到 20% | 切出时降到当前音量的 20%，切回恢复原音量 |

适合一边看攻略/聊天一边玩的场景。

## 当前限制

- 没有“自动推测血量/金钱”的候选排序
- 没有核心哈希校验 UI
- 没有 ROM 工作台
- 即时存档写在 ROM 同目录，ROM 目录只读时无法保存
- 音频只用 waveOut；设备名受 Windows API 限制，超过 31 个字符会截断
- 没有单独的静音热键（按 Ctrl+↓ 到 0 即可）；没有每设备独立音量
- 高 DPI 只做 system DPI：改 Windows 缩放比例后要重启；不支持运行中跨显示器切换 DPI
- 倒带窗口固定 60 秒，读档/换 ROM 后历史清零；RTC 游戏（宝可梦时钟等）重放可能和真实时间不一致
- TAS 的“逐帧录制 / 输入表格 / 导出 BizHawk”还没做，目前只有变速、逐帧和倒带

## 反馈与测试（2026-11-28）

- **Bug / 打不开 / 黑屏 / 卡顿 / 声音异常 / 按键不生效** → 开 [Issue](https://github.com/TT-Emulator/TT-Emulator/issues/new/choose)（有表单，按项填）；
  **配置、手感、兼容性心得、截图** → [Discussions](https://github.com/TT-Emulator/TT-Emulator/discussions)。
- 有效反馈请带上（缺一项大概率无法复现）：
  1. 版本：菜单「帮助 → 关于」里的版本行和核心名，或 `RetroTool.exe` 的大小/修改时间；
  2. 机种 + 核心：例如 NDS + `melonDS DS 1.4.0-ttver1-20261128`；
  3. 游戏名/编号（**不要附 ROM、BIOS、存档、3DS sysdata**，版权原因不能收）；
  4. 现象 + 复现步骤：第几秒、点了哪个菜单、是否双窗口/联机模式；
  5. 数据：`platform=...`、`av=宽x高`、`fps=`、`clicks=` 这类日志行（诊断开关见 HANDOFF.md）。
- 「当前限制」里写明的边界不用再报；也**不要用“听起来有爆音”代替数据**，贴 `clicks/dropped` 快得多。

## 源码结构

```
src\LibretroCore.cs       libretro 核心的动态加载与回调、内存映射解析
src\MainForm.cs           窗口、菜单、渲染、缩放、按键、存档
src\SystemSettingsForm.cs 系统设置窗口（缩放 + 输出设备 + 音量 + 窗口失焦）
src\KeySettingsForm.cs    按键设置窗口（只改键）
src\KeyBindingConfig.cs   按键动作定义与配置读写
src\MemorySearchForm.cs   游侠修改（内存搜索 / 锁定 / 备注 / 配置）
src\StateSlotFile.cs      单文件多槽位即时存档（RHS3：快照 + 备注 + ROM SHA-256）
src\UndoRecord.cs         隐藏槽位 31 的撤销记录（存/读档前状态 + 被覆盖槽位内容）
src\SlotListControl.cs    槽位二级菜单面板（滚动条 / 新增栏位）
src\StateManagerForm.cs   即时存档管理器（空槽隐藏、备注、复制、排序、读取/删除）
src\SlotNumberForm.cs     复制存档的目标槽位输入（1~30）
src\AudioPlayer.cs        waveOut 音频输出、设备枚举/选择、音量、设备丢失检测
src\Dpi.cs                高 DPI：检测系统缩放、缩放窗体、超出工作区时缩小
app.manifest              system DPI aware 声明（编译时 /win32manifest 嵌入）
src\TimerResolution.cs    1ms 定时精度
src\SaveManager.cs        旧版 .rhs 容器与目录结构（用于迁移）
src\Program.cs            入口（支持 --smoke 自检）
tools\CoreTest.cs         无界面自检：加载核心、跑帧、换游戏、导出截图
tools\SettingsTest.cs     渲染设置窗口截图 + 试听按钮
tools\AudioTest.cs        枚举输出设备、打开/回退、音量范围、实际发声、提示音波形
tools\ChimePreview.cs     导出音量提示音 WAV（调音色时试听）
tools\MemoryFormTest.cs   渲染游侠修改窗口截图
tools\SlotMenuTest.cs     渲染槽位菜单（5/12/30 槽、滚动条）
tools\ScreenShot.cs       截取整个物理屏幕（检查高 DPI 实际渲染）
tools\StateFileTest.cs    多槽位容器 / SHA 校验 / 核心存档往返
tools\MainFormStateTest.cs 端到端存档、新增栏位、读档、音量/设备切换
tools\LatencyTest.cs      空格发声的延迟测试
tools\LatencyProbe.cs     WASAPI 内录延迟探针
tools\KeyTest.cs          按键配置读写测试
tools\SaveTest.cs         旧版 .rhs 容器读写测试
build.ps1                 编译脚本（系统自带 csc.exe）
```
