# 资产审计：核心 / BIOS 是否都在项目内、有没有外部链接或外部绝对路径
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File tools\AuditAssets.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$optionalBios = @('gb_bios.bin', 'gbc_bios.bin', 'sgb_bios.bin', 'disksys.rom')
$pendingBios = @('iplrom.dat', 'cgrom.dat')
$mirror = @{ 'x68000' = 'keropi'; 'dc' = 'dc'; 'xbox' = 'xemu'; 'ps2' = 'pcsx2\bios' }
$knownMd5 = @{
    'x68000/iplrom.dat' = '7fd4caabac1d9169e289f0f7bbf71d8e'
    'x68000/cgrom.dat' = 'cb0a5cfcf7247a7eab74bb2716260269'
}

$sl = [IO.File]::ReadAllText((Join-Path $root 'src\StorageLayout.cs'), [Text.Encoding]::UTF8)
$consts = @{}
foreach ($x in [regex]::Matches($sl, 'public const string (\w+) = "([^"]+)";')) { $consts[$x.Groups[1].Value] = $x.Groups[2].Value }
$folders = @{}
foreach ($x in [regex]::Matches($sl, 'case "([a-z0-9]+)": return (\w+);')) {
    $name = $x.Groups[2].Value
    if ($consts.ContainsKey($name)) { $folders[$x.Groups[1].Value] = $consts[$name] }
}

$cr = [IO.File]::ReadAllText((Join-Path $root 'src\CoreRegistry.cs'), [Text.Encoding]::UTF8)
$blocks = [regex]::Matches($cr, 'Add\(new CoreEntry\s*\{(?<body>.*?)\n\s*\}\);', 'Singleline')
$missingPrimary = 0; $missingAlt = 0
$missingRequiredBios = 0; $missingOptionalBios = 0; $missingPendingBios = 0
$rows = @()

foreach ($blk in $blocks) {
    $body = $blk.Groups['body'].Value
    $plat = [regex]::Match($body, 'PlatformId = "([^"]+)"').Groups[1].Value
    $coreNames = @()
    foreach ($m in [regex]::Matches($body, '"([a-z0-9_]+_libretro)"')) { $coreNames += $m.Groups[1].Value }
    $biosNames = @()
    foreach ($m in [regex]::Matches($body, 'FileName = "([^"]+)"')) { $biosNames += $m.Groups[1].Value }

    $folder = $folders[$plat]
    if (-not $folder) { $folder = "??$plat" }
    $cdir = Join-Path $root "cores\$folder\core"
    $bdir = Join-Path $root "cores\$folder\bios"

    $coreParts = @()
    $idx = 0
    foreach ($c in $coreNames) {
        $ok = Test-Path (Join-Path $cdir ($c + '.dll'))
        if (-not $ok) { if ($idx -eq 0) { $missingPrimary++ } else { $missingAlt++ } }
        if ($ok) { $coreParts += $c } else { $coreParts += ($c + '✗') }
        $idx++
    }

    $biosParts = @()
    foreach ($f in $biosNames) {
        $rootPath = Join-Path $bdir $f
        $mirrorPath = $null
        if ($mirror.ContainsKey($plat)) { $mirrorPath = Join-Path (Join-Path $bdir $mirror[$plat]) $f }
        $foundPath = $null
        if (Test-Path $rootPath) { $foundPath = $rootPath }
        elseif ($mirrorPath -and (Test-Path $mirrorPath)) { $foundPath = $mirrorPath }

        if (-not $foundPath) {
            if ($optionalBios -contains $f) { $missingOptionalBios++; $biosParts += ($f + '?') }
            elseif ($pendingBios -contains $f) { $missingPendingBios++; $biosParts += ($f + '…') }
            else { $missingRequiredBios++; $biosParts += ($f + '✗') }
        }
        else {
            $key = "$plat/$f"
            if ($knownMd5.ContainsKey($key)) {
                $md5 = (Get-FileHash $foundPath -Algorithm MD5).Hash.ToLowerInvariant()
                if ($md5 -eq $knownMd5[$key]) { $biosParts += $f }
                else { $biosParts += ($f + '(md5✗)') }
            }
            else { $biosParts += $f }
        }
    }

    $rows += [pscustomobject]@{
        Platform = $plat
        Folder = $folder
        Cores = ($coreParts -join ', ')
        Bios = ($biosParts -join ', ')
    }
}

"== 核心 / BIOS 清单（✗=必需缺失  ?=可选未装  …=待补  md5✗=文件不对）=="
foreach ($r in $rows) { "{0,-8} {1,-30} C[{2}] B[{3}]" -f $r.Platform, $r.Folder, $r.Cores, $r.Bios }
""
"主核心缺失=$missingPrimary  备用/别名缺失=$missingAlt  必需BIOS缺失=$missingRequiredBios  可选BIOS未装=$missingOptionalBios  待补BIOS=$missingPendingBios"
""

"== 项目内的链接 / 快捷方式 =="
$links = @(Get-ChildItem $root -Recurse -Force -ErrorAction SilentlyContinue | Where-Object { $_.LinkType -or $_.Extension -eq '.lnk' })
if ($links.Count -eq 0) { "无" }
$external = 0
foreach ($l in $links) {
    $targets = @($l.Target)
    $outside = @($targets | Where-Object { $_ -and -not $_.StartsWith($root, 'OrdinalIgnoreCase') })
    if ($outside.Count -gt 0) { $external++ }
    $flag = if ($outside.Count -gt 0) { '   <== 指向项目外！' } else { '   (项目内)' }
    "{0} -> {1}{2}" -f $l.FullName.Substring($root.Length + 1), ($targets -join ';'), $flag
}
""
"指向项目外的链接数=$external"
""

"== 源码/脚本中的外部绝对路径 =="
$hits = @(Get-ChildItem (Join-Path $root 'src'), (Join-Path $root 'tools'), (Join-Path $root 'build.ps1') -Recurse -Include *.cs, *.ps1 -ErrorAction SilentlyContinue |
    Select-String -Pattern '[A-Za-z]:\\\\' | Where-Object { $_.Line -notmatch [regex]::Escape($root) })
if ($hits.Count -eq 0) { "无" } else { foreach ($h in $hits) { "{0}:{1}: {2}" -f $h.Filename, $h.LineNumber, $h.Line.Trim() } }
""
"== 结论 =="
if ($missingPrimary -eq 0 -and $missingAlt -eq 0 -and $missingRequiredBios -eq 0 -and $external -eq 0 -and $hits.Count -eq 0) {
    "PASS：所有主核心/备用核心和必需 BIOS 都在项目内；没有外部链接或外部绝对路径。"
    if ($missingOptionalBios -gt 0 -or $missingPendingBios -gt 0) {
        "（可选 BIOS 未装 $missingOptionalBios 个、待补 $missingPendingBios 个，见上面 ? 与 …，不影响 PASS。）"
    }
} else {
    "ATTENTION：见上面 ✗ / md5✗ 与外链/外部路径统计。"
}
