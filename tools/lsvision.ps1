# lsvision - 屏幕识别（截图指纹）+ 截图，供联机测试脚本共用
# 用法：. "$root\tools\lsvision.ps1"; $v = New-LsVision -Root $root
# 设计目标：不靠固定 sleep 猜“游戏现在在哪一屏”，而是 30~50ms 轮询一次指纹。
param(
    [string]$Root = 'C:\Users\wxj85\Desktop\RetroTool'
)

$ErrorActionPreference = 'Stop'

$csVision = @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class LsVision {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    public static Bitmap Capture(IntPtr hwnd) {
        RECT r;
        if (!GetWindowRect(hwnd, out r)) return null;
        int w = r.Right - r.Left, hh = r.Bottom - r.Top;
        if (w <= 0 || hh <= 0) return null;
        Bitmap bmp = new Bitmap(w, hh);
        using (Graphics g = Graphics.FromImage(bmp)) {
            IntPtr hdc = g.GetHdc();
            bool ok = PrintWindow(hwnd, hdc, 2);
            g.ReleaseHdc(hdc);
            if (!ok) {
                try { g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(w, hh)); } catch { }
            }
        }
        return bmp;
    }

    // 指纹：把游戏区域切成 gw x gh 格，每格平均 RGB（0..255）
    public static int[] Fingerprint(Bitmap bmp, int gw, int gh) {
        int[] fp = new int[gw * gh * 3];
        if (bmp == null) return fp;
        // 去掉顶部标题栏/菜单栏（占窗口高度约 7%~10%）和左右极窄边
        int x0 = (int)(bmp.Width * 0.02), x1 = (int)(bmp.Width * 0.98);
        int y0 = (int)(bmp.Height * 0.10), y1 = (int)(bmp.Height * 0.99);
        int cw = Math.Max(1, (x1 - x0) / gw), ch = Math.Max(1, (y1 - y0) / gh);
        for (int gy = 0; gy < gh; ++gy) {
            for (int gx = 0; gx < gw; ++gx) {
                long sr = 0, sg = 0, sb = 0; int n = 0;
                int px0 = x0 + gx * cw, py0 = y0 + gy * ch;
                for (int y = py0; y < py0 + ch; y += 2) {
                    if (y >= bmp.Height) break;
                    for (int x = px0; x < px0 + cw; x += 2) {
                        if (x >= bmp.Width) break;
                        Color c = bmp.GetPixel(x, y);
                        sr += c.R; sg += c.G; sb += c.B; ++n;
                    }
                }
                int i = (gy * gw + gx) * 3;
                if (n > 0) { fp[i] = (int)(sr / n); fp[i + 1] = (int)(sg / n); fp[i + 2] = (int)(sb / n); }
            }
        }
        return fp;
    }

    // 指纹距离：每通道平均绝对差（0..255），越小越像
    public static double Diff(int[] a, int[] b) {
        if (a == null || b == null || a.Length != b.Length || a.Length == 0) return 999;
        long s = 0;
        for (int i = 0; i < a.Length; ++i) s += Math.Abs(a[i] - b[i]);
        return (double)s / a.Length;
    }

    public static double Brightness(int[] fp) {
        if (fp == null || fp.Length == 0) return 0;
        long s = 0;
        for (int i = 0; i < fp.Length; ++i) s += fp[i];
        return (double)s / fp.Length;
    }

    public static void Save(Bitmap bmp, string path) {
        if (bmp != null) bmp.Save(path, ImageFormat.Png);
    }
}
"@

if (-not ('LsVision' -as [type])) {
    if ($PSVersionTable.PSEdition -eq 'Desktop') {
        Add-Type -TypeDefinition $csVision -ReferencedAssemblies System.Drawing
    } else {
        Add-Type -TypeDefinition $csVision
    }
}
try { [void][LsVision]::SetProcessDPIAware() } catch { }

$script:LsRoot = $Root
$script:LsTplDir = Join-Path $Root 'tools\templates'
$script:LsGridW = 16
$script:LsGridH = 12

function Get-LsTplPath([string]$Game, [string]$State) {
    $d = Join-Path $script:LsTplDir $Game
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
    return (Join-Path $d "$State.json")
}

# 保存当前画面为该状态模板（同状态再存会覆盖）
function Save-LsTemplate([IntPtr]$Hwnd, [string]$Game, [string]$State) {
    $bmp = [LsVision]::Capture($Hwnd)
    if (-not $bmp) { throw "capture failed for template $Game/$State" }
    $fp = [LsVision]::Fingerprint($bmp, $script:LsGridW, $script:LsGridH)
    $bright = [LsVision]::Brightness($fp)
    $dir = Join-Path $script:LsTplDir $Game
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    $path = Join-Path $dir "$State.png"
    [LsVision]::Save($bmp, $path)
    $obj = [pscustomobject]@{ game = $Game; state = $State; gw = $script:LsGridW; gh = $script:LsGridH; brightness = [math]::Round($bright, 1); data = $fp }
    $obj | ConvertTo-Json -Compress | Set-Content (Get-LsTplPath $Game $State) -Encoding utf8
    $bmp.Dispose()
    return $path
}

