# lsctl - 双开 GBA 联机自动化控制（不置顶、不抢焦点）
#   pwsh -File tools\lsctl.ps1 -Action start  -Rom <rom> [-Port 25531] [-Atomic 1] [-Trace]
#   pwsh -File tools\lsctl.ps1 -Action press  -Key j [-Hold 80]
#   pwsh -File tools\lsctl.ps1 -Action shot   -Tag prep
#   pwsh -File tools\lsctl.ps1 -Action summary [-Tag prep]
#   pwsh -File tools\lsctl.ps1 -Action stop
param(
    [Parameter(Mandatory = $true)][ValidateSet('start', 'press', 'shot', 'summary', 'stop', 'status', 'screen')][string]$Action,
    [string]$Rom = 'C:\Users\wxj85\Desktop\GBA游戏马里奥赛车Advance[TGB](简)(JP)(32Mb).gba',
    [int]$Port = 25531,
    [string]$Atomic = '1',
    [string]$FrameLock = '0',
    [switch]$Trace,
    [string]$Key = 'j',
    [int]$Hold = 80,
    [string]$Tag = 'shot',
    [int]$Seconds = 0
)

$ErrorActionPreference = 'Stop'
$root = 'C:\Users\wxj85\Desktop\RetroTool'
$scratch = Join-Path $root '_scratch'
$stateFile = Join-Path $scratch 'ls-run.json'

$cs = @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
public static class LsWin {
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
            bool ok = PrintWindow(h, hdc, 2 /*PW_RENDERFULLCONTENT*/);
            g.ReleaseHdc(hdc);
            if (!ok) { g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(w, hh)); }
            bmp.Save(path, ImageFormat.Png);
        }
        return true;
    }
    public static void ScreenGrab(string path) {
        Rectangle b = Screen.PrimaryScreen.Bounds;
        using (Bitmap bmp = new Bitmap(b.Width, b.Height))
        using (Graphics g = Graphics.FromImage(bmp)) {
            g.CopyFromScreen(b.Left, b.Top, 0, 0, b.Size);
            bmp.Save(path, ImageFormat.Png);
        }
    }
}
"@

if ($PSVersionTable.PSEdition -eq 'Desktop') {
    Add-Type -TypeDefinition $cs -ReferencedAssemblies System.Drawing, System.Windows.Forms
} else {
    Add-Type -TypeDefinition $cs
}
# 让 GetWindowRect/截图拿到物理像素，否则 2x 缩放机器上只能截到窗口一半
try { [void][LsWin]::SetProcessDPIAware() } catch { }

function Launch-Game([string]$argLine) {
    # ShellExecute 启 cmd 做重定向：Start-Process -Redirect* 会把启动器挂在输出句柄上
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'cmd.exe'
    $psi.Arguments = '/c "' + $argLine + '"'
    $psi.UseShellExecute = $true
    $psi.WindowStyle = 'Hidden'
    [void][System.Diagnostics.Process]::Start($psi)
}

function Get-Run {
    if (-not (Test-Path $stateFile)) { return $null }
    return Get-Content $stateFile -Raw | ConvertFrom-Json
}

function Save-Run($obj) {
    $obj | ConvertTo-Json | Set-Content $stateFile -Encoding utf8
}

function Get-LivePids($run) {
    $out = @()
    foreach ($p in $run.host, $run.join) {
        if ($p -and (Get-Process -Id $p -ErrorAction SilentlyContinue)) { $out += [int]$p }
    }
    return $out
}

function Get-NotesPath($role, $gamePid) {
    Join-Path $root "notes\lockstep-$role-$gamePid.txt"
}

function Last-Note($role, $gamePid) {
    $f = Get-NotesPath $role $gamePid
    if (-not (Test-Path $f)) { return $null }
    $lines = Get-Content $f | Where-Object { $_ -match '^t=' }
    if (-not $lines) { return $null }
    return $lines[-1]
}

