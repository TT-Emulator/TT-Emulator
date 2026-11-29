# GB / GBC / SGB 开机画面（BIOS）放置说明

> 适用：RetroTool 2026-11-26 及以后版本（`设置 → 开机画面（启动动画）`）。
> NDS 的 BIOS/固件见第 3.5 节。
> 本文只讲**文件放哪里、叫什么、怎么验证**；不提供 BIOS 文件本身。

## 1. 结论（TL;DR）

1. 把 dump 出来的 BIOS 放到 **`RetroTool\system\`**（和 `RetroTool.exe` 同级的 `system` 文件夹）；
2. 文件名必须是：

   | 机种 | 文件名 | 典型大小 |
   |---|---|---|
   | GB / GBP / MGB（DMG） | `gb_bios.bin` | 256 B |
   | GBC（CGB/CGBE） | `gbc_bios.bin` | 2304 B（0x900） |
   | SGB / SGB2 | `sgb_bios.bin` | 256 B |

3. 放好后启动游戏；`设置 → 开机画面` 勾选 = 播放，取消 = 跳过；
4. 想先确认文件对不对：`tools\check-bios.ps1`（见第 4 节）。**文件名对 + CRC 对**，核心才会用。

## 2. 为什么需要它

- GBA 的开机动画来自 `system\gba_bios.bin`（项目里已有，16,384 B）；
- **GB/GBC 的“任天堂 logo + 叮”来自各自的 boot ROM**，mGBA 的 GB 核心**没有内置**，
  只有检测到合法 BIOS 文件时才播放，否则自动跳过（直接进游戏，不报错）；
- 所以没有 BIOS 时，“开机画面”开关对 GB/GBC 不产生可见效果。

## 3. 核心怎么认这个文件（决定你放得对不对）

mGBA libretro 入口按机种选文件名：

- DMG 卡 → `gb_bios.bin`
- CGB 卡 → `gbc_bios.bin`
- SGB 卡 → `sgb_bios.bin`

并且用 **CRC32 白名单** 校验（`src/gb/gb.c` 的 `GBIsBIOS`）。白名单：

| CRC32 | 型号 | 安装为 |
|---|---|---|
| `C2F5CC97` | DMG0 | `gb_bios.bin` |
| `59C8598E` | DMG | `gb_bios.bin` |
| `E6920754` | MGB | `gb_bios.bin` |
| `EC8A83B9` | SGB | `sgb_bios.bin` |
| `53D0DD63` | SGB2 | `sgb_bios.bin` |
| `41884E46` | CGB | `gbc_bios.bin` |
| `E8EF5318` | CGB0 | `gbc_bios.bin` |
| `E95DC95D` | CGBE | `gbc_bios.bin` |
| `FFD6B0F1` | AGB | `gbc_bios.bin` |
| `570337EA` | AGB0 | `gbc_bios.bin` |

CRC 不在表里（包括网上的“通用 boot rom”、开源替代品）→ 核心会**静默丢弃并跳过**，
表现就是“放了文件但没有开机动画”。这是 mGBA 的行为，不是 RetroTool 的 bug。

## 3.5 NDS（melonDS）

| 文件（放 `system\`） | 大小 | 来源 |
|---|---|---|
| `bios7.bin` | 16,388 B | 原 `biosnds7.rom` |
| `bios9.bin` | 32,768 B | 原 `biosnds9.rom` |
| `firmware.bin` | 262,144 B | 原 `Firmware.BIN` |

- 三个都**可选**：缺了 melonDS 用 FreeBIOS + 默认固件，游戏仍能跑（日志会写 `Bios ARM9 not found`）；
- melonDS 会改写 `firmware.bin`（存触摸校准/昵称等），并在旁边留 `.bak`；这是核心行为；
- NDS 的“开机画面”对应 `melonds_boot_directly`：设置页“跳过开机动画直接启动”勾选=直接进游戏，
  取消=进 DS 固件菜单。

## 3.6 SS / 世嘉土星（Beetle Saturn）

| 文件（放 `system\`） | 大小 | 用途 / 标准 md5 |
|---|---|---|
| `sega_101.bin` | 524,288 B | 日版 BIOS 1.01；md5 `85ec9ca47d8f6807718151cbcca8b964`（**日版游戏必需**） |
| `mpr-17933.bin` | 524,288 B | 美/欧版 BIOS 1.01；md5 `3240872c70984b6cbfda1586cab68dbe`（美/欧版游戏） |

- 两个文件都是 512 KB；日版《恶魔城月下夜想曲》用 `sega_101.bin` 即可；
- 本机实际使用的是 SSF（`D:\模拟器\SS_SSF\Bios`）里的两个 dump：
  `SEGA101[C]_V0.11.BIN`（md5 `B451E55134077A5734E1026E756C9E14`，已复制为 `sega_101.bin`）和
  `V-Saturn 1.01 region free.bin`（md5 `A50889262B8DFCA5F6E200EECD554DF6`，已复制为 `mpr-17933.bin`）；
  它们的 md5 与 libretro 文档不同（改版 dump），但 Beetle Saturn 实测能正常启动日版游戏；
- 缺少时核心会报 `Cannot open BIOS file "sega_101.bin"` / 黑屏；前端会先弹“缺少 SS BIOS”；
- 卡带类固件（`mpr-18811-mx.ic1` 拳皇 95、`mpr-19367-mx.ic1` 奥特曼）**不需要**，只有那两个游戏要用。

## 4. 校验 / 安装（推荐）

```powershell
$R = 'C:\Users\wxj85\Desktop\RetroTool'

