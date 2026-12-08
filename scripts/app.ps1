#Requires -Version 7
<#
  常駐中の試用 exe（publish\CircleSwitch\CircleSwitch.App.exe）を、強制終了せずに終わらせる／起動する。
  build・test・smoke の前に止め、終わったら起動し直すために使う（2026-11-24 ユーザー指示「勝手に終了して進めて」）。

    stop     パスが試用 exe と一致するプロセスだけに、Windows のログオフと同じ終了要求を送る
             （全部の窓へ WM_QUERYENDSESSION＋ENDSESSION_CLOSEAPP。受けるのは WPF の隠し窓 → SessionEnding → 普段の終了処理）
             10秒で終わらなければ、何もせず失敗として返す（強制終了はしない）
    start    試用 exe を引数なしで起動する（本物の設定で常駐。既に常駐中なら何もしない）
    status   常駐しているかを表示する

  パスの違う CircleSwitch.App（他の場所の exe、--data-dir の試験用も同じパス）は、PID とパスを両方照合してから送る。

  -Installed  試用 exe ではなくインストール版（%LOCALAPPDATA%\CircleSwitch\current\）を対象にする。
              試用版を試す前に止め、終わったら起動し直すため（2026-12-08 ユーザー指示: 同じく頼まずに止めて起動し直す）。
#>
param(
    [Parameter(Mandatory)][ValidateSet('stop', 'start', 'status')][string]$Task,
    [switch]$Installed
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$exe = if ($Installed) { Join-Path $env:LOCALAPPDATA 'CircleSwitch\current\CircleSwitch.App.exe' }
       else { Join-Path $root 'publish\CircleSwitch\CircleSwitch.App.exe' }

function Get-Resident {
    @(Get-Process -Name CircleSwitch.App -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and [string]::Equals([IO.Path]::GetFullPath($_.Path), $exe, [StringComparison]::OrdinalIgnoreCase) })
}

switch ($Task) {
    'status' {
        $found = Get-Resident
        if ($found.Count -eq 0) { 'not running' } else { $found | ForEach-Object { "running pid=$($_.Id) since=$($_.StartTime.ToString('HH:mm:ss'))" } }
    }
    'start' {
        if ((Get-Resident).Count -gt 0) { 'already running'; return }
        if (-not (Test-Path -LiteralPath $exe)) { throw "exe がありません: $exe（試用版なら先に ./scripts/dev.ps1 build）" }
        $p = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -PassThru
        "started pid=$($p.Id)"
    }
    'stop' {
        $found = Get-Resident
        if ($found.Count -eq 0) { 'not running'; return }
        if (-not ('CircleSwitchStop.Native' -as [type])) {
            Add-Type -Namespace CircleSwitchStop -Name Native -MemberDefinition @'
public delegate bool EnumProc(System.IntPtr hwnd, System.IntPtr lParam);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, System.IntPtr lParam);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(System.IntPtr hwnd, out uint pid);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern System.IntPtr SendMessageTimeout(System.IntPtr hwnd, uint msg, System.IntPtr wParam, System.IntPtr lParam, uint flags, uint timeout, out System.IntPtr result);
public static System.Collections.Generic.List<System.IntPtr> WindowsOf(uint pid)
{
    var list = new System.Collections.Generic.List<System.IntPtr>();
    EnumWindows((h, _) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid) list.Add(h); return true; }, System.IntPtr.Zero);
    return list;
}
'@
        }
        $WM_QUERYENDSESSION = 0x11; $WM_ENDSESSION = 0x16; $ENDSESSION_CLOSEAPP = [IntPtr]1; $SMTO_ABORTIFHUNG = 2
        foreach ($p in $found) {
            # 照合した直後の1プロセスだけ（非表示の窓も含む全部の最上位窓）
            $windows = [CircleSwitchStop.Native]::WindowsOf([uint32]$p.Id)
            foreach ($h in $windows) {
                $r = [IntPtr]::Zero
                [void][CircleSwitchStop.Native]::SendMessageTimeout($h, $WM_QUERYENDSESSION, [IntPtr]::Zero, $ENDSESSION_CLOSEAPP, $SMTO_ABORTIFHUNG, 2000, [ref]$r)
                [void][CircleSwitchStop.Native]::SendMessageTimeout($h, $WM_ENDSESSION, [IntPtr]1, $ENDSESSION_CLOSEAPP, $SMTO_ABORTIFHUNG, 2000, [ref]$r)
            }
            if ($p.WaitForExit(10000)) { "stopped pid=$($p.Id) (windows=$($windows.Count))" }
            else { throw "pid=$($p.Id) が10秒で終わりませんでした。強制終了はしていません。右下のアイコンから終了してください" }
        }
    }
}
