# 下载 FC/SFC/MD/PS1 的核心到 cores\<机种全称>\core\；已存在且哈希匹配就跳过。
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$cores = Join-Path $root "cores"
$folderMap = @{
    "mesen" = "NINTENDO_ENTERTAINMENT_SYSTEM"
    "fceumm" = "NINTENDO_ENTERTAINMENT_SYSTEM"
    "snes9x" = "SUPER_NINTENDO_ENTERTAINMENT_SYSTEM"
    "genesis_plus_gx" = "SEGA_MEGA_DRIVE"
    "mednafen_pce" = "NEC_PC_ENGINE"
    "pcsx_rearmed" = "SONY_PLAYSTATION"
    "swanstation" = "SONY_PLAYSTATION"
    "mednafen_psx" = "SONY_PLAYSTATION"
}
$items = @(
    @{ Name = "mesen"; Sha = "58E3FD1D52CA73699BB6B289383789E1A539A04D2AD7B044F609C002A6BF2392" },
    @{ Name = "fceumm"; Sha = "A13B122918E059E55463B47F5C55180525DCB57E876B1E947716237BF9DAE47F" },
    @{ Name = "snes9x"; Sha = "20D4E67C083CE59BEE748533CC309700721943D1EDA83BEFBD073ED2988A3649" },
    @{ Name = "genesis_plus_gx"; Sha = "C5FD8839CF1FB109AD2A01FD5FD7AA6013650F02B0240D2F4C2DBBF1FEAA9C67" },
    @{ Name = "mednafen_pce"; Sha = "4C2DD8C9318DD38A8046C5C3DCFB7DA4AEEED1CF85AE8FEFCC58FA6E40DACAD9" },
    @{ Name = "pcsx_rearmed"; Sha = "8A444BB3BF4168C747AD1B1AADE1C92C47233DF610B3EEA3D6C4C10CB47D2CA7" },
    @{ Name = "swanstation"; Sha = "4901259FA5989214E93E553E53548AE79875FB370D4EAFEB4AE9EFCC298B533C" },
    @{ Name = "mednafen_psx"; Sha = "E7AF6624CB4DD57CC8A7CD15E03F0C862501B6C49D792D1E316A6C6398969FD1" }
)
$tmp = Join-Path $root "_scratch\core-download"
New-Item -ItemType Directory -Force $tmp | Out-Null
foreach ($it in $items) {
    $folder = $folderMap[$it.Name]
    if (!$folder) { $folder = "OTHER" }
    $dir = Join-Path $cores "$folder\core"
    New-Item -ItemType Directory -Force $dir | Out-Null
    $dll = Join-Path $dir ($it.Name + "_libretro.dll")
    if (Test-Path $dll) {
        $h = (Get-FileHash $dll -Algorithm SHA256).Hash
        if ($h -eq $it.Sha) { Write-Host "[ok] $($it.Name) 已存在"; continue }
    }
    $zip = Join-Path $tmp ($it.Name + ".zip")
    Write-Host "[dl] $($it.Name) ..."
    Invoke-WebRequest -Uri "https://buildbot.libretro.com/nightly/windows/x86_64/latest/$($it.Name)_libretro.dll.zip" -OutFile $zip
    Expand-Archive -Path $zip -DestinationPath $tmp -Force
    $src = Join-Path $tmp ($it.Name + "_libretro.dll")
    if (!(Test-Path $src)) { throw "压缩包中没有 $($it.Name)_libretro.dll" }
    $h = (Get-FileHash $src -Algorithm SHA256).Hash
    if ($h -ne $it.Sha) { Write-Warning "哈希不一致：$h（预期 $($it.Sha)）" }
    Copy-Item $src $dll -Force
    Write-Host "[ok] $dll"
}
Write-Host "完成。重启 RetroTool 后，设置/按键盘页会出现对应机种。"
