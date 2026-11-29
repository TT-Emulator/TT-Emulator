param(
  [switch]$WhatIf
)
$ErrorActionPreference = 'Stop'
$root = 'C:\Users\wxj85\Desktop\RetroTool'
$ts = Get-Date -Format 'yyyyMMdd_HHmmss'
$backup = Join-Path $root "notes\backups\storage-$ts"
New-Item -ItemType Directory -Force -Path $backup | Out-Null
$log = Join-Path $backup 'migrate.log'
function Log($s) { $line = "[{0}] {1}" -f (Get-Date -Format 'HH:mm:ss'), $s; Write-Host $line; Add-Content -Path $log -Value $line -Encoding UTF8 }
function MoveTo($src, $dst) {
  if (!(Test-Path -LiteralPath $src)) { return }
  $dir = Split-Path -Parent $dst
  New-Item -ItemType Directory -Force -Path $dir | Out-Null
  if (Test-Path -LiteralPath $dst) {
    $b = Join-Path $backup ('conflict-' + [IO.Path]::GetFileName($dst) + '-' + [guid]::NewGuid().ToString('N').Substring(0,6))
    Copy-Item -LiteralPath $dst -Destination $b -Force -Recurse
    Log "冲突备份: $dst -> $b"
  }
  if ($WhatIf) { Log "WOULD MOVE $src -> $dst"; return }
  Move-Item -LiteralPath $src -Destination $dst -Force
  Log "MOVE $src -> $dst"
}
# 小体积先整体备份（不含 Cache）
foreach ($d in @('saves\Native', 'saves\MemoryCards', 'system')) {
  $src = Join-Path $root $d
  if (Test-Path -LiteralPath $src) {
    $b = Join-Path $backup ($d -replace '\\', '_')
    Copy-Item -LiteralPath $src -Destination $b -Recurse -Force
    Log "备份 $src -> $b"
  }
}

$cores = Join-Path $root 'cores'
$coreMap = [ordered]@{
  'NINTENDO_GAME_BOY' = @('mgba')
  'NINTENDO_GAME_BOY_ADVANCE' = @('mgba')
  'NINTENDO_DS' = @('melonDS', 'melonds', 'melondsds')
  'NINTENDO_3DS' = @('azahar', 'citra', 'panda3ds')
  'NINTENDO_ENTERTAINMENT_SYSTEM' = @('mesen', 'fceumm', 'nestopia', 'quicknes')
  'SUPER_NINTENDO_ENTERTAINMENT_SYSTEM' = @('snes9x', 'bsnes')
  'SEGA_MEGA_DRIVE' = @('genesis_plus_gx', 'picodrive')
  'NEC_PC_ENGINE' = @('mednafen_pce', 'beetle_pce')
  'SONY_PLAYSTATION' = @('pcsx_rearmed', 'mednafen_psx', 'mednafen_psx_hw', 'swanstation')
  'SONY_PLAYSTATION_PORTABLE' = @('ppsspp')
  'SEGA_SATURN' = @('mednafen_saturn', 'saturn', 'yabause', 'kronos')
}
if (Test-Path -LiteralPath $cores) {
  foreach ($f in (Get-ChildItem -LiteralPath $cores -File -Filter '*.dll')) {
    $base = [IO.Path]::GetFileNameWithoutExtension($f.Name)
    $folder = $null
    foreach ($k in $coreMap.Keys) {
      foreach ($m in $coreMap[$k]) {
        if ($base -like "$m*") { $folder = $k; break }
      }
      if ($folder) { break }
    }
    if (!$folder) { $folder = 'OTHER'; Log "未识别核心，放 OTHER: $($f.Name)" }
    MoveTo $f.FullName (Join-Path $cores "$folder\core\$($f.Name)")
  }
  # mgba 同时服务 GBA：复制一份到 GBA core（如果只有 GB 目录有）
  $mgba = Get-ChildItem -LiteralPath (Join-Path $cores 'NINTENDO_GAME_BOY\core') -Filter 'mgba*.dll' -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($mgba) {
    $gbaDir = Join-Path $cores 'NINTENDO_GAME_BOY_ADVANCE\core'
    New-Item -ItemType Directory -Force -Path $gbaDir | Out-Null
    $dst = Join-Path $gbaDir $mgba.Name
    if (!(Test-Path -LiteralPath $dst)) { if (!$WhatIf) { Copy-Item -LiteralPath $mgba.FullName -Destination $dst -Force }; Log "COPY mgba -> GBA core" }
  }
}

