# TT Emulator (RetroTool)

**One portable Windows executable. 26 platform tabs, 29 systems and variants, from Game Boy to PlayStation Vita — with saves, rewind, input remapping and disc tools already solved.**

TT Emulator is a multi-system emulator front-end built around [libretro](https://www.libretro.com/) cores. It is not "another RetroArch": the goal is a small, self-contained Windows program that behaves like an appliance — copy the folder, run the exe, play — and where compatibility claims are backed by a real game, a counter and a screenshot.

> **Naming:** the product name is **TT Emulator**; the executable, config keys and environment variables keep the historical internal name **RetroTool** (`RetroTool.exe`, `config\settings.txt`, `RETROTOOL_*`). They are the same project.

![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D4)
![License](https://img.shields.io/badge/license-GPL--3.0-blue)
![Status](https://img.shields.io/badge/status-pre--1.0-orange)

## Why this exists

Most multi-system setups are powerful but fragmented: one emulator per system, five shortcut schemes, BIOS files scattered across folders, and a different save-state format for every core. TT Emulator makes the opposite trade:

- **One exe, one folder, no installer.** No registry writes, no runtime to install (uses the .NET Framework 4.8 that ships with Windows 10/11). Copy the directory to a USB stick and it still works.
- **Only the options that matter.** Each system page exposes the handful of settings that system actually needs. The long core-option list is still available behind *Advanced core options*: grouped, searchable and explained.
- **Cross-system features are implemented once.** Save states, rewind, speed control, memory search, controller mapping, disc-image tools and dual-screen layout work the same way on every system. When a core cannot support something, the menu item is greyed out with a reason instead of being silently broken.
- **Claims are measurable.** Every "playable" statement in this README is backed by a real game running in the real main window, with counters, screenshots, and (for the hard cases) a reproducible soak test. Development logs and known limitations are public in [`HANDOFF.md`](HANDOFF.md).

## Highlights

- **29 systems/variants on 26 platform tabs** — GB/GBC, GBA, NDS, 3DS, NES/FDS, SNES, N64, GameCube/Wii, Wii U, Master System/Game Gear, Mega Drive, Saturn, Dreamcast, PS1, PS2, PSP, PS3, PS Vita, Xbox, Xbox 360, MSX, X68000, NeoGeo (AES/MVS + CD), NeoGeo Pocket Color, PC Engine (+ CD-ROM²).
- **Save states** — a single `.rhs` file next to the ROM, 31 slots (30 visible + 1 hidden undo), thumbnail, note, and ROM SHA-256 validation; a manager for sorting, copying, deleting and undoing a save/load.
- **Rewind** — hold `Backspace`, up to 60 seconds; checkpoint interval adapts to the core's state size (5/s on light systems, 1–2/s on heavy ones); rewind is silent and can step forward/back while paused.
- **Speed and frame stepping** — 10–200% persistent speed, `Tab` fast-forward, `F4` one frame at a time, `Shift+Backspace` one frame back.
- **Memory search** — 8/16/32-bit value search, change filtering, freeze/lock, notes, `.yxmod` files. A modern nod to the old "game wizard" tools.
- **Disc tools** — convert between MDX, ISO, CUE+BIN, CCD+IMG and CHD; MDX full-track parsing preserves CD audio tracks; `.m3u` multi-disc switching.
- **Content-based disc identification** — `.iso` files are recognised by PVD/sector geometry/volume ID (`PS3VOLUME`, `XGD2DVD_NTSC`, `SEGASATURN`, `PLAYSTATION`, `PSP GAME`, …), not by file extension. The old "unknown `.iso` → PSP" fallback is gone.
- **Display** — integer / aspect-fit / stretch scaling, native 1× pixel-perfect window, scanlines (off/light/medium/strong), per-monitor-v2 DPI awareness for 4K at 300%, NDS/3DS dual-screen and portrait modes.
- **Input** — keyboard + XInput, per-system and per-player mappings, real-hardware button layouts (DualShock, GameCube, N64, Saturn, NeoGeo, …), native 2P on many systems, 3P/4P on GameCube.
- **Three UI languages** — Simplified Chinese, Traditional Chinese and English (`Settings → General → Language`, restart required; `RETROTOOL_LANG` overrides it for tests).
- **Verification built in** — debug overlay (green frame, timing HUD, colour bars), per-second logs, and 140+ test/soak/audit tools under `tools\`.

## Screenshots

| English UI — general settings | Per-system keyboard and gamepad mapping |
|---|---|
| <img src="docs/images/settings-general.png" width="420" alt="General settings in English"> | <img src="docs/images/key-settings.png" width="520" alt="Key settings for GBA"> |

| PlayStation 3 — *Need for Speed: Most Wanted* (60.5 fps, 0 long frames) | Xbox 360 — *Ninja Gaiden II* (60 fps, chapter 1 cutscenes) |
|---|---|
| <img src="docs/images/gameplay-ps3.png" width="430" alt="NFS Most Wanted running on the PS3 core"> | <img src="docs/images/gameplay-x360.png" width="430" alt="Ninja Gaiden II title screen on the Xbox 360 core"> |

| Wii U — *Mutant Mudds Super Challenge* (experimental, ~47 fps) | PS Vita — *NFS: Shift* (experimental, 60 fps menu) |
|---|---|
| <img src="docs/images/gameplay-wiiu.png" width="430" alt="Mutant Mudds running on the Wii U core"> | <img src="docs/images/gameplay-psv.png" width="430" alt="NFS Shift running on the PS Vita core"> |

> Screenshots are from the real main window; the window title and menu strips were cropped for the gallery. All gameplay captures were taken with the debug overlay off so the game area is unobstructed.

## Supported systems

Legend: **Playable** = real software booted and driven in the main window; **Experimental** = it runs, but a major subsystem (performance, audio, save states, or stability) is still being worked on; **Planned** = wired but not exposed yet.

### Nintendo handhelds

| System | Default core (alternates) | Status | Verified with |
|---|---|---|---|
| Game Boy / Game Boy Color | mGBA | Playable | *Wario Land*, *Super Mario Land*, *Zelda: Oracle of Ages/Seasons* |
| Game Boy Advance | mGBA (netlink build; official nightly alternate) | Playable | *Mario Kart: Super Circuit*, *Street Fighter II Turbo Revival*; link-cable experiment paused |
| Nintendo DS | melonDS | Playable | *Castlevania: Dawn of Sorrow*; dual screen, touch, save states |
| Nintendo 3DS | Azahar | Playable | *Mario Kart 7*; dual screen, portrait, red/cyan 3D |

### Nintendo consoles

| System | Default core (alternates) | Status | Verified with |
|---|---|---|---|
| NES / Famicom (+ FDS) | Mesen (FCEUmm) | Playable | *Contra*, *Battle City*; FDS side switching |
| SNES / Super Famicom | Snes9x | Playable | *Castlevania: Dracula XX* |
| Nintendo 64 | Mupen64Plus-Next / ParaLLEl N64 (Angrylion software renderer) | Playable | *Castlevania: Legacy of Darkness*; 59.8 fps, 0 long frames |
| GameCube / Wii | Dolphin | Playable | *Tales of Symphonia*, *Zelda: Twilight Princess*; occasional Wii shader-compile pauses |
| Wii U | Cemu | Experimental | *Mutant Mudds Super Challenge*; correct 1280×720 picture, ~47 fps |

### Sega

| System | Default core (alternates) | Status | Verified with |
|---|---|---|---|
| Master System / Game Gear | Genesis Plus GX | Playable | *Black Castle* (SMS), *Jazz Jackrabbit* (GG) |
| Mega Drive / Genesis | Genesis Plus GX | Playable | *Street Fighter II*, *Bomberman*; native 2P |
| Saturn | Beetle Saturn | Playable | *Castlevania: Symphony of the Night* (JP); 59.8 fps, 0 long frames |
| Dreamcast | Flycast | Playable | *Resident Evil: Code Veronica*; 60 fps and 30 fps sections both timed |

### Sony

| System | Default core (alternates) | Status | Verified with |
|---|---|---|---|
| PlayStation | Beetle PSX / PCSX-ReARMed / SwanStation | Playable | *Castlevania: SotN*, *Silent Hill*; dual analogue sticks, two memory-card ports |
| PlayStation 2 | PCSX2 / ParaLLEl PS2 (Play!) | Playable | *Castlevania: Lament of Innocence*; 59.8 fps, 0 long frames |
| PSP | PPSSPP | Playable | *Ridge Racer 2*, *God of War: Ghost of Sparta*; 59.9 fps |
| PlayStation 3 | RPCS3 | Experimental | *Need for Speed: Most Wanted* (2012); 60.5 fps, 0 long frames, minor colour noise |
| PlayStation Vita | Vita3K | Experimental | *NFS: Shift* (NFSSE port), *Gravity Rush*; texture-flicker investigation ongoing |

### Other systems

| System | Default core (alternates) | Status | Verified with |
|---|---|---|---|
| Xbox (original) | xemu | Playable (limited) | *Dead or Alive 3* demo; MCPX/Flash BIOS required |
| Xbox 360 | Xenia Edge | Experimental | *Ninja Gaiden II* (JP); title, menus and Chapter 1 cutscenes at 60 fps |
| MSX | fMSX / blueMSX | Playable | *Metal Gear 2*; 60 fps |
| Sharp X68000 | PX68K | Playable (floppy/HDD only) | *Akumajou Dracula*; ~52 fps |
| NeoGeo (AES/MVS + CD) | FBNeo | Playable | *Samurai Shodown RPG* (NeoGeo CD) |
| NeoGeo Pocket Color | Beetle NeoPop | Playable | *SODChess*; 60 fps |
| PC Engine / PCE CD | Beetle PCE | Playable | *Bomberman '93*, *PC Genjin*, *Castlevania: Rondo of Blood* |

### Planned

| System | Status |
|---|---|
| WonderSwan / WonderSwan Color | Platform definition and key layout exist; no core is wired yet |

> "Playable" does **not** mean every game works. It means this project has personally booted and driven the listed game on this machine, and recorded what happened. See [Known limitations](#known-limitations) for the honest edges.

## Quick start

1. **Get a build.** Download the latest package from [Releases](https://github.com/TT-Emulator/TT-Emulator/releases), or build from source (below). Test packages come in two flavours: a ~17 MB starter (GBA/GB/GBC, NDS, 3DS cores) and a ~228 MB full-core package (all 66 cores); neither bundles BIOS or firmware — add them as described below. The Git repository does not include cores.
2. **Unpack anywhere writable.** The folder is the installation: no registry entries, no `%APPDATA%` dependencies.
3. **Add cores and BIOS.** A core goes in `cores\<SYSTEM_NAME>\core\<name>.dll`; its BIOS/firmware goes in `cores\<SYSTEM_NAME>\bios\`. Legacy `cores\<name>.dll` is still read. Per-system pages show the exact expected path; versions and SHA-256 are in `cores.manifest.json`.
4. **Run `RetroTool.exe`.** Press `Ctrl+O`, drag a ROM onto the window, or pass a path on the command line:

   ```powershell
   .\RetroTool.exe "C:\games\game.gba"
   ```

5. **Pick the core once.** Each system page has a core dropdown; the choice is stored in `config\settings.txt`. Unknown/unregistered cores are shown but not selectable.

### Cores and system files

The project does not auto-download anything. Get libretro cores from the [libretro buildbot](https://buildbot.libretro.com/nightly/windows/x86_64/latest/) (or upstream releases), verify them against `cores.manifest.json`, and drop them into the layout above. Some cores need data files:

- **NDS**: optional `bios7.bin`, `bios9.bin`, `firmware.bin` (FreeBIOS otherwise).
- **3DS**: Azahar `sysdata` for shared fonts.
- **PSP**: PPSSPP `assets` under `bios\PPSSPP\`.
- **GameCube/Wii**: Dolphin `Data\Sys` under `bios\dolphin-emu\Sys\`.
- **PS1**: `scph5500.bin` / `scph5501.bin` / `scph5502.bin`.
- **Saturn**: `sega_101.bin` or `mpr-17933.bin`.
- **PS2**: a 4 MB PS2 BIOS.
- **Xbox**: `mcpx_1.0.bin` + a Flash BIOS.
- **PS3 / PS Vita**: official firmware packages.
- **Wii U**: `keys.txt` and system titles.
- **Xbox 360**: no firmware required.

ROMs, BIOS, firmware, keys and cores are **not** included in this repository.

## Default controls

Defaults for Game Boy Advance; every system and player can be remapped separately under `Settings → Key settings`.

| Action | Keyboard | Action | Keyboard |
|---|---|---|---|
| D-pad | Arrow keys | A / B | `X` / `Z` |
| L / R | `A` / `S` | Start / Select | `Enter` / `Right Shift` |
| Save state (slot 1–12) | `Ctrl+F1`–`F12` | Load state (slot 1–12) | `Shift+F1`–`F12` |
| Fast-forward (hold) | `Tab` | Pause / resume | `Esc` |
| Frame step | `F4` | Step back one frame | `Shift+Backspace` |
| Rewind (hold) | `Backspace` | Fullscreen | `F11` |
| Settings | `F1` | Cycle scaling mode | `F2` |
| Memory search | `F3` | Volume ±10% | `Ctrl+↑` / `Ctrl+↓` |
| Swap disc / FDS side | `F9` | Debug overlay | `Ctrl+Shift+D` / `RETROTOOL_DEBUG=1` |

> `F4` is frame step. The debug overlay is a verification tool (tool menu or `Ctrl+Shift+D`); it paints a green frame, a timing HUD and colour bars, and is meant for screenshots, not normal play.

## Saves, states and portability

```
<game>.gba                 your ROM (untouched)
<game>.rhs                 all save states: 31 slots, thumbnails, notes, ROM SHA-256
saves\
  NINTENDO_GAME_BOY_ADVANCE\<ROM name>\save1.sav
  SONY_PLAYSTATION\memorycard1.mcd        (128 KB memory card, two ports supported)
  SEGA_SATURN\memorycard1.sav             (32 KB backup RAM)
  SONY_PLAYSTATION_PORTABLE\memorystick1\ (whole PSP memory stick)
  NINTENDO_3DS\user\Azahar\               (whole 3DS user directory)
config\
  settings.txt              global and per-system settings
  keys-<platform>.txt       keyboard and gamepad mappings per system and player
  core-options\<platform>.txt
```

- Save states live next to the ROM, so moving a game folder moves its states. The ROM directory must be writable.
- Battery saves, memory cards and whole-machine storage live under `saves\<SYSTEM>\`, so they survive a reinstall, a folder copy, or a different PC.
- Old `saves\State\<system>\<game>\slot_XX.rhs` files are imported automatically on first load.
- The `.rhs` container validates the ROM SHA-256 and refuses to load a state belonging to a different ROM.

## Disc and ROM tools

`File → ROM operations`:

- **Disc image conversion** — MDX (Daemon Tools), ISO, CUE+BIN, CCD+IMG, raw 2352 `.img`, CHD → ISO / CUE+BIN / CHD.
- **MDX multi-track parsing** — reads `footer_offset` from the 64-byte header, derives the data/audio boundary from the ISO PVD, and writes CUE/BIN with the CD audio track preserved (2352 bytes/sector, 2-second pregap). Converting to ISO keeps only the data track and warns you.
- **PS1 2048-byte images** — expanded once to a 2352 Mode 2 cache under `saves\Cache\PS1\`; without this the BIOS lands in the CD player. These images automatically use PCSX-ReARMed.
- **3DS CIA → CCI**, **Xbox >4 GB ISO deep scan**, **`.m3u` multi-disc** with `F9` disc swap.
- **Content-based identification** — the identifier reads container magic, sector geometry, PVD system/volume IDs, `SYSTEM.CNF` and root directories. Regression: **23/23 real images** (PS1, PS2, PS3, PSP, Saturn, Dreamcast, PCE CD, GameCube, Xbox, Xbox 360, X68000, Wii U, GDI, m3u, CUE, CSO).
- **CHD** needs an external `chdman.exe`; CDI and NeoGeo CD samples are still missing from the regression set, and that boundary is documented.

## Build from source

Requirements: Windows 10/11 x64, .NET Framework 4.8, and the Roslyn C# compiler from Visual Studio Build Tools. The script has a legacy `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe` fallback, but the current source needs Roslyn-grade C# support.

> The repository tracks source, not binaries. Before the first build, put the runtime dependencies from a release package (or NuGet) in the repository root: `NAudio.dll`, `Concentus.dll`, `SDL2.dll`, `System.Buffers.dll`, `System.Memory.dll`, `System.Numerics.Vectors.dll`, `System.Runtime.CompilerServices.Unsafe.dll`.

```powershell
git clone https://github.com/TT-Emulator/TT-Emulator.git
cd TT-Emulator
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\build-tools.ps1
.\RetroTool.exe
```

`build.ps1` compiles `src\*.cs` into `RetroTool.exe` with `/codepage:65001` (UTF-8 source), the PerMonitorV2 manifest and the application icon. `tools\build-tools.ps1` rebuilds the test/diagnostic executables in `tools\bin\`; run it after changing anything under `src\` or a test would silently test an old binary.

> Do not replace `RetroTool.exe` while it is running (`CS0016`). Close the window normally so SRAM is flushed.

### Custom core sources

Our modifications to mGBA, melonDS DS, Azahar, FBNeo, Cemu and Vita3K are archived as source snapshots and patches in [`custom-cores/`](custom-cores/README.md), together with the companion NDS WiFi service. Each core keeps its upstream license. Compiled core DLLs ship with release packages rather than being stored in Git branches.

## How this project verifies claims

The rule is simple: no "should work". A feature is done when a real game boots in the real main window and the numbers agree.

```powershell
# Structural regression
.\tools\bin\SettingsTabsTest.exe          # 150/150 - 27 tabs, no overlap, <1.5 s construction
.\tools\bin\ControllerLayoutTest.exe      # 105/105 - real-hardware button layouts
.\tools\bin\KeySettingsTest.exe           # 30/30  - keyboard/pad remapping
.\tools\bin\LanguageTest.exe              # 17/17  - zh-CN / zh-TW / en
.\tools\bin\DiscIdentifyTest.exe .\TestRoms .\notes\reports\disc-identify-report.txt  # 23/23

# Asset audit: missing primary/alternate cores, BIOS, external absolute links
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\AuditAssets.ps1

# Real main window, per-second fps / long frames / audio / screenshots
.\tools\bin\PspSoakTest.exe "<rom or cue>" --secs 60 --shot-dir .\screenshots\verify --shot-every 10
```

- **Debug mode** (`RETROTOOL_DEBUG=1` at launch, or `Ctrl+Shift+D` in game) draws a green frame around the real picture, a timing HUD and colour bars, and writes `notes\debug-state.log`, `notes\audio-scope.log` and screenshots that can be judged without OCR.
- **Performance logs**: `RETROTOOL_PERF_LOG=1` writes per-second fps, paint time, longest frame, long-frame count and audio underruns to `notes\perf.log`; `RETROTOOL_CORE_LOG=1` captures the core's own log.
- **Evidence lives in the repo**: screenshots under `screenshots\`, reports under `notes\reports\`, and the development log in [`HANDOFF.md`](HANDOFF.md) with root cause, fix and rollback point for each round.

## Known limitations

- **Windows only** (10/11 x64). No Linux, macOS, Android or ARM build.
- **No TAS tooling** — no input recording/playback, no frame-by-frame input tables, no BizHawk export. Speed control, frame stepping and rewind exist; TAS was explicitly deferred.
- **No game library / scraper / cover wall.** It is a player, not a front-end for a collection.
- **No generic shader chain.** Scanlines and per-system themes exist; RetroArch-style shaders do not.
- **N64 uses Angrylion software rendering only** — accurate, native-resolution output, no high-res upscaling.
- **Heavy-system edges**: PS2 rewind is off (46 MB per state) and 2P is untested; Dreamcast VMU is still not recognised by games; Xbox is verified with one demo; X68000 CD is not supported (floppy/HDD only).
- **Wii U / PS3 / Xbox 360 / PS Vita are experimental.** Wii U runs ~47 fps (720p synchronous readback is the bottleneck); PS3 has minor colour noise on the software-present path; Xbox 360 was verified through Chapter 1 cutscenes, not combat, and audio was not separately measured; PS Vita has a wall-texture flicker under investigation and save states are paused.
- **Save states need a writable ROM folder.** Read-only media can still play, but cannot save states.
- **GBA link cable and NDS local wireless are experiments, currently paused**, two-player TCP/LAN only, with no encryption or authentication. They are not internet netplay and are not part of the "playable" claim.
- **No automatic core/BIOS download.** Cores and BIOS are the user's responsibility; commercial ROMs, BIOS, firmware and keys are not distributed.
- **The core set is large.** The tested local set is 66 libretro DLLs (~755 MB); that is the price of offline, no-download play.
- **High-DPI**: per-monitor v2 is supported; changing Windows scaling may require restarting the app for perfect layout.
- **No code signing.** Windows SmartScreen may warn on first run; the project publishes SHA-256 hashes where available, and the source can be built locally.

## Roadmap

Ordered by benefit/risk, not by date:

1. Rewind for the remaining heavy systems (N64, PS2, GameCube, Wii) using background serialization.
2. Dreamcast VMU emulation that games actually detect.
3. X68000 CD support (SCSI IOCS + virtual CD, or the built-in controller).
4. More real-game acceptance: PS2 saves and 2P, Xbox titles, GameCube 4-player.
5. Stabilise Wii U / PS3 / Xbox 360 / PS Vita (PBO async readback, audio verification, longer runs).
6. Display work: VRR/high-refresh pacing, full-screen long runs, richer themes.
7. ROM modding workbench: pick tiles/sprites/text from the picture, preview and replace, temporary ROM with rollback, export.

## Documentation

The deep documentation is currently written in Chinese; the English README is the front door.

| Document | What is inside |
|---|---|
| [`README.zh-CN.md`](README.zh-CN.md) | Chinese overview of this README |
| [`MANUAL.zh-CN.md`](MANUAL.zh-CN.md) | Detailed Chinese usage manual (saves, rewind, audio, link mode, memory search) |
| [`项目介绍.md`](项目介绍.md) | Chinese project introduction, comparison with RetroArch/BizHawk, design rationale |
| [`HANDOFF.md`](HANDOFF.md) | Development log: every round, root cause, evidence, rollback path, known issues |
| [`handover/0-项目总目标.md`](handover/0-项目总目标.md) | Project goals and acceptance philosophy |
| [`handover/`](handover/) | Per-system handover documents with measured numbers |
| [`cores.manifest.json`](cores.manifest.json) | Core versions, licenses and SHA-256 |
| [`screenshots/`](screenshots/) | Acceptance screenshots and debug-mode captures |

## Feedback

- **Bugs, crashes, black screens, stutters, audio problems** → open an [Issue](https://github.com/TT-Emulator/TT-Emulator/issues/new/choose) (use the form).
- **Configuration, feel, compatibility notes, screenshots** → [Discussions](https://github.com/TT-Emulator/TT-Emulator/discussions).

A useful report contains five things (missing one usually makes reproduction impossible):

1. **Version** — the About dialog's version line and core name, or the exe size/mtime.
2. **System + core** — e.g. `NDS + melonDS DS 1.4.0-ttver1-20261128`.
3. **Game name / serial** — do **not** attach the ROM, BIOS, save file or 3DS sysdata.
4. **Symptom + steps** — at which second, which menu, single or dual window, link mode or not.
5. **Data** — lines such as `platform=...`, `av=WxH`, `fps=`, `clicks=` (diagnostic switches are in `HANDOFF.md`).

Issues already listed under [Known limitations](#known-limitations) do not need to be reported again. "It sounds like it crackles" is not data; `clicks/dropped` is.

## License and credits

- The **front-end source** in this repository is released under the **GNU General Public License v3.0** — see [`LICENSE`](LICENSE).
- **libretro cores** are third-party software and keep their own licenses (MPL-2.0, GPL-2.0/3.0, etc.). Versions, upstream sources and hashes are listed in [`cores.manifest.json`](cores.manifest.json); GPL cores remain under GPL when distributed with this program.
- **No ROMs, BIOS, firmware, keys or copyrighted system files** are included. Users must supply their own, legally.
- Thanks to the libretro project and to the authors of mGBA, melonDS, Azahar, PPSSPP, Mesen, Snes9x, Genesis Plus GX, Beetle PSX/Saturn/PCE, Mupen64Plus/ParaLLEl N64, Dolphin, Cemu, RPCS3, Xenia, xemu, Flycast, FBNeo, fMSX, PX68K, Vita3K and the other cores this program drives.
- TT Emulator is not affiliated with Nintendo, Sega, Sony, Microsoft, NEC, SNK or Sharp. All trademarks belong to their owners.
