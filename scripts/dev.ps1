#Requires -Version 7
<#
  このプロジェクトで .NET SDK を動かす唯一の入口。
  任意の引数は通さない（証明書・グローバルツール・テンプレート等の操作を入口で塞ぐ）。
  環境変数は子プロセスにだけ渡し、この PowerShell と PC の設定は変えない。

    check-env  SDK を動かさず、環境変数が子プロセスに届くかを検査
    version    隔離 SDK の版
    build      全体をビルドし、試用する exe を publish\CircleSwitch\ に作る
    test       ビルドして自動テスト
    smoke      ビルドして合成入力の通し試験（60秒以上無操作の時だけ動く）
    release    ビルド・テストの後、配布用のインストーラーと更新用の一式を Releases\ に作る（Velopack の vpk。2026-11-26）
               （.NET は exe の横の runtime\ に同梱。版は App の csproj の <Version>。
                変更点は docs\release-notes\v<版>.md が要る。GitHub へ上げるのは別（ユーザーの承認の後）
#>
param([Parameter(Mandatory)][ValidateSet('check-env', 'version', 'build', 'test', 'smoke', 'release')][string]$Task)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$sdk = Join-Path $root '.dotnet'
$cache = Join-Path $root '.cache'

$isolated = [ordered]@{
    # docs/PLAN.md の必須項目
    DOTNET_ROOT                                = $sdk
    DOTNET_CLI_HOME                            = Join-Path $cache 'cli-home'
    NUGET_PACKAGES                             = Join-Path $cache 'nuget\packages'
    DOTNET_GENERATE_ASPNET_CERTIFICATE         = 'false'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH            = 'false'
    DOTNET_CLI_TELEMETRY_OPTOUT                = '1'
    # DOTNET_ROOT より優先される変数も揃える
    DOTNET_ROOT_X64                            = $sdk
    # その他の書込先と裏での通信・常駐を抑える（いずれもこの版の SDK 内に名前があることを確認）
    NUGET_HTTP_CACHE_PATH                      = Join-Path $cache 'nuget\http'
    NUGET_PLUGINS_CACHE_PATH                   = Join-Path $cache 'nuget\plugins'
    NUGET_SCRATCH                              = Join-Path $cache 'nuget\scratch'
    TEMP                                       = Join-Path $cache 'temp'
    TMP                                        = Join-Path $cache 'temp'
    DOTNET_NOLOGO                              = 'true'
    DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE  = 'true'
    DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK       = 'true'
    DOTNET_CLI_USE_MSBUILD_SERVER              = 'false'
    MSBUILDUSESERVER                           = '0'
    MSBUILDDISABLENODEREUSE                    = '1'
    UseSharedCompilation                       = 'false'
}

function Start-Isolated([string]$Exe, [string[]]$Arguments, [switch]$Capture) {
    $info = [Diagnostics.ProcessStartInfo]::new($Exe)
    $info.UseShellExecute = $false
    $info.WorkingDirectory = $root
    $info.RedirectStandardOutput = [bool]$Capture
    foreach ($a in $Arguments) { $info.ArgumentList.Add($a) }
    foreach ($name in $isolated.Keys) { $info.Environment[$name] = $isolated[$name] }
    $info.Environment['PATH'] = "$sdk;$($info.Environment['PATH'])"

    $process = [Diagnostics.Process]::Start($info)
    $text = if ($Capture) { $process.StandardOutput.ReadToEnd() }
    $process.WaitForExit()
    @{ Code = $process.ExitCode; Text = $text }
}