# BIOS
$sys = Join-Path $root 'system'
$biosMap = [ordered]@{
  'gb_bios.bin' = 'NINTENDO_GAME_BOY'; 'gbc_bios.bin' = 'NINTENDO_GAME_BOY'; 'sgb_bios.bin' = 'NINTENDO_GAME_BOY'
  'gba_bios.bin' = 'NINTENDO_GAME_BOY_ADVANCE'
  'bios7.bin' = 'NINTENDO_DS'; 'bios9.bin' = 'NINTENDO_DS'; 'firmware.bin' = 'NINTENDO_DS'
  'disksys.rom' = 'NINTENDO_ENTERTAINMENT_SYSTEM'
  'syscard3.pce' = 'NEC_PC_ENGINE'
  'scph5500.bin' = 'SONY_PLAYSTATION'; 'scph5501.bin' = 'SONY_PLAYSTATION'; 'scph5502.bin' = 'SONY_PLAYSTATION'; 'psxonpsp660.bin' = 'SONY_PLAYSTATION'
  'sega_101.bin' = 'SEGA_SATURN'; 'mpr-17933.bin' = 'SEGA_SATURN'
}
if (Test-Path -LiteralPath $sys) {
  foreach ($f in (Get-ChildItem -LiteralPath $sys -File)) {
    $folder = $biosMap[$f.Name]
    if (!$folder) { Log "未映射 BIOS，保留: $($f.Name)"; continue }
    MoveTo $f.FullName (Join-Path $cores "$folder\bios\$($f.Name)")
  }
  if (Test-Path -LiteralPath (Join-Path $sys '3ds')) { MoveTo (Join-Path $sys '3ds') (Join-Path $cores 'NINTENDO_3DS\bios\3ds') }
  if (Test-Path -LiteralPath (Join-Path $sys 'PPSSPP')) { MoveTo (Join-Path $sys 'PPSSPP') (Join-Path $cores 'SONY_PLAYSTATION_PORTABLE\bios\PPSSPP') }
}

# 存档
$saves = Join-Path $root 'saves'
function MoveGameSaves($legacyPlatform, $targetPlatform, $defaultName) {
  $src = Join-Path $saves "Native\$legacyPlatform"
  if (!(Test-Path -LiteralPath $src)) { return }
  foreach ($g in (Get-ChildItem -LiteralPath $src -Directory)) {
    $dstDir = Join-Path $saves (Join-Path $targetPlatform $g.Name)
    New-Item -ItemType Directory -Force -Path $dstDir | Out-Null
    foreach ($f in (Get-ChildItem -LiteralPath $g.FullName -File)) {
      $name = $f.Name
      if ($defaultName -and ($name -like '*.sav' -or $name -like '*.srm')) { $name = $defaultName }
      elseif ($defaultName -and ($name -like '*.rtc')) { $name = 'save1.rtc' }
      MoveTo $f.FullName (Join-Path $dstDir $name)
    }
    foreach ($sub in (Get-ChildItem -LiteralPath $g.FullName -Directory)) { MoveTo $sub.FullName (Join-Path $dstDir $sub.Name) }
  }
}
MoveGameSaves 'GB' 'NINTENDO_GAME_BOY' 'save1.sav'
MoveGameSaves 'GBC' 'NINTENDO_GAME_BOY_COLOR' 'save1.sav'
MoveGameSaves 'GBA' 'NINTENDO_GAME_BOY_ADVANCE' 'save1.sav'
MoveGameSaves 'FC' 'NINTENDO_ENTERTAINMENT_SYSTEM' 'save1.sav'
MoveGameSaves 'SFC' 'SUPER_NINTENDO_ENTERTAINMENT_SYSTEM' 'save1.sav'
MoveGameSaves 'MD' 'SEGA_MEGA_DRIVE' 'save1.sav'
MoveGameSaves 'PCE' 'NEC_PC_ENGINE' 'save1.sav'
MoveGameSaves 'NDS' 'NINTENDO_DS' ''   # 保留 core 的 <ROM>.sav 名

