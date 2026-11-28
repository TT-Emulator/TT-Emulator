# Watches RetroTool windows for the agent: waits until RetroTool appears, then
# until every instance closes, then prints a short summary of the link logs.
# Usage (from the agent): run as a background job before asking the user to test.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\watch-retro-tool.ps1
# (this machine forbids script execution by default, so -ExecutionPolicy Bypass
#  is required; plain "& script.ps1" fails with UnauthorizedAccess)
# Exit codes: 0 = windows were opened and all closed; 2 = never appeared; 3 = never closed.
param(
    [int]$AppearTimeoutSeconds = 900,
    [int]$CloseTimeoutMinutes = 60
)

$ErrorActionPreference = 'SilentlyContinue'

$t0 = Get-Date
while (-not (Get-Process RetroTool)) {
    if (((Get-Date) - $t0).TotalSeconds -gt $AppearTimeoutSeconds) {
        'watch: timeout waiting for RetroTool to start'
        exit 2
    }
    Start-Sleep -Seconds 2
}
'watch: RetroTool started at {0}' -f (Get-Date -Format 'HH:mm:ss')

$t1 = Get-Date
while (Get-Process RetroTool) {
    if (((Get-Date) - $t1).TotalMinutes -gt $CloseTimeoutMinutes) {
        'watch: timeout waiting for RetroTool to close'
        exit 3
    }
    Start-Sleep -Seconds 2
}
'watch: all RetroTool windows closed at {0}' -f (Get-Date -Format 'HH:mm:ss')

$notes = Join-Path (Split-Path $PSScriptRoot -Parent) 'notes'
foreach ($f in @('link-diag-host.txt', 'link-diag-join.txt')) {
    $p = Join-Path $notes $f
    if (Test-Path $p) {
        "--- $f (last 2 lines)"
        Get-Content $p -Tail 2
    }
}
exit 0
