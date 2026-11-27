$ErrorActionPreference = 'Stop'

# 需要 Roslyn 的 csc（源码里有 C# 6 字符串插值，旧 .NET 4.0 的 csc 编译不过）。
function Find-Roslyn {
    if ($env:VS_CSC -and (Test-Path $env:VS_CSC)) { return $env:VS_CSC }

    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $found = & $vswhere -latest -products * -find 'MSBuild\**\Bin\Roslyn\csc.exe' 2>$null
        if ($found) { return ($found | Select-Object -First 1) }
    }

    $roots = @($env:ProgramFiles, ${env:ProgramFiles(x86)}) | Where-Object { $_ }
    $editions = @('BuildTools', 'Community', 'Professional', 'Enterprise')
    foreach ($root in $roots) {
        foreach ($edition in $editions) {
            foreach ($year in @('2022', '2019')) {
                $p = Join-Path $root "Microsoft Visual Studio\$year\$edition\MSBuild\Current\Bin\Roslyn\csc.exe"
                if (Test-Path $p) { return $p }
            }
        }
    }

    return $null
}

$csc = Find-Roslyn
if (-not $csc) {
    throw "找不到 Roslyn csc。请安装 Visual Studio Build Tools（勾选 .NET 桌面开发），或设置环境变量 VS_CSC 指向 csc.exe。"
}

$root = $PSScriptRoot
$out = Join-Path $root 'RetroTool.exe'
$manifest = Join-Path $root 'app.manifest'
$icon = Join-Path $root 'app.ico'
$src = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }

& $csc /nologo /target:winexe /platform:x64 /langversion:latest /codepage:65001 /win32manifest:$manifest `
    /win32icon:$icon /resource:$icon,RetroTool.app.ico /out:$out `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll $src

if ($LASTEXITCODE -ne 0) { throw "编译失败" }
Write-Output "built: $out"
