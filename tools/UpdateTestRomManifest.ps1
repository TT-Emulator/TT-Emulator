# Regenerate TestRoms\manifest.tsv: keep original_path/used_for/note for existing files, add new files and recompute SHA-256.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root "TestRoms"
$manifest = Join-Path $dir "manifest.tsv"
if (!(Test-Path $dir)) { throw "TestRoms directory not found: $dir" }

$old = @{}
if (Test-Path $manifest) {
    Import-Csv $manifest -Delimiter "`t" | ForEach-Object { $old[$_.file] = $_ }
}

$lines = @("file`tsize`tsha256`toriginal_path`tused_for`tnote")
Get-ChildItem $dir -Recurse -File | Where-Object { $_.Name -ne "README.md" -and $_.Name -ne "manifest.tsv" } |
    Sort-Object FullName | ForEach-Object {
        $rel = $_.FullName.Substring($dir.Length + 1)
        $h = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
        $o = $old[$rel]
        $orig = if ($o) { $o.original_path } else { "" }
        $used = if ($o) { $o.used_for } else { "TODO: fill usage" }
        $note = if ($o) { $o.note } else { "TODO: fill game/version" }
        $lines += "$rel`t$($_.Length)`t$h`t$orig`t$used`t$note"
    }
$lines -join "`r`n" | Set-Content $manifest -Encoding UTF8
Write-Host "wrote $manifest ($($lines.Count - 1) ROMs)"
