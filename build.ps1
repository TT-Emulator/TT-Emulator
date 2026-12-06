$ErrorActionPreference = 'Stop'

$roslyn = 'C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
$legacy = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
# MainForm 由反编译恢复，含 C# 6 字符串插值，必须用 Roslyn 编译
$csc = if (Test-Path $roslyn) { $roslyn } else { $legacy }
if (-not (Test-Path $csc)) { throw "找不到 C# 编译器: $csc" }

$root = $PSScriptRoot
$out = Join-Path $root 'RetroTool.exe'
$manifest = Join-Path $root 'app.manifest'
$icon = Join-Path $root 'assets\icons\app.ico'
$src = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }

# 所有引用都用绝对路径：脚本被从任意工作目录调用都能编译
$refs = @(
    '/r:System.Windows.Forms.dll'
    '/r:System.Drawing.dll'
    '/r:System.IO.Compression.dll'
    ('/r:' + (Join-Path $root 'NAudio.dll'))
    ('/r:' + (Join-Path $root 'Concentus.dll'))
    ('/r:' + (Join-Path $root 'System.Memory.dll'))
    ('/r:' + (Join-Path $root 'System.Buffers.dll'))
    ('/r:' + (Join-Path $root 'System.Numerics.Vectors.dll'))
    ('/r:' + (Join-Path $root 'System.Runtime.CompilerServices.Unsafe.dll'))
)

$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:x64', '/langversion:latest', '/unsafe', '/codepage:65001'
    "/win32manifest:$manifest"
    "/win32icon:$icon"
    "/resource:$icon,RetroTool.app.ico"
    "/out:$out"
) + $refs + $src

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "编译失败" }
$cfg = Join-Path $root 'tools\bin\PadSpeakerTest.exe.config'
if ((Test-Path $cfg) -and -not (Test-Path "$out.config")) { Copy-Item $cfg "$out.config" -Force -ErrorAction SilentlyContinue }
Write-Output "built: $out"
