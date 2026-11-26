# サークルスイッチ（CircleSwitch）

キーの長押し（初期値は Shift）か、ホイールボタンのダブルクリック（設定で使う時）で、カーソルの所に円形のアプリ切替を出す Windows 常駐アプリです。呼び出す、方向を選ぶ、離す、の1動作でアプリを切り替えます。

## 主な機能

- 上半分は起動中のアプリ。自動で並び、位置は固定（閉じるまで動きません）。
- 同じアプリの窓が複数あると、外周に窓が広がります。
- 下半分は登録したアプリ。未起動なら選ぶと起動します。
- 右クリックで最小化、ホイールクリックで閉じる。
- アイコンをドラッグして、位置の入れ替えや登録ができます。
- 並びは仮想デスクトップごとに記憶します。
- ダーク／ライトの切り替え、日本語／英語に対応。

## 動作環境

- Windows 10 / 11（64bit）
- .NET は同梱しているので、別途インストールは不要です。

## 導入

1. Releases から `CircleSwitch-<版>-win-x64.zip` を取得します。
2. 好きな場所に展開します。
3. `CircleSwitch/CircleSwitch.App.exe` を起動します。
4. 右下（通知領域）にアイコンが出ます。設定はそのアイコンから開きます。

Windows 起動時に自動で開始したい場合は、設定の「全般」で自動起動をオンにします。

## 使い方

- Shift を長押しすると、カーソルの所に円が出ます。キーと長押しの時間は、設定の「アプリ設定」で変えられます。
- 「マウス: ホイールボタンのダブルクリック」を「使う」にすると、ダブルクリックでも出せます（初期値は「使わない」）。
- アプリの上でキーを離すと、そのアプリに切り替わります。左クリックでも切り替わります。
- 右クリックで最小化（もう一度選ぶと元に戻る）、ホイールクリックでその窓を閉じます。
- アイコンを別の枠へドラッグして離すと、位置を入れ替えます。
- 下半分は登録したアプリの場所です。「+」を押すと、起動中のアプリから登録できます。
- 外周の窓が9個以上のときは、ホイールで送ります。
- 円は、キーを離す、中央を押す、円の外をクリックのいずれかで閉じます。中央で離すか、円の外で離すと取消です。
- ダブルクリックで開いた円は、アプリを左クリックすると切り替えて閉じます。

設定画面の左の項目は「アプリ設定」「全般」「ヘルプ」です。

## 制限

- 管理者権限で動いているアプリが前面にある間は、呼び出しキーを検知できません。対応しない方針です。
- ホイールのダブルクリックを使う設定では、1回目のクリックを、2回目が無いと分かるまで少し預かります。そのため普通のホイールクリックが遅れます。

## アンインストール

1. 設定の「全般」で自動起動をオフにします。
2. 通知領域のアイコンから終了します。
3. 展開したフォルダを削除します。

設定は `%APPDATA%\CircleSwitch` にあります。不要なら手で削除してください。

## 開発者向け

PowerShell 7 で、リポジトリの直下から実行します。

```
./scripts/dev.ps1 test      # ビルド＋自動テスト
./scripts/dev.ps1 build     # ビルドと試用 exe の作成
./scripts/dev.ps1 release   # 配布物の作成
```

.NET SDK はリポジトリ内の `.dotnet/` に隔離して使います。詳細は `scripts/dev.ps1` を参照してください。

## ライセンス

MIT License（[LICENSE](LICENSE)）。同梱の .NET ランタイムは、そのライセンス（`runtime/LICENSE.txt`・`runtime/ThirdPartyNotices.txt`）に従います。

---

## English summary

CircleSwitch is a resident Windows app that shows a circular app switcher at the cursor. Hold a key (Shift by default), or double-click the wheel button if you turn that on, then release over an app to switch to it.

- Upper half: running apps, placed automatically with fixed positions. Multiple windows of one app open as an outer ring.
- Lower half: registered apps; selecting one that is not running launches it.
- Right-click minimizes, middle-click closes, drag icons to rearrange. Layout is kept per virtual desktop.
- Dark/light themes, Japanese/English UI.

Requirements: Windows 10 / 11 (64-bit). .NET is bundled.

Install: download `CircleSwitch-<version>-win-x64.zip` from Releases, extract it anywhere, run `CircleSwitch/CircleSwitch.App.exe`. Settings open from the tray icon; autostart is under General.

Limitation: while an app running as administrator is in the foreground, the trigger key is not detected.

Uninstall: turn off autostart, exit the app, delete the folder. Settings live in `%APPDATA%\CircleSwitch`.

License: MIT (see LICENSE). The bundled .NET runtime is under its own license (`runtime/LICENSE.txt`).