if ($Task -eq 'check-env') {
    $received = @{}
    $result = Start-Isolated $env:ComSpec @('/d', '/c', 'set') -Capture
    foreach ($line in $result.Text -split '\r?\n') {
        $pair = $line -split '=', 2
        if ($pair.Count -eq 2) { $received[$pair[0]] = $pair[1] }
    }
    $bad = 0
    # 他の環境変数には秘密が混じりうるので、ここで設定した名前だけを表示する
    foreach ($name in $isolated.Keys) {
        $ok = $received[$name] -ceq $isolated[$name]
        if (-not $ok) { $bad++ }
        '{0} {1}={2}' -f ($ok ? 'OK  ' : 'FAIL'), $name, $isolated[$name].Replace($root.TrimEnd('\'), '<root>')
    }
    $pathOk = $received['PATH'] -like "$sdk;*"
    if (-not $pathOk) { $bad++ }
    '{0} PATH の先頭が隔離 SDK' -f ($pathOk ? 'OK  ' : 'FAIL')
    "不一致: $bad"
    exit $bad
}

$dotnetExe = Join-Path $sdk 'dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnetExe)) { throw '.dotnet/ に SDK が無い。PC共通のものは使わない（docs/PLAN.md 段階0）' }
New-Item -ItemType Directory -Force -Path (Join-Path $cache 'temp'), (Join-Path $cache 'cli-home') | Out-Null

if ($Task -eq 'version') { exit (Start-Isolated $dotnetExe @('--version')).Code }

$code = (Start-Isolated $dotnetExe @('build', 'CircleSwitch.slnx', '--disable-build-servers', '-nodeReuse:false', '-v:minimal')).Code
if ($code) { exit $code }

# 試用する exe。隔離 SDK の探索先は publish の時しか埋め込まれない
$code = (Start-Isolated $dotnetExe @('publish', 'src\CircleSwitch.App\CircleSwitch.App.csproj', '-c', 'Debug', '--no-build', '-o', 'publish\CircleSwitch', '-nodeReuse:false', '-v:minimal')).Code
if ($code -or $Task -eq 'build') { exit $code }

if ($Task -eq 'smoke') {
    $smoke = Join-Path $root 'tests\CircleSwitch.Smoke\bin\Debug\net10.0-windows\CircleSwitch.Smoke.dll'
    exit (Start-Isolated $dotnetExe @('exec', $smoke, $root)).Code
}

$code = (Start-Isolated $dotnetExe @('exec', (Join-Path $root 'tests\CircleSwitch.Tests\bin\Debug\net10.0-windows\CircleSwitch.Tests.dll'))).Code
if ($code -or $Task -eq 'test') { exit $code }

# ---- release: テストが通った後だけ ----
# 版は App の csproj が正（Directory.Build.props には置かない）
$csproj = Join-Path $root 'src\CircleSwitch.App\CircleSwitch.App.csproj'
$version = ([xml](Get-Content -LiteralPath $csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "App の csproj の <Version> が MAJOR.MINOR.PATCH ではない: '$version'" }

$releases = Join-Path $root 'Releases'
$full = Join-Path $releases "CircleSwitch-$version-full.nupkg"
# 既にある配布物は上書きしない（版を上げ忘れた再作成を防ぐ。作り直すなら旧い物を隔離してから）
if (Test-Path -LiteralPath $full) { throw "既にある: Releases\$(Split-Path $full -Leaf)。上書きしない（版を上げるか、旧い物を隔離してから再実行）" }
# 変更点は更新の知らせに埋め込まれる。無いと知らせの欄が空になる（CursorJump v1.4.2 の事故）
$notes = Join-Path $root "docs\release-notes\v$version.md"
if (-not (Test-Path -LiteralPath $notes)) { throw "変更点が無い: docs\release-notes\v$version.md を先に書く" }

# 作業フォルダは実行ごとに新しく作る（中身を消して使い回さない。古いものは不要になれば隔離する）
$work = Join-Path $cache ("release\{0}-{1:yyyyMMdd-HHmmss}" -f $version, (Get-Date))
$app = Join-Path $work 'CircleSwitch'
New-Item -ItemType Directory -Path $app | Out-Null
"作業フォルダ: $($work.Replace($root.TrimEnd('\'), '<root>'))"

# framework-dependent で publish し、探索先は csproj の Release 条件で runtime\ になる。.pdb は含めない
$code = (Start-Isolated $dotnetExe @('publish', $csproj, '-c', 'Release', '-o', $app, '-p:DebugType=none', '-p:DebugSymbols=false', '-nodeReuse:false', '-v:minimal')).Code
if ($code) { exit $code }

$pdb = @(Get-ChildItem -LiteralPath $app -Recurse -File -Filter '*.pdb')
if ($pdb.Count) { throw "配布物に .pdb が残っている: $($pdb.Name -join ', ')" }

# アプリが要求する共有フレームワーク（AspNetCore は使わないので入れない）
$config = Get-Content -LiteralPath (Join-Path $app 'CircleSwitch.App.runtimeconfig.json') -Raw | ConvertFrom-Json
$wanted = @(@($config.runtimeOptions.frameworks) + @($config.runtimeOptions.framework) | Where-Object { $_ })
if ('Microsoft.NETCore.App' -notin $wanted.name) {
    # WindowsDesktop は NETCore を前提にするので必ず入れる
    $wanted += [pscustomobject]@{ name = 'Microsoft.NETCore.App'; version = ($wanted | Select-Object -First 1).version }
}

# 要求版と MAJOR.MINOR が同じ中で最新の版を、隔離 SDK から選ぶ（apphost の既定の roll forward と同じ範囲）
function Select-Latest([string]$Dir, [string]$Requested) {
    $want = [version]$Requested
    $found = Get-ChildItem -LiteralPath $Dir -Directory |
        Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } |
        Where-Object { $v = [version]$_.Name; $v.Major -eq $want.Major -and $v.Minor -eq $want.Minor -and $v -ge $want } |
        Sort-Object { [version]$_.Name } | Select-Object -Last 1
    if (-not $found) { throw "隔離 SDK に $Requested と同系の版が無い: $Dir" }
    $found
}

$runtime = Join-Path $app 'runtime'
$netcore = $null
foreach ($f in $wanted) {
    if ($f.name -notin 'Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App') { throw "想定外の共有フレームワーク: $($f.name)" }
    $src = Select-Latest (Join-Path $sdk "shared\$($f.name)") $f.version
    $dst = Join-Path $runtime "shared\$($f.name)\$($src.Name)"
    New-Item -ItemType Directory -Force -Path (Split-Path $dst) | Out-Null
    Copy-Item -LiteralPath $src.FullName -Destination $dst -Recurse
    "同梱: $($f.name) $($src.Name)"
    if ($f.name -eq 'Microsoft.NETCore.App') { $netcore = $src.Name }
}

# hostfxr は NETCore と同じ版（無ければ止める。版のずれた組み合わせを配らない）
$fxr = Join-Path $sdk "host\fxr\$netcore"
if (-not (Test-Path -LiteralPath (Join-Path $fxr 'hostfxr.dll'))) { throw "隔離 SDK に hostfxr $netcore が無い" }
New-Item -ItemType Directory -Force -Path (Join-Path $runtime 'host\fxr') | Out-Null
Copy-Item -LiteralPath $fxr -Destination (Join-Path $runtime "host\fxr\$netcore") -Recurse
"同梱: hostfxr $netcore"

# .NET のライセンス文
foreach ($name in 'LICENSE.txt', 'ThirdPartyNotices.txt') {
    $file = Join-Path $sdk $name
    if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination (Join-Path $runtime $name) }
    else { Write-Warning ".dotnet\$name が無いので同梱しない" }
}

# インストーラー（Velopack）。vpk はこのフォルダの .config\dotnet-tools.json の版だけを使う（PC共通には入れない）。
# 取得先は NuGet.config の対応表で vpk に限る。版はアプリの Velopack と同じにそろえる
$code = (Start-Isolated $dotnetExe @('tool', 'restore')).Code
if ($code) { exit $code }
New-Item -ItemType Directory -Force -Path $releases | Out-Null
$code = (Start-Isolated $dotnetExe @('tool', 'run', 'vpk', '--',
    'pack', '--packId', 'CircleSwitch', '--packVersion', $version, '--packDir', $app,
    '--mainExe', 'CircleSwitch.App.exe', '--packTitle', 'CircleSwitch',
    '--icon', (Join-Path $root 'src\CircleSwitch.App\Assets\CircleSwitch.ico'),
    '--releaseNotes', $notes, '--outputDir', $releases)).Code
if ($code) { exit $code }

# GitHub のリリースへ上げる物（releases.win.json を忘れると更新が見つからない。CursorJump v1.4.3 の事故）
"作成（Releases\）:"
foreach ($file in Get-ChildItem -LiteralPath $releases -File | Where-Object { $_.Name -like "*$version*" -or $_.Name -in 'RELEASES', 'releases.win.json', 'assets.win.json', 'CircleSwitch-win-Setup.exe', 'CircleSwitch-win-Portable.zip' }) {
    '  {0}（{1:N1} MB）' -f $file.Name, ($file.Length / 1MB)
}
foreach ($must in 'releases.win.json', 'CircleSwitch-win-Setup.exe') {
    if (-not (Test-Path -LiteralPath (Join-Path $releases $must))) { throw "できていない: Releases\$must" }
}
exit 0
