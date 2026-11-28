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
