<img src="docs/images/icon.png" width="64" height="64" alt="">

# サークルスイッチ（CircleSwitch）

キーの長押しで、カーソルの所に円形のアプリ切替を出す常駐アプリです。

[English](#english)

## 機能

- 円の上半分は起動中のアプリ、下半分は登録したアプリ（未起動なら選ぶと起動）
- 同じアプリの窓が複数あると、外周に窓が並ぶ
- 円の上で右クリックは最小化、ホイールクリックは窓を閉じる、ドラッグは並べ替え・登録
- 呼び出しはキーの長押し（Shift・Ctrl・Alt）、ホイールボタンのダブルクリック、戻る・進むボタンの長押し
- 並びは仮想デスクトップごとに保存
- ダーク／ライト、日本語／英語

## 動作環境

Windows 10 / 11（64bit）。.NET は同梱。

## 導入

[Releases](../../releases) から取得します。

- `CircleSwitch-win-Setup.exe`: インストーラー。自動更新あり。
- `CircleSwitch-win-Portable.zip`: 持ち運び版。展開して `CircleSwitch.exe` を起動。自動更新なし。

設定は通知領域のアイコンから開きます。

## 使い方

1. Shift を長押しすると円が出る
2. アプリの上でキーを離すと切り替わる（左クリックでも可）
3. 中央か円の外で離すと取消

## 制限

- 管理者権限のアプリが前面にある間は、呼び出しキーを検知できません。
- ホイールボタンのダブルクリック、または戻る・進むボタンの長押しを使う設定では、そのボタンの通常の動作が少し遅れます。

## 通信

インストーラー版が起動時に GitHub で新しい版を確認します（設定でオフにできます）。それ以外の通信はしません。

## アンインストール

- インストーラー版: Windows の「設定」→「アプリ」から削除
- 持ち運び版: 終了してフォルダを削除

設定ファイル（`%APPDATA%\CircleSwitch`）は残ります。

## 開発

PowerShell 7 で、リポジトリの直下から実行します。

```powershell
./scripts/dev.ps1 test      # ビルドと自動テスト
./scripts/dev.ps1 build     # 試用 exe の作成
./scripts/dev.ps1 release   # インストーラーの作成
```

## ライセンス

MIT（[LICENSE](LICENSE)）。同梱の .NET ランタイムはそのライセンスに従います。

---

<a id="english"></a>

## English

A tray app that shows a circular app switcher at the mouse cursor while you hold a key.

- Upper half: running apps. Lower half: registered apps (launched if not running).
- Right-click minimizes, middle-click closes, drag to rearrange.
- Open by holding Shift / Ctrl / Alt, double-clicking the wheel button, or holding Back / Forward.

Download `CircleSwitch-win-Setup.exe` (auto-update) or `CircleSwitch-win-Portable.zip` from [Releases](../../releases). Windows 10 / 11, 64-bit. .NET is bundled.

The installed version checks GitHub for updates at startup (can be turned off). No other network access.

License: MIT.