function Get-LsTemplate([string]$Game, [string]$State) {
    $p = Get-LsTplPath $Game $State
    if (-not (Test-Path $p)) { return $null }
    $o = Get-Content $p -Raw | ConvertFrom-Json
    return [int[]]$o.data
}

function Get-LsFingerprint([IntPtr]$Hwnd) {
    $bmp = [LsVision]::Capture($Hwnd)
    if (-not $bmp) { return $null }
    $fp = [LsVision]::Fingerprint($bmp, $script:LsGridW, $script:LsGridH)
    $bmp.Dispose()
    return $fp
}

# 与已保存模板比对，返回 {state, dist, bright}；最像的那个
function Get-LsScreen([IntPtr]$Hwnd, [string]$Game) {
    $fp = Get-LsFingerprint $Hwnd
    if (-not $fp) { return $null }
    $dir = Join-Path $script:LsTplDir $Game
    $best = $null; $bestD = 999
    if (Test-Path $dir) {
        foreach ($f in (Get-ChildItem $dir -Filter '*.json')) {
            $o = Get-Content $f.FullName -Raw | ConvertFrom-Json
            $d = [LsVision]::Diff($fp, [int[]]$o.data)
            if ($d -lt $bestD) { $bestD = $d; $best = [System.IO.Path]::GetFileNameWithoutExtension($f.Name) }
        }
    }
    return [pscustomobject]@{ state = $best; dist = [math]::Round($bestD, 1); bright = [math]::Round([LsVision]::Brightness($fp), 1) }
}

# 等到画面变成指定状态（或超过超时）；间隔 150ms
function Wait-LsScreen([IntPtr]$Hwnd, [string]$Game, [string]$State, [int]$TimeoutMs = 6000, [double]$Threshold = 12) {
    $deadline = (Get-Date).AddMilliseconds($TimeoutMs)
    $last = $null
    while ((Get-Date) -lt $deadline) {
        $last = Get-LsScreen $Hwnd $Game
        if ($last -and $last.state -eq $State -and $last.dist -le $Threshold) { return $last }
        Start-Sleep -Milliseconds 150
    }
    return $last
}

# 等画面“不是”某状态（用于等动画/转场结束）；返回 $true 表示等到了
function Wait-LsScreenLeave([IntPtr]$Hwnd, [string]$Game, [string]$State, [int]$TimeoutMs = 8000, [double]$Threshold = 12) {
    $deadline = (Get-Date).AddMilliseconds($TimeoutMs)
    while ((Get-Date) -lt $deadline) {
        $cur = Get-LsScreen $Hwnd $Game
        if (-not ($cur -and $cur.state -eq $State -and $cur.dist -le $Threshold)) { return $true }
        Start-Sleep -Milliseconds 150
    }
    return $false
}

function Save-LsShot([IntPtr]$Hwnd, [string]$Path) {
    $bmp = [LsVision]::Capture($Hwnd)
    if (-not $bmp) { return $false }
    [LsVision]::Save($bmp, $Path)
    $bmp.Dispose()
    return $true
}

# 同时给多个窗口发键（WM_KEYDOWN/UP），不抢焦点
function Send-LsKey([IntPtr[]]$Hwnds, [string]$Key, [int]$HoldMs = 80) {
    $vk = @{ enter = 0x0D; escape = 0x1B; space = 0x20; back = 0x08
        g = 0x47; j = 0x4A; h = 0x48; k = 0x4B; l = 0x4C; f = 0x46
        w = 0x57; s = 0x53; a = 0x41; d = 0x44; x = 0x58; z = 0x5A }
    $name = $Key.ToLowerInvariant()
    if (-not $vk.ContainsKey($name)) { throw "unknown key $Key" }
    $code = $vk[$name]
    $down = [IntPtr](1 -bor ($code -shl 16))
    $up = [IntPtr](0xC0000001 -bor ($code -shl 16))
    foreach ($h in $Hwnds) { if ($h -ne [IntPtr]::Zero) { [void][LsVision]::PostMessage($h, 0x0100, [IntPtr]$code, $down) } }
    Start-Sleep -Milliseconds $HoldMs
    foreach ($h in $Hwnds) { if ($h -ne [IntPtr]::Zero) { [void][LsVision]::PostMessage($h, 0x0101, [IntPtr]$code, $up) } }
}

"lsvision ready: grid=$($script:LsGridW)x$($script:LsGridH) tpl=$($script:LsTplDir)"

# 从已有 PNG 建模板（要求图片几何与实时截图一致：整窗 1920x2016）
function Save-LsTemplateFromFile([string]$Game, [string]$State, [string]$Path) {
    if (-not (Test-Path $Path)) { throw "image not found: $Path" }
    $bmp = [System.Drawing.Bitmap]::FromFile($Path)
    $fp = [LsVision]::Fingerprint($bmp, $script:LsGridW, $script:LsGridH)
    $bright = [LsVision]::Brightness($fp)
    $bmp.Dispose()
    $obj = [pscustomobject]@{ game = $Game; state = $State; gw = $script:LsGridW; gh = $script:LsGridH; brightness = [math]::Round($bright, 1); data = $fp }
    $obj | ConvertTo-Json -Compress | Set-Content (Get-LsTplPath $Game $State) -Encoding utf8
    return (Get-LsTplPath $Game $State)
}