# ls-tpl - 保存/查看画面模板（建模板库、调试用）
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\ls-tpl.ps1 -Game sf -State title -Pid 9296
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\ls-tpl.ps1 -Game sf -List
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\ls-tpl.ps1 -Game sf -State title -GamePid 9296 -Diff -OtherGamePid 14980
param(
    [Parameter(Mandatory = $true)][string]$Game,
    [string]$State,
    [int]$GamePid = 0,
    [int]$OtherGamePid = 0,
    [switch]$List,
    [switch]$Diff,
    [string]$Root = 'C:\Users\wxj85\Desktop\RetroTool'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $Root 'tools\lsvision.ps1') -Root $Root | Out-Null

if ($List) {
    $dir = Join-Path $Root "_scratch\templates\$Game"
    if (Test-Path $dir) {
        Get-ChildItem $dir -Filter '*.json' | ForEach-Object {
            $o = Get-Content $_.FullName -Raw | ConvertFrom-Json
            "{0,-14} bright={1}" -f $o.state, $o.brightness
        }
    } else { "no templates for $Game" }
    return
}

if (-not $GamePid) { throw '-GamePid required' }
$proc = Get-Process -Id $GamePid -ErrorAction Stop
$hwnd = $proc.MainWindowHandle
if ($hwnd -eq [IntPtr]::Zero) { throw "pid $GamePid has no main window" }

if (-not $State) { throw '-State required (or -List)' }
$png = Save-LsTemplate $hwnd $Game $State
$cur = Get-LsScreen $hwnd $Game
"template saved: $png"
"current screen: state=$($cur.state) dist=$($cur.dist) bright=$($cur.bright)"

if ($Diff -and $OtherGamePid) {
    $o = Get-Process -Id $OtherGamePid -ErrorAction Stop
    $fpA = Get-LsFingerprint $hwnd
    $fpB = Get-LsFingerprint $o.MainWindowHandle
    "host/join diff: " + [math]::Round([LsVision]::Diff($fpA, $fpB), 2)
}
