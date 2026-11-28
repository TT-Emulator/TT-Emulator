# gba-link-test - 马车/街霸联机自动化测试（可重复、按画面判定）
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\gba-link-test.ps1 -Game mk -Runs 3
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\gba-link-test.ps1 -Game sf -Runs 3
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\gba-link-test.ps1 -Game mk -Runs 1 -Atomic 1 -FrameLock 1
#
# 设计要点（踩过的坑）：
#   1. 不靠固定 sleep：片头/动画期间狂按 START，直到命中“静态菜单模板”（MODE MENU / 标题菜单）；
#   2. 街霸闲置会进演示模式：等待期间一直按 START，命中菜单立刻停手，不会掉进 demo；
#   3. 判定看画面（模板指纹），不看 SIO 计数 am —— 准备页只剩一台时 am 仍是 2；
#   4. 每次跑完留截图 + 状态日志摘要，失败可直接回看。
param(
    [Parameter(Mandatory = $true)][ValidateSet('mk', 'sf')][string]$Game,
    [int]$Runs = 1,
    [string]$Atomic = '0',
    [string]$FrameLock = '0',
    [string]$Root = 'C:\Users\wxj85\Desktop\RetroTool',
    [int]$MenuTimeoutMs = 15000,
    [int]$StepTimeoutMs = 8000,
    [int]$HoldMs = 70
)
$ErrorActionPreference = 'Stop'
. (Join-Path $Root 'tools\lsvision.ps1') -Root $Root | Out-Null
$lsctl = Join-Path $Root 'tools\lsctl.ps1'

$roms = @{
    mk = 'C:\Users\wxj85\Desktop\GBA游戏马里奥赛车Advance[TGB](简)(JP)(32Mb).gba'
    sf = 'C:\Users\wxj85\Desktop\0162+-+超级街霸II-复苏+Super+Street+Fighter+II+Turbo+-+Revival(EU)(Capcom)(64Mb).gba'
}

function Lsc([string]$a) { & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $lsctl @($a.Split(' ') | Where-Object { $_ }) 2>&1 }

function Get-Hwnd([int]$gamePid) {
    $p = Get-Process -Id $gamePid -ErrorAction SilentlyContinue
    if (-not $p) { return [IntPtr]::Zero }
    return $p.MainWindowHandle
}

# 狂按某键直到画面命中目标状态（用于跳过动画/防 demo）
function PressUntil([IntPtr[]]$Keys, [string]$Game, [string[]]$States, [string]$Key, [int]$TimeoutMs, [double]$Threshold = 12) {
    # 按一次 -> 密集轮询 700ms（150ms 一次）-> 没命中再按。
    # 关键：菜单往往在按键后 1~3 帧才出现，600ms 盲按会直接跳过菜单进单人模式。
    $t0 = Get-Date
    while (((Get-Date) - $t0).TotalMilliseconds -lt $TimeoutMs) {
        Send-LsKey $Keys $Key $HoldMs
        $probe = Get-Date
        while (((Get-Date) - $probe).TotalMilliseconds -lt 2500) {
            $c = Get-LsScreen $Keys[0] $Game
            if ($c -and ($States -contains $c.state) -and $c.dist -le $Threshold) { return $c }
            Start-Sleep -Milliseconds 100
        }
    }
    return (Get-LsScreen $Keys[0] $Game)
}

# 等任一状态命中
function WaitAny([IntPtr]$Hwnd, [string]$Game, [string[]]$States, [int]$TimeoutMs, [double]$Threshold = 12) {
    $t0 = Get-Date
    $last = $null
    while (((Get-Date) - $t0).TotalMilliseconds -lt $TimeoutMs) {
        $last = Get-LsScreen $Hwnd $Game
        if ($last -and $States -contains $last.state -and $last.dist -le $Threshold) { return $last }
        Start-Sleep -Milliseconds 150
    }
    return $last
}

function Get-Sio([string]$Role, [int]$gamePid) {
    $f = Join-Path $Root "notes\lockstep-$Role-$gamePid.txt"
    if (-not (Test-Path $f)) { return '' }
    $l = Get-Content $f | Where-Object { $_ -match '^t=' } | Select-Object -Last 1
    if (-not $l) { return '' }
    $am = if ($l -match 'am=(\d+)') { $matches[1] } else { '?' }
    $self = if ($l -match 'self=(\d+)') { $matches[1] } else { '?' }
    $peer = if ($l -match 'peer=(\d+)') { $matches[1] } else { '?' }
    $starts = if ($l -match 'starts=(\d+)') { $matches[1] } else { '?' }
    $to = if ($l -match 'to=(\d+)') { $matches[1] } else { '?' }
    return "am=$am self=$self peer=$peer starts=$starts to=$to"
}

