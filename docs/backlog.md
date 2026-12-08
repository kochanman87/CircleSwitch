# 要検討・残作業

## 要検討

### GitHub Actions でリリースを作る（2026-12-08）

今はリリースを Windows の PC で `scripts/dev.ps1 release` して手で上げるしかない。
クラウドの作業環境（Linux）からはビルドもリリースもできない。

案:
- windows-latest でテスト → `dev.ps1 release` 相当 → GitHub のリリースを**下書き**で作る
- タグの push で動かす。実機で確かめてから手で「公開」する（承認の手順は残す）

決めること: タグの付け方、Velopack の取得（NuGet.config の対応表のまま使えるか）、下書きに上げるファイルの一覧（releases.win.json を必ず含める）

## 残作業

### 入力の監視の付け直し（2026-12-08、ブランチ ccr-c28eeb14-ccgzn2）

ドック接続で画面を3枚にした後、Shift で円が出なくなった（再起動で直った）対策。Windows ではまだビルドしていない。

1. `scripts/dev.ps1 test`（HookWatchTests を含む）
2. 起動したまま、ドックを外す → つなぐ を何回か。Shift で円が出るか
3. 動作状況に「入力の監視に入力が届いていなかったため、付け直した」が出れば、原因はフックが外されたことで確定
4. 問題なければ版を上げ、docs/release-notes を書いて `scripts/dev.ps1 release`
