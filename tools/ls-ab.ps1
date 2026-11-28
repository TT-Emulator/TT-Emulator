# ls-ab - 联机准备页 A/B：同一套按键路径，跑固定时长，记录准备页是否还活着
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\ls-ab.ps1 -Atomic 0 -Seconds 90 -Tag base
param(
    [string]$Atomic = '0',
    [int]$Seconds = 90,
    [string]$Tag = 'run',
    [string]$Rom = 'C:\Users\wxj85\Desktop\GBA游戏马里奥赛车Advance[TGB](简)(JP)(32Mb).gba',
    [int]$Port = 25531
)
$ErrorActionPreference = 'Stop'
$root = 'C:\Users\wxj85\Desktop\RetroTool'
$ls = Join-Path $root 'tools\lsctl.ps1'

function Lsc([string]$a) { & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $ls @($a.Split(' ') | Where-Object { $_ }) 2>&1 }
function Press([string]$k) { $null = Lsc "press -Key $k -Hold 90"; Start-Sleep -Milliseconds 900 }
function Shot([string]$t) { $null = Lsc "shot -Tag $t" }

# 1) 起双开
$out = Lsc "start -Atomic $Atomic"
$state = Get-Content (Join-Path $root '_scratch\ls-run.json') -Raw | ConvertFrom-Json
$runDir = $state.dir
"[$Tag] start: $out"

# 2) 固定导航：等标题 → 跳过动画 → 选“联机” → A → A（多卡连线）
Start-Sleep -Seconds 10
Press 'j'
Press 's'
Shot "$Tag-nav"
Press 'j'
Press 'j'
Start-Sleep -Seconds 2
Shot "$Tag-prep0"

# 3) 盯着准备页
$hostPid = $state.host; $joinPid = $state.join
$log = @()
$died = -1
for ($i = 1; $i -le [math]::Ceiling($Seconds / 10); $i++) {
    Start-Sleep -Seconds 10
    $h = (Get-Content "$root\notes\lockstep-host-$hostPid.txt" | Where-Object { $_ -match '^t=' } | Select-Object -Last 1)
    $j = (Get-Content "$root\notes\lockstep-join-$joinPid.txt" | Where-Object { $_ -match '^t=' } | Select-Object -Last 1)
    $hb = (Get-Content "$root\notes\lockstep-host-$hostPid.txt" | Where-Object { $_ -match 'result fin' } | Select-Object -Last 1)
    $jb = (Get-Content "$root\notes\lockstep-join-$joinPid.txt" | Where-Object { $_ -match 'result fin' } | Select-Object -Last 1)
    $starts = if ($h -match 'starts=(\d+)') { [int]$matches[1] } else { -1 }
    $am = if ($j -match 'am=(\d+)') { [int]$matches[1] } else { -1 }
    $ta = if ($j -match 'ta=(\d+)') { [int]$matches[1] } else { -1 }
    $line = "{0}s am={1} ta={2} starts={3} H[{4}] J[{5}]" -f ($i * 10), $am, $ta, $starts, $hb.Trim(), $jb.Trim()
    $log += $line
    "[$Tag] $line"
    Shot ("{0}-{1:D3}s" -f $Tag, ($i * 10))
    if ($am -lt 2 -and $died -lt 0) { $died = $i * 10 }
}
Shot "$Tag-final"
$null = Lsc 'stop'
"[$Tag] diedAt=$died dir=$runDir"
$log | Set-Content (Join-Path $runDir "ab-$Tag.txt") -Encoding utf8