# 3DS 旧 per-game Azahar -> 共享 user\Azahar（按 Title ID 合并，冲突保留较新）
$native3 = Join-Path $saves 'Native\3DS'
$dst3 = Join-Path $saves 'NINTENDO_3DS\user\Azahar'
if (Test-Path -LiteralPath $native3) {
  foreach ($az in (Get-ChildItem -LiteralPath $native3 -Directory -Recurse -Filter 'Azahar' -ErrorAction SilentlyContinue)) {
    foreach ($sub in @('nand', 'sdmc', 'sysdata', 'cheats', 'shaders')) {
      $s = Join-Path $az.FullName $sub
      if (!(Test-Path -LiteralPath $s)) { continue }
      $d = Join-Path $dst3 $sub
      foreach ($f in (Get-ChildItem -LiteralPath $s -File -Recurse)) {
        $rel = $f.FullName.Substring($s.Length).TrimStart('\')
        $to = Join-Path $d $rel
        if (Test-Path -LiteralPath $to) {
          $old = Get-Item -LiteralPath $to
          if ($f.LastWriteTime -gt $old.LastWriteTime) { Copy-Item -LiteralPath $f.FullName -Destination $to -Force }
        } else {
          New-Item -ItemType Directory -Force -Path (Split-Path -Parent $to) | Out-Null
          Copy-Item -LiteralPath $f.FullName -Destination $to -Force
        }
      }
    }
    Log "3DS 合并: $($az.FullName)"
  }
}

# PSP 旧 per-game PSP -> memorystick1
$nativePsp = Join-Path $saves 'Native\PSP'
$dstPsp = Join-Path $saves 'SONY_PLAYSTATION_PORTABLE\memorystick1'
if (Test-Path -LiteralPath $nativePsp) {
  foreach ($g in (Get-ChildItem -LiteralPath $nativePsp -Directory)) {
    $psp = Join-Path $g.FullName 'PSP'
    if (!(Test-Path -LiteralPath $psp)) { continue }
    foreach ($f in (Get-ChildItem -LiteralPath $psp -File -Recurse)) {
      $rel = $f.FullName.Substring($psp.Length).TrimStart('\')
      $to = Join-Path $dstPsp "PSP\$rel"
      if (!(Test-Path -LiteralPath $to)) {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $to) | Out-Null
        Copy-Item -LiteralPath $f.FullName -Destination $to -Force
      }
    }
    Log "PSP 合并: $($psp)"
  }
}

# 单卡：PS
$oldCard = Join-Path $saves 'MemoryCards\PS\ps-card1.mcd'
if (Test-Path -LiteralPath $oldCard) { MoveTo $oldCard (Join-Path $saves 'SONY_PLAYSTATION\memorycard1.mcd') }

# SS / PCE-CD：选最新一份作为卡（其余留备份）
function MergeCard($legacyPlatform, $cardPath, $size) {
  $src = Join-Path $saves "Native\$legacyPlatform"
  if (!(Test-Path -LiteralPath $src)) { return }
  $files = Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.sav' | Sort-Object LastWriteTime -Descending
  if ($files.Count -eq 0) { return }
  $new = [IO.Path]::Combine($saves, $cardPath)
  New-Item -ItemType Directory -Force -Path (Split-Path -Parent $new) | Out-Null
  if (!(Test-Path -LiteralPath $new)) {
    if ($files[0].Length -eq $size) { if (!$WhatIf) { Copy-Item -LiteralPath $files[0].FullName -Destination $new -Force }; Log "卡: $($files[0].FullName) -> $new" }
    else { Log "卡尺寸不符，跳过: $($files[0].FullName) $($files[0].Length)" }
  }
  for ($i = 1; $i -lt $files.Count; $i++) {
    $b = Join-Path $backup ('card-' + $legacyPlatform + '-' + $files[$i].Directory.Name + '.sav')
    if (!$WhatIf) { Copy-Item -LiteralPath $files[$i].FullName -Destination $b -Force }
    Log "备用卡备份: $($files[$i].FullName) -> $b"
  }
}
MergeCard 'SS' 'SEGA_SATURN\memorycard1.sav' 32768
MergeCard 'PCE-CD' 'NEC_PC_ENGINE_CD\memorycard1.sav' 2048

# PS 旧 per-game .sav 全部备份（PCSX 同步副本，卡是准）
$psOld = Join-Path $saves 'Native\PS'
if (Test-Path -LiteralPath $psOld) {
  Copy-Item -LiteralPath $psOld -Destination (Join-Path $backup 'ps-native-sav') -Recurse -Force
  Log "PS 旧 per-game .sav 已备份到 $backup\ps-native-sav"
  # 旧 PCSX per-game .sav 是整张卡的快照：把非空且数据最多的一份还原成新卡
  $card = Join-Path $saves 'SONY_PLAYSTATION\memorycard1.mcd'
  $cardNz = 0
  if (Test-Path -LiteralPath $card) { $tmp = [IO.File]::ReadAllBytes($card); foreach ($x in $tmp) { if ($x -ne 0) { $cardNz++ } } }
  if ($cardNz -eq 0) {
    $best = $null; $bestNz = 0
    foreach ($f in (Get-ChildItem -LiteralPath (Join-Path $backup 'ps-native-sav') -Recurse -File -Filter '*.sav' -ErrorAction SilentlyContinue)) {
      $a = [IO.File]::ReadAllBytes($f.FullName); $nz = 0; foreach ($x in $a) { if ($x -ne 0) { $nz++ } }
      if ($nz -gt $bestNz) { $bestNz = $nz; $best = $f }
    }
    if ($best) { if (!$WhatIf) { Copy-Item -LiteralPath $best.FullName -Destination $card -Force }; Log "PS 卡从 $($best.FullName) 还原（非零 $bestNz 字节）" }
  }
}

Log "完成。备份目录: $backup"
