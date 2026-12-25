# TestRoms（真游戏测试 ROM / ISO 库）

这个目录专门放**真游戏测试用**的 ROM / ISO，方便后续回归、截图、性能和 2P 验收时直接调用。
目录里的商业 ROM **不进 Git**（`.gitignore` 已排除），换电脑/重装系统前请自行备份。

## 目录结构

```text
TestRoms\
  FC\        .nes / .fds / .unf
  SFC\       .sfc / .smc / .fig / .swc
  MD\        .md / .gen / .smd / .bin
  NDS\       .nds
  3DS\       .3ds / .cci / .cxi / .cia
  PSP\       .iso / .cso / .pbp
  PSP\Homebrew\   homebrew 测试用 pbp/iso/elf
  GB\        .gb（DMG）
  GBC\       .gbc（GBC 彩色）
  GBA\       .gba
  PCE\       .pce / .sgx（HuCard）
  PCE-CD\    .cue / .ccd（CD-ROM²，音轨同目录）
  PS\        .cue / .ccd / .img / .iso（PlayStation）
  SS\        .cue / .iso / .m3u（世嘉土星；原始 MDX 不入库）
  GG\        .gg（Game Gear，免费 homebrew）
  SMS\       .sms（Master System，免费 homebrew）
  NGPC\      .ngp / .ngc（Neo Geo Pocket Color，免费 homebrew）
  3DO\       .iso / .cue + .bin / .chd（3DO，需 BIOS）
  ATARI2600\ .a26 / .bin / .rom（Atari 2600，Stella，无需 BIOS）
  NGAGE\     Nokia N-Gage 游戏/系统镜像（核心选定后确认格式）
  manifest.tsv    文件名/大小/SHA-256/来源/用途
  README.md       本文件
```

## 当前内容