# ---------------- 马车流程 ----------------
function Invoke-MkFlow([IntPtr[]]$Keys) {
    $script:screens = @()
    $c = PressUntil $Keys 'mk' @('title_menu','title_menu_single') 'g' $MenuTimeoutMs
    $script:screens += "title_menu:$($c.state)@$($c.dist)"
    if (-not (($c.state -eq 'title_menu' -or $c.state -eq 'title_menu_single') -and $c.dist -le 12)) { return [pscustomobject]@{ result = 'menu_timeout'; detail = "state=$($c.state) dist=$($c.dist)" } }

    Send-LsKey $Keys 's' $HoldMs; Start-Sleep -Milliseconds 350      # 选「联机」
    Send-LsKey $Keys 'j' $HoldMs; Start-Sleep -Milliseconds 600      # 进 多卡/单卡 菜单
    $c = WaitAny $Keys[0] 'mk' @('link_menu', 'menu_2p') $StepTimeoutMs
    $script:screens += "link_menu:$($c.state)@$($c.dist)"
    if ($c.state -ne 'link_menu') { return [pscustomobject]@{ result = 'link_menu_miss'; detail = "state=$($c.state) dist=$($c.dist)" } }

    Send-LsKey $Keys 'j' $HoldMs; Start-Sleep -Milliseconds 2000     # 进多卡连线，等 P1/P2
    $c = WaitAny $Keys[0] 'mk' @('prep', 'prep_lost') $StepTimeoutMs
    $script:screens += "prep:$($c.state)@$($c.dist)"
    if ($c.state -ne 'prep') { return [pscustomobject]@{ result = 'prep_miss'; detail = "state=$($c.state) dist=$($c.dist)" } }

    Start-Sleep -Milliseconds 1200
    Send-LsKey $Keys 'j' $HoldMs                                      # 两边按 A
    $c = WaitAny $Keys[0] 'mk' @('menu_2p', 'disconnect', 'prep_lost') 6000
    $script:screens += "afterA:$($c.state)@$($c.dist)"
    switch ($c.state) {
        'menu_2p' { return [pscustomobject]@{ result = 'pass_2p_menu'; detail = "dist=$($c.dist)" } }
        'disconnect' { return [pscustomobject]@{ result = 'fail_disconnect'; detail = "dist=$($c.dist)" } }
        'prep_lost' { return [pscustomobject]@{ result = 'fail_peer_lost'; detail = "dist=$($c.dist)" } }
        default { return [pscustomobject]@{ result = 'unknown'; detail = "state=$($c.state) dist=$($c.dist)" } }
    }
}

# ---------------- 街霸流程 ----------------
function Invoke-SfFlow([IntPtr[]]$Keys) {
    $script:screens = @()
    $c = PressUntil $Keys 'sf' 'mode_menu' 'g' $MenuTimeoutMs
    $script:screens += "mode_menu:$($c.state)@$($c.dist)"
    if (-not ($c.state -eq 'mode_menu' -and $c.dist -le 12)) { return [pscustomobject]@{ result = 'menu_timeout'; detail = "state=$($c.state) dist=$($c.dist)" } }

    Send-LsKey $Keys 'd' $HoldMs; Start-Sleep -Milliseconds 300       # → TRAINING
    Send-LsKey $Keys 's' $HoldMs; Start-Sleep -Milliseconds 300       # → V.S.
    Send-LsKey $Keys 'j' $HoldMs
    $c = WaitAny $Keys[0] 'sf' @('gamelink') $StepTimeoutMs
    $script:screens += "gamelink:$($c.state)@$($c.dist)"
    if ($c.state -ne 'gamelink') { return [pscustomobject]@{ result = 'gamelink_miss'; detail = "state=$($c.state) dist=$($c.dist)" } }

    Send-LsKey $Keys 'j' $HoldMs                                      # YES
    $c = WaitAny $Keys[0] 'sf' @('terminated', 'black') 6000
    $script:screens += "afterYes:$($c.state)@$($c.dist)"
    if ($c.state -eq 'terminated') { return [pscustomobject]@{ result = 'fail_link_terminated'; detail = "dist=$($c.dist)" } }
    if ($c.state -eq 'black') { return [pscustomobject]@{ result = 'stuck_black'; detail = "dist=$($c.dist)" } }
    return [pscustomobject]@{ result = 'unknown'; detail = "state=$($c.state) dist=$($c.dist)" }
}

# ---------------- 主循环 ----------------
$all = @()
for ($i = 1; $i -le $Runs; $i++) {
    $t0 = Get-Date
    $null = Lsc "start -Atomic $Atomic -FrameLock $FrameLock -Rom $($roms[$Game])"
    $state = Get-Content (Join-Path $Root '_scratch\ls-run.json') -Raw | ConvertFrom-Json
    $runDir = $state.dir
    $hHost = Get-Hwnd $state.host
    $hJoin = Get-Hwnd $state.join
    if ($hHost -eq [IntPtr]::Zero -or $hJoin -eq [IntPtr]::Zero) {
        $all += [pscustomobject]@{ run = $i; game = $Game; result = 'no_window'; secs = 0; screens = ''; sio = '' }
        $null = Lsc 'stop'; continue
    }
    $keys = [IntPtr[]]@($hHost, $hJoin)

    Start-Sleep -Milliseconds 1200   # 让窗口先出第一帧
    $r = if ($Game -eq 'mk') { Invoke-MkFlow $keys } else { Invoke-SfFlow $keys }
    $shot = Join-Path $runDir ("{0}-run{1}.png" -f $Game, $i)
    Save-LsShot $hHost $shot | Out-Null
    $sio = "H[$(Get-Sio 'host' $state.host)] J[$(Get-Sio 'join' $state.join)]"
    $secs = [math]::Round(((Get-Date) - $t0).TotalSeconds, 1)
    $all += [pscustomobject]@{ run = $i; game = $Game; result = $r.result; detail = $r.detail; secs = $secs; screens = ($script:screens -join ' > '); sio = $sio; shot = $shot }
    $null = Lsc 'stop'
    Start-Sleep -Milliseconds 800
}

"=== $Game x$Runs (atomic=$Atomic framelock=$FrameLock) ==="
$all | ForEach-Object { "run$($_.run): $($_.result)  ($($_.secs)s)  $($_.detail)" }
""
$all | ForEach-Object { "  screens: $($_.screens)"; "  sio:     $($_.sio)"; "  shot:    $($_.shot)" }
$pass = @($all | Where-Object { $_.result -like 'pass*' }).Count
"pass $pass/$Runs"
$all | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $Root "_scratch\test-$Game-$Atomic-$FrameLock.json") -Encoding utf8