switch ($Action) {
    'start' {
        Get-Process RetroTool -ErrorAction SilentlyContinue | ForEach-Object {
            throw "RetroTool already running (pid $($_.Id)); stop it first."
        }
        if (-not (Test-Path -LiteralPath $Rom)) { throw "rom not found: $Rom" }
        $stamp = Get-Date -Format 'HHmmss'
        $runDir = Join-Path $scratch "ls-$stamp"
        New-Item -ItemType Directory -Force -Path $runDir | Out-Null
        $env:RETROTOOL_LS_ATOMIC_MODE = $Atomic
        $env:RETROTOOL_LS_FRAMELOCK = $FrameLock
        $env:RETROTOOL_HOME = $root
        if ($Trace) { $env:RETROTOOL_LS_TRACE = '1' } else { Remove-Item Env:RETROTOOL_LS_TRACE -ErrorAction SilentlyContinue }
        $hostOut = Join-Path $runDir 'host.out'; $hostErr = Join-Path $runDir 'host.err'
        $joinOut = Join-Path $runDir 'join.out'; $joinErr = Join-Path $runDir 'join.err'


        $before = @(Get-Process RetroTool -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
        Launch-Game("`"$root\RetroTool.exe`" `"$Rom`" --link-host $Port > `"$hostOut`" 2> `"$hostErr`"")
        Start-Sleep -Milliseconds 1500
        $hostPid = @(Get-Process RetroTool -ErrorAction SilentlyContinue | ForEach-Object { $_.Id } | Where-Object { $before -notcontains $_ })
        Launch-Game("`"$root\RetroTool.exe`" `"$Rom`" --link-join 127.0.0.1:$Port > `"$joinOut`" 2> `"$joinErr`"")
        Start-Sleep -Milliseconds 1500
        $joinPid = @(Get-Process RetroTool -ErrorAction SilentlyContinue | ForEach-Object { $_.Id } | Where-Object { ($before -notcontains $_) -and ($hostPid -notcontains $_) })
        if ($hostPid.Count -lt 1 -or $joinPid.Count -lt 1) { throw "could not resolve game pids (host=$($hostPid -join ',') join=$($joinPid -join ','))" }
        $run = [pscustomobject]@{
            host = $hostPid[0]; join = $joinPid[0]; port = $Port; atomic = $Atomic; framelock = $FrameLock; trace = [bool]$Trace
            dir = $runDir; started = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
        }
        Save-Run $run
        "started host=$($hostPid[0]) join=$($joinPid[0]) atomic=$Atomic framelock=$FrameLock trace=$([bool]$Trace) dir=$runDir"
    }
    'status' {
        $run = Get-Run
        if (-not $run) { 'no run'; break }
        $live = Get-LivePids $run
        "host=$($run.host) join=$($run.join) live=$($live -join ',') atomic=$($run.atomic) dir=$($run.dir)"
        foreach ($pair in @(@('host', $run.host), @('join', $run.join))) {
            $n = Last-Note $pair[0] $pair[1]
            if ($n) { "$($pair[0]): $n" } else { "$($pair[0]): (no log yet)" }
        }
    }
    'press' {
        $run = Get-Run
        if (-not $run) { throw 'no run' }
        $live = Get-LivePids $run
        if ($live.Count -lt 1) { throw 'no live RetroTool process' }
        $vk = @{ enter = 0x0D; escape = 0x1B; space = 0x20; g = 0x47; j = 0x4A; h = 0x48; k = 0x4B; l = 0x4C
            w = 0x57; s = 0x53; a = 0x41; d = 0x44; f = 0x46; x = 0x58; z = 0x5A }
        $name = $Key.ToLowerInvariant()
        if (-not $vk.ContainsKey($name)) { throw "unknown key $Key" }
        $code = $vk[$name]
        $down = [IntPtr](1 -bor ($code -shl 16)); $up = [IntPtr](0xC0000001 -bor ($code -shl 16))
        foreach ($id in $live) {
            $proc = Get-Process -Id $id
            $hw = $proc.MainWindowHandle
            if ($hw -eq [IntPtr]::Zero) { continue }
            [void][LsWin]::PostMessage($hw, 0x0100, [IntPtr]$code, $down)
        }
        Start-Sleep -Milliseconds $Hold
        foreach ($id in $live) {
            $proc = Get-Process -Id $id
            $hw = $proc.MainWindowHandle
            if ($hw -eq [IntPtr]::Zero) { continue }
            [void][LsWin]::PostMessage($hw, 0x0101, [IntPtr]$code, $up)
        }
        "pressed $name to $($live.Count) windows"
    }
    'shot' {
        $run = Get-Run
        if (-not $run) { throw 'no run' }
        $dir = $run.dir
        $i = 0
        foreach ($pair in @(@('host', $run.host), @('join', $run.join))) {
            $proc = Get-Process -Id $pair[1] -ErrorAction SilentlyContinue
            if (-not $proc) { continue }
            $hw = $proc.MainWindowHandle
            if ($hw -eq [IntPtr]::Zero) { continue }
            $rr = New-Object LsWin+RECT
            [void][LsWin]::GetWindowRect($hw, [ref]$rr)
            "rect $($pair[0]): $($rr.Left),$($rr.Top),$($rr.Right),$($rr.Bottom) = $($rr.Right-$rr.Left)x$($rr.Bottom-$rr.Top)"
            $path = Join-Path $dir ("{0}-{1}.png" -f $Tag, $pair[0])
            if ([LsWin]::Shot($hw, $path)) { "$path" } else { "shot failed: $($pair[0])" }
            $i++
        }
        if ($i -eq 0) { 'no window to capture' }
    }
    'screen' {
        $run = Get-Run; if (-not $run) { throw 'no run' }
        $path = Join-Path $run.dir ("{0}-screen.png" -f $Tag)
        [LsWin]::ScreenGrab($path)
        $path
    }
    'summary' {
        $run = Get-Run
        if (-not $run) { throw 'no run' }
        $runDir = $run.dir
        "run: $runDir atomic=$($run.atomic) trace=$($run.trace) started=$($run.started)"
        foreach ($pair in @(@('host', $run.host), @('join', $run.join))) {
            $role = $pair[0]; $procId = $pair[1]
            $f = Get-NotesPath $role $procId
            "--- $role pid=$procId ---"
            if (Test-Path $f) {
                $lines = Get-Content $f | Where-Object { $_ -match '^t=' }
                if ($lines) {
                    "  first: " + $lines[0]
                    "  last : " + $lines[-1]
                    $bad = $lines | Where-Object { $_ -match 'am=(\d+)' -and $_ -match 'self=(\d+) peer=(\d+)' }
                    # 统计 self != peer 的秒数
                    $mismatch = 0
                    foreach ($l in $bad) {
                        if ($l -match 'self=(\d+) peer=(\d+)') {
                            if ($matches[1] -ne $matches[2]) { $mismatch++ }
                        }
                    }
                    "  samples=$($lines.Count) self!=peer=$mismatch"
                }
            } else { "  (no notes file)" }
            foreach ($ext in 'err', 'out') {
                $ef = Join-Path $runDir "$role.$ext"
                if (Test-Path $ef) {
                    $sz = (Get-Item $ef).Length
                    "  $ext bytes=$sz"
                    if ($sz -gt 0 -and $ext -eq 'err') {
                        Get-Content $ef -Tail 6 | ForEach-Object { "    | $_" }
                    }
                }
            }
        }
    }
    'stop' {
        $run = Get-Run
        if (-not $run) { 'no run'; break }
        foreach ($id in (Get-LivePids $run)) {
            $p = Get-Process -Id $id -ErrorAction SilentlyContinue
            if ($p) { [void]$p.CloseMainWindow() }
        }
        Start-Sleep -Milliseconds 1500
        foreach ($id in (Get-LivePids $run)) {
            Stop-Process -Id $id -Force -ErrorAction SilentlyContinue
        }
        "stopped host=$($run.host) join=$($run.join)"
    }
}