| 平台 | 文件 | 用途 |
|---|---|---|
| PSP | `PSP\RidgeRacer2.iso` | 《山脊赛车 2》加载/菜单/比赛，59.9fps |
| PSP | `PSP\GodOfWar-GhostOfSparta.iso` | 《战神：斯巴达之魂》标题/开场/QTE；Fast Memory 关 + 补帧 |
| PSP | `PSP\Homebrew\HelloWorldPSP.pbp` 等 | 冒烟、设置、即时存档、SAVEDATA、按键/摇杆 |
| SFC | `SFC\CastlevaniaXX.smc` | 冒烟/截图/性能 |
| SFC | `SFC\Castlevania.smc` | 备用 |
| FC | `FC\Contra.nes` | Mesen 崩溃复现/修复；2P 输入 |
| FC | `FC\BattleCity.nes` | Mesen 崩溃复现/修复 |
| MD | `MD\MD-072-StreetFighter2.bin` | 冒烟/2P 输入/截图 |
| MD | `MD\Bomberman.bin`、`BattleCity.bin` | 2P 备用 |
| NDS | `NDS\Castlevania-DawnOfSorrow.nds` | NDS H→Y、双屏黑边验收 |
| 3DS | `3DS\MarioKart7.cxi` | 3DS 单窗口布局/下屏圆角验收 |
| GB | `GB\WarioLand1.gb` | GB（DMG）画面/存档（正常窗口/soak） |
| GB | `GB\SuperMarioLand1.gb` | GB（DMG）画面（正常窗口/soak） |
| GBC | `GBC\WarioLand3.gbc` | GBC 颜色/画面（正常窗口/soak） |
| GBC | `GBC\SuperMarioLand2.gbc` | GBC 颜色/画面（正常窗口/soak） |
| GBC | `GBC\ZeldaOracleOfSeasons.gbc` | GBC 颜色/画面（正常窗口/soak，塞尔达 大地之章） |
| GBC | `GBC\ZeldaOracleOfAges.gbc` | GBC 颜色/画面（正常窗口/soak，塞尔达 时空之章） |
| GBA | `GBA\MarioKartAdvance.gba` | GBA 冒烟/画面/性能 |
| GBA | `GBA\StreetFighterII-Turbo-Revival.gba` | GBA 真游戏冒烟/按键/画面 |
| PCE | `PCE\Bomberman93.pce` | PCE HuCard 冒烟/2P/画面 |
| PCE | `PCE\PCGenjin.pce` | PCE HuCard 冒烟/画面 |
| PCE | `PCE\Gradius.pce` | PCE HuCard 冒烟/画面 |
| PCE-CD | `PCE-CD\CastlevaniaX-RondoOfBlood.cue` | PCE CD 血之轮回（已用 syscard3 启动到开场） |
| PS | `PS\Castlevania-SOTN-CHS.cue` | PS1 月下夜想曲汉化版（Mode2/2352 + BIOS，已到标题） |
| PS | `PS\SilentHill-JP.iso` | PS1 寂静岭日版（SLPM_861.92，已到标题/开场；PCSX 主核心） |
| SS | `SS\Castlevania-SOTN-SS.cue` + `.iso` | SS 月下夜想曲日版（2048 展开 206,033 扇区 / 421,955,584 B；已到标题/存档选择，59.8fps） |
| SS | `SS\Castlevania-SOTN-SS.m3u` | SS 多盘索引（单盘验证；Beetle Saturn 认 m3u） |
| SMS | `SMS\blackcastle.sms` | SMS 真实游戏（免费 homebrew，59.9fps、2P PASS） |
| SMS | `SMS\tempest-2k.sms` | SMS 4 MB mapper 测试（免费 fan port） |
| GG | `GG\blackcastle.gg` | GG 真实游戏（免费 homebrew，59.8fps） |
| GG | `GG\jazz_jackrabbit.gg` | GG 真实游戏（免费 fan port） |
| NGPC | `NGPC\sodchess.ngp` | NGPC 真实游戏（免费 homebrew，棋盘/光标可操作，60.0fps） |
| NGPC | `NGPC\puzzle-gems.ngp` / `gears-of-fate.ngp` / `another-day-in-hell.ngp` / `ngpc-template.ngc` | NGPC 画面/菜单/兼容性（免费 homebrew；另一天在片头后卡住，见 3.11 §3.4） |
| PSV | `PSV\Homebrew\NFSSE-PSVita.vpk` | PSV 真实游戏（NFSSE 原生 port；60.0fps，需 NFS SE 测试数据） |
| PSV | `PSV\Homebrew\VitaPong.vpk` / `ViTetris.vpk` / `ShooterSpace.vpk` | PSV homebrew 冒烟/固件安装验证 |
| PS3 | `PS3\Homebrew\NFSSE-PS3.pkg` | PS3 真实游戏（PKG 自动安装；能启动，画面损坏见 3.12 §3.2） |
| PS3 | `PS3\Homebrew\TLOU-Demo-131MB.pkg` / `TLOU-Demo-Fix.pkg` | TLOU **启动器**（131 MB，不是完整 Demo；完整内容约 2 GB 未下，仅验证 PKG 安装流程） |
| PS3 | `PS3\Need for Speed - Most Wanted - A Criterion Game (Japan).iso` | **真实商业游戏**（NFS MW 2012 日版，4,725.6 MB；RPCS3 60.3fps/0 长帧，但 Vulkan 无画面） |
| WiiU | `WiiU\Zelda no Densetsu - Kaze no Takuto HD (Japan).wux` | **真实商业游戏**（风之杖 HD 日版，2,713.3 MB，加密 WUX；缺 disc key，`loaded=False`） |
| WiiU | `WiiU\Homebrew\MutantMudds\`（`code\_uberMudds.rpx` + content/meta） | Mutant Mudds Super Challenge Event Preview（解密 Loadiine 格式；Cemu 画面正确、47.5fps） |
| WiiU | `WiiU\Homebrew\homebrew_launcher.rpx` | Cemu homebrew 启动测试（本机缺有效 keys，加载后 0xC0000005） |
| 3DO | `3DO\Sword  Sorcery (Japan).chd` | Sword & Sorcery 日版（CHD LZMA；已装原版 BIOS 包，核心加载 panafz10.bin + panafz1-kanji.bin，已到标题/片头并出声；声音卡顿已修） |
| ATARI2600 | `ATARI2600\Atlantis II (USA).a26` | Atlantis II 美版 4K 卡带（Stella 核心，无 BIOS；真实窗口 59.9fps） |
| NGAGE | `NGAGE\Call of Duty (USA Europe) (EnFrDeEsIt) (Review Kit 110) (v1.2).zip` | Call of Duty N-Gage 游戏包（含 system/apps；已装 SYM.ROM，已跑出片头/主菜单/难度选择，5/OK/7/右软键实测有效） |

> GG/SMS/NGPC 的验收 ROM 都是**网上可自由获取的 homebrew**（不是商业 ROM），来源 URL/用途写在 `manifest.tsv`；
> 它们也用来避免“只有商业 ROM 才能验收”的依赖。
> 3DO 的 `.chd`（LZMA/CD 压缩）识别需要 `tools\chdman.exe`（已随附 0.289）；没有 chdman 时请先转 CUE/BIN。
> N-Gage 已使用用户提供的 `SYM.ROM`（18,612,224 B，NEM-4 固件，`cores\NOKIA_NGAGE\bios\SYM.ROM`）；
> 3DO 已装用户提供的 BIOS 包（panafz10.bin 等），核心加载原版 BIOS；没有 BIOS 时会退回内置 Opera Boot。

`manifest.tsv` 是机器可读清单，包含每个文件的 **SHA-256**，用于确认“测试用的还是同一个 ROM”。

## 以后加 ROM

1. 按平台丢进对应子目录；文件名用英文/拼音 + 版本，避免空格和特殊字符；
2. 在 `manifest.tsv` 追加一行（或重新生成，见下）；
3. 如果有新的验收用途，同步更新 `handover\3.5-FC-SFC-MD.md` / `handover\3.4-PSP.md` 和 `HANDOFF.md`。

重新生成 manifest（会计算 SHA-256，3 GB 级 ISO 需要一点时间）：

```powershell
# 在项目根目录执行；按实际文件列表改 $rows
powershell -NoProfile -ExecutionPolicy Bypass -File tools\UpdateTestRomManifest.ps1
```

## 注意

- 不要把 `TestRoms\` 里的商业 ROM/ISO 提交到 Git；
- 不要用 `TestRoms` 里的 ROM 做“核心/前端功能是否正常”的唯一依据：先跑 homebrew，再跑真游戏；
- FDS 需要 `system\disksys.rom`；PCE CD 需要 `system\syscard3.pce`（本目录暂无 FDS/PCE CD BIOS）。
- SS 需要 `system\sega_101.bin`（日版）或 `mpr-17933.bin`（美/欧版）；本目录的 SS 月下是“2048 展开”的镜像：
  盘上实际是数据轨 204,813 扇区 + 一条 1,220 扇区的警告音轨（Alucard 语音，放进 CD 机会播），
  **游戏 BGM/音效在数据轨的 `SD\*.PCM` 里，不依赖 CD 音轨**，所以游戏声音是完整的；开机到标题约 45 秒
  （详见 `handover\3.8-SS.md`）。
