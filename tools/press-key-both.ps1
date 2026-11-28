# Press the same key in several RetroTool windows at the same instant.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\press-key-both.ps1 -Pids 111,222 -Key enter
# All WM_KEYDOWNs are posted in one loop (sub-millisecond apart), then all
# WM_KEYUPs after the hold time, so both emulators see the press on the same frame.
param(
    [Parameter(Mandatory = $true)][string]$Pids,
    [Parameter(Mandatory = $true)][string]$Key,
    [int]$HoldMs = 80
)

$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WinMsgBoth {
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
}
"@

$vk = @{
    'enter' = 0x0D; 'escape' = 0x1B; 'tab' = 0x09; 'space' = 0x20; 'back' = 0x08
    'a' = 0x41; 'b' = 0x42; 'c' = 0x43; 'd' = 0x44; 'e' = 0x45; 'f' = 0x46
    'g' = 0x47; 'h' = 0x48; 'i' = 0x49; 'j' = 0x4A; 'k' = 0x4B; 'l' = 0x4C
    'm' = 0x4D; 'n' = 0x4E; 'o' = 0x4F; 'p' = 0x50; 'q' = 0x51; 'r' = 0x52
    's' = 0x53; 't' = 0x54; 'u' = 0x55; 'v' = 0x56; 'w' = 0x57; 'x' = 0x58
    'y' = 0x59; 'z' = 0x5A
    'up' = 0x26; 'down' = 0x28; 'left' = 0x25; 'right' = 0x27
    'f4' = 0x73
}

$name = $Key.ToLowerInvariant()
if ($name -match '^f(1[0-2]|[1-9])$') { $vk[$name] = 0x70 + [int]$Matches[1] - 1 }
if (-not $vk.ContainsKey($name)) { throw "unknown key: $Key" }
$code = $vk[$name]
$down = [IntPtr](1 -bor ($code -shl 16))
$up = [IntPtr](0xC0000001 -bor ($code -shl 16))

$WM_KEYDOWN = 0x0100
$WM_KEYUP = 0x0101

$handles = @()
foreach ($idText in ($Pids -split ',')) {
    $id = [int]$idText.Trim()
    $proc = Get-Process -Id $id -ErrorAction SilentlyContinue
    if (-not $proc) { throw "no process with id $id" }
    if ($proc.MainWindowHandle -eq [IntPtr]::Zero) { throw "process $id has no main window" }
    $handles += $proc.MainWindowHandle
}

foreach ($h in $handles) {
    [void][WinMsgBoth]::PostMessage($h, $WM_KEYDOWN, [IntPtr]$code, $down)
}
Start-Sleep -Milliseconds $HoldMs
foreach ($h in $handles) {
    [void][WinMsgBoth]::PostMessage($h, $WM_KEYUP, [IntPtr]$code, $up)
}

"posted $name to $($handles.Count) windows: $($handles -join ', ')"
