<#
  PC共通の開発環境の状態を読み取りだけで記録し、前後を比較する。
  出力は git 管理外の .cache/ だけ。値に秘密が混じりうるものはハッシュだけを残す。
    取得: snapshot-env.ps1 -Out .cache\env\before
    比較: snapshot-env.ps1 -Out .cache\env\after -CompareTo .cache\env\before
  dotnet コマンドは使わない（一覧表示でも副作用があるため）。
#>
param([Parameter(Mandatory)][string]$Out, [string]$CompareTo)

$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Out) { throw "既にある: $Out（上書きしない）" }
New-Item -ItemType Directory -Path $Out | Out-Null

function Get-TextHash([string]$Text) {
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Text)))
}

function Get-TreeState([string]$Root, [switch]$Hash, [int]$Depth = 64) {
    if (-not (Test-Path -LiteralPath $Root)) { return '(なし)' }
    Get-ChildItem -LiteralPath $Root -Recurse -Force -Depth $Depth | ForEach-Object {
        $relative = [IO.Path]::GetRelativePath($Root, $_.FullName)
        if ($_.PSIsContainer) { "dir|$relative" }
        elseif ($Hash) {
            try { "file|$relative|$($_.Length)|$((Get-FileHash -LiteralPath $_.FullName).Hash)" }
            catch { "file|$relative|$($_.Length)|$($_.LastWriteTimeUtc.Ticks)|使用中" }
        }
        else { "file|$relative|$($_.Length)|$($_.LastWriteTimeUtc.Ticks)" }
    } | Sort-Object
}

function Save-State([string]$Name, [scriptblock]$Read) {
    # 証明書ストア等は列挙順が毎回変わるので、全体を並べ直してから保存する
    $lines = [string[]]@(& $Read)
    [Array]::Sort($lines, [StringComparer]::Ordinal)
    [IO.File]::WriteAllLines((Join-Path $Out "$Name.txt"), $lines)
}

$local = $env:LOCALAPPDATA
$roaming = $env:APPDATA
$profileDir = $env:USERPROFILE
$siblingRepo = Join-Path $PSScriptRoot '..\..\cursorjump'

Save-State 'shared-sdk' {
    $root = Join-Path $env:ProgramFiles 'dotnet'
    Get-TreeState $root -Depth 2
}
Save-State 'profile-dotnet' { Get-TreeState (Join-Path $profileDir '.dotnet') -Hash }
Save-State 'profile-templateengine' { Get-TreeState (Join-Path $profileDir '.templateengine') }
Save-State 'profile-nuget' { Get-TreeState (Join-Path $profileDir '.nuget') -Depth 2 }
Save-State 'roaming-nuget' { Get-TreeState (Join-Path $roaming 'NuGet') -Hash }
Save-State 'local-nuget' { Get-TreeState (Join-Path $local 'NuGet') -Depth 2 }
Save-State 'local-ms-dotnet' { Get-TreeState (Join-Path $local 'Microsoft\dotnet') -Depth 2 }
Save-State 'key-containers' { Get-TreeState (Join-Path $roaming 'Microsoft\Crypto') }
Save-State 'certificates' {
    foreach ($location in 'CurrentUser', 'LocalMachine') {
        foreach ($store in Get-ChildItem -LiteralPath "Cert:\$location") {
            try { Get-ChildItem -LiteralPath "Cert:\$location\$($store.Name)" | ForEach-Object { "$location|$($store.Name)|$($_.Thumbprint)" } | Sort-Object }
            catch { "$location|$($store.Name)|読めない" }
        }
    }
}
Save-State 'environment' {
    $keys = [ordered]@{
        User    = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment')
        Machine = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SYSTEM\CurrentControlSet\Control\Session Manager\Environment')
    }
    foreach ($scope in $keys.Keys) {
        foreach ($name in ($keys[$scope].GetValueNames() | Sort-Object)) {
            $value = $keys[$scope].GetValue($name, '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            "$scope|$name|$(Get-TextHash ([string]$value))"
        }
        $keys[$scope].Close()
    }
}
Save-State 'cursorjump-settings' {
    # debug.log は常駐中の本人が書き続けるので比較から外す
    Get-TreeState (Join-Path $roaming 'CursorJump') -Hash | Where-Object { $_ -notlike 'file|debug.log*' }
}
Save-State 'cursorjump-install' { Get-TreeState (Join-Path $local 'CursorJump') -Hash }
Save-State 'cursorjump-process' {
    foreach ($p in (Get-Process | Where-Object ProcessName -like 'CursorJump*' | Sort-Object Id)) {
        "process|$($p.Id)|$($p.StartTime.Ticks)|$($p.Path)"
        $p.Modules | Where-Object ModuleName -in 'coreclr.dll', 'hostfxr.dll' | ForEach-Object { "runtime|$($p.Id)|$($_.FileName)|$($_.FileVersionInfo.FileVersion)" }
    }
}
Save-State 'cursorjump-tree' {
    # --no-optional-locks: status でも index を書き換えない
    git --no-optional-locks -C $siblingRepo status --porcelain=v1 --untracked-files=all
    if ($LASTEXITCODE) { throw 'CursorJump の状態を読めない' }
    git --no-optional-locks -C $siblingRepo rev-parse HEAD
}
Save-State 'build-processes' {
    Get-Process | Where-Object ProcessName -in 'dotnet', 'MSBuild', 'VBCSCompiler' | ForEach-Object { "$($_.ProcessName)|$($_.Id)|$($_.StartTime.Ticks)" } | Sort-Object
}

$files = Get-ChildItem -LiteralPath $Out -File
foreach ($f in $files) { '{0,-26} {1,6} 行' -f $f.BaseName, [IO.File]::ReadAllLines($f.FullName).Count }

if ($CompareTo) {
    '--- 前後の比較'
    $changed = 0
    foreach ($f in $files) {
        $before = [IO.File]::ReadAllText((Join-Path $CompareTo $f.Name))
        if ($before -ceq [IO.File]::ReadAllText($f.FullName)) { "同一    $($f.BaseName)" }
        else { "差分あり $($f.BaseName)"; $changed++ }
    }
    "差分: $changed 項目"
}
