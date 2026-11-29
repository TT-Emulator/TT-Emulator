# check-bios.ps1 - 校验 GB/GBC/SGB BIOS dump（CRC32）并可选安装到 cores\NINTENDO_GAME_BOY\bios\
# 用法:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-bios.ps1 -Path "C:\dump\gb_bios.bin"
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-bios.ps1 -Path "..." -Install
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [switch]$Install
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

Add-Type -TypeDefinition @"
public static class Crc32 {
    static uint[] table;
    static Crc32() {
        table = new uint[256];
        for (uint i = 0; i < 256; i++) {
            uint c = i;
            for (int k = 0; k < 8; k++) c = ((c & 1) != 0) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            table[i] = c;
        }
    }
    public static uint Compute(byte[] data) {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data) crc = table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return ~crc;
    }
}
"@

# mGBA src/gb/gb.c 里的 GBIsBIOS 白名单
$known = @{
    'C2F5CC97' = @{ Model = 'DMG0';      File = 'gb_bios.bin'  }
    '59C8598E' = @{ Model = 'DMG';       File = 'gb_bios.bin'  }
    'E6920754' = @{ Model = 'MGB';       File = 'gb_bios.bin'  }
    'EC8A83B9' = @{ Model = 'SGB';       File = 'sgb_bios.bin' }
    '53D0DD63' = @{ Model = 'SGB2';      File = 'sgb_bios.bin' }
    '41884E46' = @{ Model = 'CGB';       File = 'gbc_bios.bin' }
    'E8EF5318' = @{ Model = 'CGB0';      File = 'gbc_bios.bin' }
    'E95DC95D' = @{ Model = 'CGBE';      File = 'gbc_bios.bin' }
    'FFD6B0F1' = @{ Model = 'AGB';       File = 'gbc_bios.bin' }
    '570337EA' = @{ Model = 'AGB0';      File = 'gbc_bios.bin' }
}

if (-not (Test-Path -LiteralPath $Path)) { throw "文件不存在: $Path" }
$bytes = [System.IO.File]::ReadAllBytes($Path)
$crc = [Crc32]::Compute($bytes)
$hex = ('{0:X8}' -f $crc)

"file = $Path"
"size = $($bytes.Length) B"
"crc32 = $hex"

if (-not $known.ContainsKey($hex)) {
    "result = UNKNOWN (不是 mGBA 白名单里的 GB/GBC/SGB BIOS)"
    "说明: mGBA 只认官方 dump 的 CRC32；未知文件会被直接跳过。"
    exit 1
}

$info = $known[$hex]
"result = OK  model=$($info.Model)  ->  $($info.File)"
if ($Install) {
    $dst = Join-Path $root "cores\NINTENDO_GAME_BOY\bios\$($info.File)"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
    Copy-Item -LiteralPath $Path -Destination $dst -Force
    "installed = $dst"
}
exit 0