# 只校验，不复制
powershell -NoProfile -ExecutionPolicy Bypass -File "$R\tools\check-bios.ps1" -Path "D:\dump\gb_bios.bin"

# 校验通过后，按型号自动装到 system\
powershell -NoProfile -ExecutionPolicy Bypass -File "$R\tools\check-bios.ps1" -Path "D:\dump\gb_bios.bin" -Install
```

输出示例：

```
file = D:\dump\gb_bios.bin
size = 256 B
crc32 = 59C8598E
result = OK  model=DMG  ->  gb_bios.bin
installed = C:\Users\wxj85\Desktop\RetroTool\system\gb_bios.bin
```

> 自测：CRC 实现正确（字符串 `123456789` → `CBF43926`）；现有 `system\gba_bios.bin`
> 会被判为 UNKNOWN（它是 GBA BIOS，不在 GB 白名单里，属正常）。

## 5. 验证开机画面

1. `设置 → 开机画面（启动动画）` 保持勾选（`config\settings.txt` 里 `bootanim=On`）；
2. 打开一个 **DMG 游戏**（如 `Wario Land 1.gb`）：应出现任天堂 logo + 开机音；
3. 打开一个 **GBC 游戏**（如 `Wario Land 3.gbc`）：应出现 GBC 开机画面；
4. 取消勾选后再开：应直接进游戏（跳过 BIOS 动画）。
5. 如果放了文件仍没有动画：先跑第 4 节的校验，看 CRC 是否 OK、`-Install` 装的是哪个文件名。

## 6. 常见问题

| 现象 | 原因 | 处理 |
|---|---|---|
| 放了 BIOS 但没动画 | CRC 不在白名单 | 用 `check-bios.ps1` 看 `result` |
| 文件名大写/带后缀 | 核心按精确文件名找 | 改成 `gb_bios.bin` / `gbc_bios.bin` / `sgb_bios.bin` |
| 放错目录 | 核心只读 `system\` | 放到 `RetroTool\system\` |
| GBC 卡用了 `gb_bios.bin` | 按机种选文件名 | 改名或两个都放 |
| GB 游戏没有动画、GBA 有 | GB BIOS 缺失或 CRC 不对 | 同上 |
| 开机画面开关无效 | `bootanim=Off` 或 `mgba_skip_bios=ON` | 设置里勾上；确认 `settings.txt` |

## 7. 版权与来源

- 任天堂的 boot ROM 受版权保护，**项目不附带、也不从网上下载**；
- 请使用你**自己掌机 dump** 出来的文件（或你合法拥有的副本）；
- 开源替代 boot ROM（如 SameBoy 的）CRC 不同，mGBA 不会接受；要支持需改核心并回归，属于另一项工作。

## 8. 相关文档

- 机种总览：[3.2-其他机种.md](3.2-其他机种.md)
- 前端/菜单/音频：[1-前端与框架.md](1-前端与框架.md) §4.0
- 校验工具：`tools\check-bios.ps1`
