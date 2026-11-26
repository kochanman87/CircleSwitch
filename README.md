<p align="center">
  <img src="docs/images/icon.png" width="96" height="96" alt="サークルスイッチのアイコン">
</p>

<h1 align="center">サークルスイッチ（CircleSwitch）</h1>

<p align="center">
  カーソルの所に円形のアプリ切替を出す、Windows の常駐アプリ<br>
  <a href="#english">English</a>
</p>

---

キーを長押しすると、マウスカーソルの所にアプリが円形に並びます。使いたいアプリの方へカーソルを動かしてキーを離せば、そのアプリに切り替わります。

Alt+Tab のように一覧を順番に送る必要はありません。アプリの位置は固定なので、慣れると方向だけで選べます。

## 目次

- [主な機能](#主な機能)
- [動作環境](#動作環境)
- [導入](#導入)
- [使い方](#使い方)
- [設定](#設定)
- [自動更新と通信](#自動更新と通信)
- [制限](#制限)
- [アンインストール](#アンインストール)
- [開発者向け](#開発者向け)
- [ライセンス](#ライセンス)

## 主な機能

| | |
|---|---|
| 円の上半分 | 起動中のアプリ。自動で並び、位置はアプリを閉じるまで動きません |
| 円の下半分 | 登録したアプリ。起動していなければ、選ぶと起動します |
| 外周 | 同じアプリの窓が複数あると、そのアプリの外側に窓の一覧が広がります |
| その場の操作 | 右クリックで最小化、ホイールクリックで窓を閉じる、ドラッグで並べ替え・登録 |
| 呼び出し方 | キーの長押し（Shift・Ctrl・Alt。左右の指定も可）、ホイールボタンのダブルクリック、戻る・進むボタンの長押し |
| 並びの記憶 | 仮想デスクトップごとに覚えます |
| 表示 | ダーク／ライト、日本語／英語 |

## 動作環境

- Windows 10 / 11（64bit）
- .NET は同梱しているので、別にインストールする必要はありません。

## 導入

[Releases](../../releases) から、次のどちらかを取得します。

| 種類 | ファイル | 自動更新 |
|---|---|---|
| インストーラー（おすすめ） | `CircleSwitch-win-Setup.exe` | あり |
| 持ち運び版 | `CircleSwitch-win-Portable.zip` | なし |

- **インストーラー**: 実行すると、手順に沿って入ります。
- **持ち運び版**: 好きな場所に展開して、中の `CircleSwitch.exe` を起動します。

起動すると、画面右下の通知領域にアイコンが出ます。設定はこのアイコンから開きます（ダブルクリック、または右クリック →「設定」）。

Windows の起動時に自動で開始したい場合は、設定の「全般」で自動起動をオンにします。

## 使い方

### 開く・選ぶ

1. Shift を長押しすると、カーソルの所に円が出ます。
2. 使いたいアプリの上へカーソルを動かします。
3. キーを離すと、そのアプリに切り替わります。左クリックでも切り替わります。

### 円の上でできること

- **右クリック**: そのアプリの窓を最小化します。もう一度選ぶと元に戻ります。
- **ホイールクリック**: その窓を閉じます（× を押したのと同じです）。
- **ドラッグ**: アイコンを別の枠へ動かすと、位置を入れ替えます。
- **「+」**: 下半分の空き枠にある「+」から、起動中のアプリを登録できます。
- **外周の送り**: 外周の窓が9個以上あるときは、ホイールで送ります。

### 閉じる・取り消す

- キーを離す、中央を押す、円の外をクリックする、のどれかで閉じます。
- 中央か円の外でキーを離すと、何もせずに閉じます（取消）。
- ホイールボタンのダブルクリックで開いた円は、アプリを左クリックすると、切り替えてから閉じます。

## 設定

設定画面の左の項目は「アプリ設定」「全般」「ヘルプ」の3つです。

- **アプリ設定**: 呼び出しキーと長押しの時間、マウスでの呼び出し方（ホイールボタンのダブルクリック／戻る・進むボタンの長押し）、円の枠の数と大きさ、起動中のアプリの一覧。
- **全般**: 自動起動、全画面のアプリの上で出すか、テーマ、言語、更新の確認、円に出さないアプリ。
- **ヘルプ**: 操作のアニメーション付きの説明。

マウスでの呼び出しは、どちらも初めは「使わない」になっています。戻る・進むボタンは、短く押したときは今までどおり戻る・進むとして働きます。

設定は `%APPDATA%\CircleSwitch` に保存されます。

## 自動更新と通信

- インストーラーで入れた版は、起動時に GitHub のこのリポジトリで新しい版を確認し、あれば知らせます。確認は設定の「全般」でオフにできます。「今すぐ確認」もあります。
- このアプリのコードが通信するのは、この更新の確認だけです。操作の内容や設定を外へ送ることはありません。
- 持ち運び版は、更新を確認しません。

## 制限

- 管理者権限で動いているアプリが前面にある間は、呼び出しキーを検知できません（Windows の仕組みによるもので、対応しない方針です）。
- ホイールボタンのダブルクリックを使う設定では、1回目のクリックを、2回目が来ないと分かるまで少し預かります。そのため、普通のホイールクリックが少し遅れます。戻る・進むボタンの長押しを使う設定でも、そのボタンは同じように少し遅れます。

## アンインストール

- **インストーラーで入れた場合**: Windows の「設定」→「アプリ」から CircleSwitch をアンインストールします。
- **持ち運び版の場合**: 設定の「全般」で自動起動をオフにし、通知領域のアイコンから終了して、展開したフォルダを削除します。

設定（`%APPDATA%\CircleSwitch`）はどちらの場合も残ります。不要なら手で削除してください。

## 開発者向け

C# / WPF / .NET 10。PowerShell 7 で、リポジトリの直下から実行します。

```powershell
./scripts/dev.ps1 test      # ビルド＋自動テスト
./scripts/dev.ps1 build     # ビルドと試用 exe の作成（publish/CircleSwitch/）
./scripts/dev.ps1 release   # インストーラーと更新用の一式の作成（Releases/）
./scripts/make-icon.ps1     # アプリのアイコンの作り直し
```

- .NET SDK は、PC 共通の物は使わず、リポジトリ内の `.dotnet/` に隔離して使います。詳しくは `scripts/dev.ps1` を参照してください。
- 外部のパッケージは [Velopack](https://github.com/velopack/velopack)（インストーラーと自動更新）だけです。
- 構成: `src/CircleSwitch.Core`（判定・配置・保存。Windows に依存しない）、`src/CircleSwitch.App`（Win32・WPF・常駐）、`tests/`（自動テスト）。
- 変更点は [docs/release-notes](docs/release-notes) にあります。

## ライセンス

MIT License（[LICENSE](LICENSE)）。同梱の .NET ランタイムは、そのライセンス（`runtime/LICENSE.txt`・`runtime/ThirdPartyNotices.txt`）に従います。

---

<a id="english"></a>

## English

CircleSwitch is a resident Windows app that shows a circular app switcher right at your mouse cursor. Hold a key, move toward an app, and release to switch to it. App positions stay fixed, so with practice you pick apps by direction alone.

### Features

- **Upper half**: running apps, placed automatically. Positions stay put until the app closes.
- **Lower half**: registered apps. Selecting one that isn't running launches it.
- **Outer ring**: when an app has several windows, they fan out around it.
- **On the circle**: right-click minimizes, middle-click closes the window, drag icons to rearrange or register.
- **Ways to open**: hold Shift, Ctrl or Alt (either side or a specific side), double-click the wheel button, or hold the Back / Forward mouse button.
- Layout is remembered per virtual desktop. Dark / light themes, Japanese / English UI.

### Requirements

Windows 10 / 11 (64-bit). .NET is bundled.

### Install

Download one of these from [Releases](../../releases):

- `CircleSwitch-win-Setup.exe`: the installer (recommended). Includes automatic update checks.
- `CircleSwitch-win-Portable.zip`: the portable version. Extract it anywhere and run `CircleSwitch.exe`. No update checks.

The tray icon opens Settings. Autostart is under General.

### Updates and network

The installed version checks this GitHub repository for a newer version at startup and tells you if one exists. You can turn this off under General. Apart from this check, the app's code makes no network requests.

### Limitations

- While an app running as administrator is in the foreground, the trigger key isn't detected.
- With wheel double-click enabled, a single wheel click is held briefly until it's clear no second click is coming. The same applies to the Back / Forward button when you use it to open the circle.

### Uninstall

- Installer: uninstall CircleSwitch from Windows Settings → Apps.
- Portable: turn off autostart, exit from the tray icon, then delete the folder.

Settings live in `%APPDATA%\CircleSwitch` and aren't removed automatically.

### License

MIT (see [LICENSE](LICENSE)). The bundled .NET runtime is under its own license (`runtime/LICENSE.txt`).
