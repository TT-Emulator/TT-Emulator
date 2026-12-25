# Inject CPS2 .key files (20 bytes) into the user's CPS2 zips, using the key
# table in keys.txt and the FBNeo DAT to map key CRC -> romset/key filename.
# Originals are backed up to <Backup>\ before modification.
#   powershell -File tools\inject-cps2-keys.ps1 [-Roms <Cps2 dir>] [-Keys <keys.txt>] [-Dat <dat>] [-Backup <dir>]
param(
    [string]$Roms = 'C:\Users\wxj85\Desktop\RetroTool\TestRoms\ARCADE\roms\Cps2',
    [string]$Keys = 'C:\Users\wxj85\Downloads\keys.txt',
    [string]$Dat = 'C:\Users\wxj85\Desktop\RetroTool\notes\_dl\fbneo-arcade-jsdelivr.dat',
    [string]$Backup = 'C:\Users\wxj85\Desktop\RetroTool\TestRoms\ARCADE\roms\_backup_keys'
)
$ErrorActionPreference = 'Stop'
$seven = 'C:\Users\wxj85\Desktop\RetroTool\tools\bin\7za.exe'
New-Item -ItemType Directory -Force $Backup | Out-Null

# CRC32 helper
$code = @'
using System;
public static class Crc32K {
    static readonly uint[] T = Build();
    static uint[] Build(){ var t=new uint[256]; for(uint i=0;i<256;i++){uint c=i;for(int k=0;k<8;k++)c=(c&1)!=0?(0xEDB88320u^(c>>1)):(c>>1);t[i]=c;}return t;}
    public static uint Compute(byte[] d){uint c=0xFFFFFFFFu;foreach(var b in d)c=(c>>8)^T[(c^b)&0xFF];return c^0xFFFFFFFFu;}
}
'@
Add-Type -TypeDefinition $code

# Parse DAT: set -> list of {Name, Crc}
$text = [System.IO.File]::ReadAllText($Dat)
$games = [regex]::Matches($text, '<game\s+([^>]*)>(.*?)</game>', [System.Text.RegularExpressions.RegexOptions]::Singleline)
$sets = @{}
foreach ($g in $games) {
    $name = ([regex]::Match($g.Groups[1].Value, 'name="([^"]+)"')).Groups[1].Value
    if (-not $name) { continue }
    $list = @()
    foreach ($r in [regex]::Matches($g.Groups[2].Value, '<rom\s+([^>]*)/?>')) {
        $rn = ([regex]::Match($r.Groups[1].Value, 'name="([^"]+)"')).Groups[1].Value
        $rc = ([regex]::Match($r.Groups[1].Value, 'crc="([^"]+)"')).Groups[1].Value
        if ($rn -and $rc) { $list += [pscustomobject]@{ Name = $rn; Crc = $rc.ToUpper() } }
    }
    $sets[$name] = $list
}

# Parse keys.txt: crc -> bytes
$keyByCrc = @{}
foreach ($line in Get-Content $Keys) {
    $part = ($line -split '//')[0]
    $ms = [regex]::Matches($part, '0x([0-9A-Fa-f]{2})')
    if ($ms.Count -ne 20) { continue }
    $arr = New-Object byte[] 20
    for ($i = 0; $i -lt 20; $i++) { $arr[$i] = [Convert]::ToByte($ms[$i].Groups[1].Value, 16) }
    $crc = ('{0:X8}' -f [Crc32K]::Compute($arr))
    if (-not $keyByCrc.ContainsKey($crc)) { $keyByCrc[$crc] = $arr }
}
Write-Host ("key CRCs=" + $keyByCrc.Count)

$ok = 0; $skip = 0; $nokey = 0
foreach ($zip in Get-ChildItem $Roms -Filter *.zip) {
    $set = $zip.BaseName
    if (-not $sets.ContainsKey($set)) { Write-Host ("skip {0}: not in DAT" -f $set); $skip++; continue }
    $keyEntries = @($sets[$set] | Where-Object { $_.Name -match '\.key$' })
    if ($keyEntries.Count -eq 0) { Write-Host ("skip {0}: no key entry" -f $set); $skip++; continue }
    $e = $keyEntries[0]
    if (-not $keyByCrc.ContainsKey($e.Crc)) { Write-Host ("nokey {0}: need {1} {2}" -f $set, $e.Name, $e.Crc); $nokey++; continue }
    # already present?
    $listing = & $seven l -slt $zip.FullName 2>$null
    if ($listing -match ('Path = ' + [regex]::Escape($e.Name) + '\s*$')) { Write-Host ("have  {0}: {1}" -f $set, $e.Name); $skip++; continue }
    Copy-Item $zip.FullName (Join-Path $Backup $zip.Name) -Force
    $tmp = Join-Path $env:TEMP ('key_' + $e.Name)
    [System.IO.File]::WriteAllBytes($tmp, $keyByCrc[$e.Crc])
    Push-Location (Split-Path $tmp -Parent)
    & $seven a -tzip $zip.FullName (Split-Path $tmp -Leaf) | Out-Null
    Pop-Location
    Write-Host ("add   {0}: {1} (crc {2})" -f $set, $e.Name, $e.Crc)
    $ok++
}
Write-Host ("added={0} skipped={1} nokey={2}" -f $ok, $skip, $nokey)
