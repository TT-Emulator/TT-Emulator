# Arcade ROM acceptance helper: launch -> wait -> press coin/start/buttons -> before/after shots -> close.
#   powershell -File tools\arcade-accept.ps1 -Rom <rom.zip> [-Keys coin,start,u] [-Wait 4] [-After 2]
# No topmost, no resize; screenshots via PrintWindow(PW_RENDERFULLCONTENT), does not need foreground focus.
# Output: _scratch\arcade-accept\<tag>\before.png / after.png / report.txt
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Tag = '',
    [int]$Wait = 4,
    [int]$After = 2,
    [string]$Keys = 'coin,start',
    [switch]$KeepOpen
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path $Rom)) { throw "ROM not found: $Rom" }
if (-not $Tag) { $Tag = [System.IO.Path]::GetFileNameWithoutExtension($Rom) + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss') }
$outDir = Join-Path $root ('_scratch\arcade-accept\' + $Tag)
New-Item -ItemType Directory -Force $outDir | Out-Null

$cs = @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class ArcWin {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public static bool Shot(IntPtr h, string path) {
        RECT r;
        if (!GetWindowRect(h, out r)) return false;
        int w = r.Right - r.Left, hh = r.Bottom - r.Top;
        if (w <= 0 || hh <= 0) return false;
        using (Bitmap bmp = new Bitmap(w, hh))
        using (Graphics g = Graphics.FromImage(bmp)) {
            IntPtr hdc = g.GetHdc();
            bool ok = PrintWindow(h, hdc, 2);
            g.ReleaseHdc(hdc);
            if (!ok) { g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(w, hh)); }
            bmp.Save(path, ImageFormat.Png);
        }
        return true;
    }
}
"@
Add-Type -TypeDefinition $cs -ReferencedAssemblies System.Drawing
try { [void][ArcWin]::SetProcessDPIAware() } catch { }

$vk = @{
    'coin' = 0xA1; 'start' = 0x0D; 'enter' = 0x0D; 'up' = 0x26; 'down' = 0x28; 'left' = 0x25; 'right' = 0x27
    '1' = 0x55; '2' = 0x49; '3' = 0x4F; '4' = 0x50; '5' = 0x4A; '6' = 0x4B; '7' = 0x4C; '8' = 0xBA
    'u' = 0x55; 'i' = 0x49; 'o' = 0x4F; 'p' = 0x50; 'j' = 0x4A; 'k' = 0x4B; 'l' = 0x4C
}

$report = New-Object System.Collections.Generic.List[string]
$report.Add("rom=$Rom")
$report.Add("tag=$Tag")
$report.Add("keys=$Keys")
$proc = Start-Process -FilePath (Join-Path $root 'RetroTool.exe') -ArgumentList ('"' + $Rom + '"') -PassThru
try {
    Start-Sleep -Seconds $Wait
    $proc.Refresh()
    $hw = $proc.MainWindowHandle
    if ($hw -eq [IntPtr]::Zero) { throw 'main window not created (startup failed?)' }
    $beforeShot = Join-Path $outDir 'before.png'
    $okBefore = [ArcWin]::Shot($hw, $beforeShot)
    $report.Add("before=$beforeShot ok=$okBefore")

    foreach ($name in ($Keys -split ',')) {
        $k = $name.Trim().ToLowerInvariant()
        if (-not $vk.ContainsKey($k)) { $report.Add("skip key $k (unknown)"); continue }
        $code = $vk[$k]
        $down = [IntPtr](1 -bor ($code -shl 16)); $upv = [IntPtr](0xC0000001 -bor ($code -shl 16))
        [void][ArcWin]::PostMessage($hw, 0x0100, [IntPtr]$code, $down)
        Start-Sleep -Milliseconds 120
        [void][ArcWin]::PostMessage($hw, 0x0101, [IntPtr]$code, $upv)
        Start-Sleep -Milliseconds 250
        $report.Add("pressed $k")
    }

    Start-Sleep -Seconds $After
    $afterShot = Join-Path $outDir 'after.png'
    $okAfter = [ArcWin]::Shot($hw, $afterShot)
    $report.Add("after=$afterShot ok=$okAfter")
}
finally {
    if (-not $KeepOpen) {
        $proc.Refresh()
        if (-not $proc.HasExited) { [void]$proc.CloseMainWindow() }
        Start-Sleep -Milliseconds 1500
        $proc.Refresh()
        if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    }
    $report.Add('exit=' + $proc.ExitCode)
    $reportPath = Join-Path $outDir 'report.txt'
    $report | Set-Content -LiteralPath $reportPath -Encoding UTF8
    Write-Host ($report -join "`r`n")
    Write-Host "report=$reportPath"
}
