# Region-variant matcher: for each ROM zip, find the FBNeo DAT romset whose own
# ROM CRCs best match the archive contents (coverage). This is the offline
# prototype of "content-based universal identification" (partial CRC matching).
#   powershell -File tools\arcade-region-match.ps1 [-Roms <roms root>] [-Dat <dat>] [-Report <tsv>]
param(
    [string]$Roms = 'C:\Users\wxj85\Desktop\RetroTool\TestRoms\ARCADE\roms',
    [string]$Dat = 'C:\Users\wxj85\Desktop\RetroTool\notes\_dl\fbneo-arcade-jsdelivr.dat',
    [string]$Report = 'C:\Users\wxj85\Desktop\RetroTool\notes\reports\arcade-region-match-20261213.tsv'
)
$ErrorActionPreference = 'Stop'
$seven = 'C:\Users\wxj85\Desktop\RetroTool\tools\bin\7za.exe'

# --- parse DAT: own ROMs (skip merge=), per set CRC list + largest ROM ---
$text = [System.IO.File]::ReadAllText($Dat)
$games = [regex]::Matches($text, '<game\s+([^>]*)>(.*?)</game>', [System.Text.RegularExpressions.RegexOptions]::Singleline)
$setCrcs = @{}      # name -> HashSet[uint]
$setMax = @{}       # name -> @{Crc;Size}
$byMax = @{}        # maxcrc -> List[name]
foreach ($g in $games) {
    $name = ([regex]::Match($g.Groups[1].Value, 'name="([^"]+)"')).Groups[1].Value
    if (-not $name) { continue }
    $hs = @{}
    $maxCrc = [uint32]0; $maxSize = -1
    foreach ($r in [regex]::Matches($g.Groups[2].Value, '<rom\s+([^>]*)/?>')) {
        $ra = $r.Groups[1].Value
        if ($ra -match 'merge=') { continue }
        $rc = ([regex]::Match($ra, 'crc="([^"]+)"')).Groups[1].Value
        if (-not $rc) { continue }
        $sz = 0
        [void][int64]::TryParse(([regex]::Match($ra, 'size="([^"]+)"')).Groups[1].Value, [ref]$sz)
        $c = [Convert]::ToUInt32($rc, 16)
        $hs[$c] = $true
        if ($sz -gt $maxSize) { $maxSize = $sz; $maxCrc = $c }
    }
    if ($hs.Count -gt 0) {
        $setCrcs[$name] = $hs
        if (-not $byMax.ContainsKey($maxCrc)) { $byMax[$maxCrc] = New-Object System.Collections.Generic.List[string] }
        $byMax[$maxCrc].Add($name)
    }
}
Write-Host ("sets=" + $setCrcs.Count)

function Get-ZipCrcs($zip) {
    $out = & $seven l -slt $zip 2>$null
    $list = New-Object System.Collections.Generic.List[object]
    $size = -1; $crc = $null
    foreach ($raw in $out) {
        $line = $raw.TrimEnd("`r")
        if ($line.StartsWith('Size = ')) { $size = 0; [void][int64]::TryParse($line.Substring(7).Trim(), [ref]$size); continue }
        if ($line.StartsWith('CRC = ')) { $c = $line.Substring(6).Trim(); if ($c.Length -eq 8) { $crc = $c }; continue }
        if ($line.StartsWith('Path = ') -and $crc) { $list.Add([pscustomobject]@{Crc=[Convert]::ToUInt32($crc,16); Size=$size}); $crc=$null; $size=-1 }
    }
    if ($crc) { $list.Add([pscustomobject]@{Crc=[Convert]::ToUInt32($crc,16); Size=$size}) }
    return $list
}

$rows = New-Object System.Collections.Generic.List[string]
$rows.Add("board`trom`tbest`tcoverage`tbestCount`ttotalInZip`tsameName")
foreach ($board in @('NeoGeo','Cps1','Cps2')) {
    $dir = Join-Path $Roms $board
    if (-not (Test-Path $dir)) { continue }
    foreach ($zip in (Get-ChildItem $dir -Filter *.zip)) {
        $files = Get-ZipCrcs $zip.FullName
        if ($files.Count -eq 0) { continue }
        $anchor = ($files | Sort-Object Size -Descending | Select-Object -First 1).Crc
        $cands = @()
        foreach ($n in @($byMax[$anchor])) { if ($n) { $cands += $n } }
        if ($cands.Count -eq 0) {
            # fall back to any set containing the anchor CRC
            foreach ($k in $setCrcs.Keys) { if ($setCrcs[$k].Contains($anchor)) { $cands += $k } }
        }
        $zipSet = @{}
        foreach ($f in $files) { $zipSet[$f.Crc] = $true }
        $best = $null; $bestCov = 0.0; $bestCount = 0
        foreach ($c in $cands) {
            $hs = $setCrcs[$c]
            if (-not $hs) { continue }
            $hit = 0
            foreach ($x in $hs.Keys) { if ($zipSet.ContainsKey($x)) { $hit++ } }
            $cov = $hit / [double]$hs.Count
            if ($cov -gt $bestCov -or ($cov -eq $bestCov -and $hit -gt $bestCount)) { $best = $c; $bestCov = $cov; $bestCount = $hit }
        }
        if (-not $best) { continue }
        $rows.Add(("{0}`t{1}`t{2}`t{3:F3}`t{4}`t{5}`t{6}" -f $board,$zip.BaseName,$best,$bestCov,$bestCount,$zipSet.Count,($best -eq $zip.BaseName)))
        Write-Host ("{0,-8} {1,-12} best={2} cov={3:F3}" -f $board,$zip.BaseName,$best,$bestCov)
    }
}
[System.IO.File]::WriteAllText($Report, (($rows -join "`r`n") + "`r`n"), (New-Object System.Text.UTF8Encoding($false)))
Write-Host ("report=" + $Report)
