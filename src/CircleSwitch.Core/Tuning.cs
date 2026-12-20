namespace CircleSwitch.Core;

/// <summary>
/// 仮に置いた値はここだけに集める。変えたら「いつ・何を理由に」をその値の上に追記する。
/// </summary>
public static class Tuning
{
    // 2026-11-22: 操作試作 v2 の体感用初期値をそのまま採用。段階1の実操作で見直す。
    // 2026-11-23: ホイールの長押しを廃止し、呼び出しキー専用になった。
    public const int HoldMilliseconds = 350;

    // 2026-12-20: 他のアプリが作ったキーの押下（PowerToys の割り当て等）を「押されている」と数える長さ。
    // 押したままの割り当てキーは自動連打のたびに作り直されるので、Windows の既定の連打開始（約500ms）に合わせた。
    // 離しが来ないまま残った押下（英数キーを Tab に割り当てた時の Tab）は、これを過ぎたら数えない。
    public const int InjectedHeldMilliseconds = 500;

    // 2026-11-22: 長押し判定の時計。Windows の既定のタイマー刻み（約15.6ms）に合わせた。
    public const int PollMilliseconds = 15;

    // 2026-11-22 段階2: 円全体（中央の取消も含む）の倍率。100 は実操作で「若干大きい。取消から出るまでが遠い」
    // → ユーザー指定で25%縮小。％での設定化は段階4。
    public const int RingScalePercent = 75;

    // 2026-11-22 段階2: 倍率100%での円の半径（DIP）。14枠でもアイコンが重ならず、1080pの縦に2つ分入る大きさ。実操作で見直す。
    public const double RingOuterDip = 190;

    // 2026-11-22 段階2: 倍率100%での中央（取消・素通し）の半径（DIP）。アプリ名が2行入る大きさ。
    public const double RingInnerDip = 66;

    // 2026-11-22 段階2: 倍率100%でのアイコンの表示寸法（DIP）。狭い枠（8枠時）は隣に触れないよう小さくする。
    public const double IconDip = 52, IconSmallDip = 42;

    // 2026-11-22 段階2: Windows から借りるアイコンの画素数。200% の画面でもぼけない大きさ。
    public const int IconPixels = 128;

    // 2026-11-22 段階2: 上の最大枠数の初期値。6→8 に詰めるのはユーザー合意。段階4で 6／7／8 を設定可に。
    // 2026-11-25: 上はいつもこの数の枠で出す仕様になった（ユーザー決定「案 A」）。
    // 同日ユーザー決定で初期値を 8→6 に（8枠固定だと1枠が狭く、アイコンがいつも小さくなるため）。
    public const int TopMaxSlots = 6;

    // 2026-11-24: 下の最大枠数の初期値と設定幅（ユーザー承認の仕様変更）。
    // 初期値6: それまでの固定の枠数（使い慣れた並びを変えない）。
    // 下限1: 0枠では登録の置き場が無い。上限12: 仮の値（下半分 180° を12で割ると15°。アイコンが押せる幅の見込み、実寸は未確認）。
    public const int BottomMaxSlots = 6, BottomMinSlots = 1, BottomMostSlots = 12;

    // 2026-11-25: アイコンの一辺を「枠に内接する円の直径」のこの割合までにする（RingShape.IconSize）。
    // 四角いアイコンの角まで必ず枠に収まるよう、1/√2≒0.71 より少し小さい値（向きに依らず角が内接円の内側に入る）。
    // 6枠（30°）で約48、8枠で約35、12枠で約23（いずれも倍率100%・中央100%）。見た目で見直す。
    // （旧 NarrowIconFill=0.9: 弧の長さ基準で、12枠で角がはみ出した。0.8 でも角がわずかに出ることをテストで確認）
    public const double IconFitFill = 0.7;

    // 2026-11-24: 下の角度の決め方の初期値（ユーザー承認）。固定角度は従来と同じ見た目。
    public const BottomAngleMode DefaultBottomAngle = BottomAngleMode.Fixed;

    // 2026-11-22 段階2: 画面端で移したカーソルを「動かしていない」と見なす幅（物理px）。手ぶれ分。
    public const int StillPixels = 4;

    // 2026-11-22: キーを離した入力が元のアプリへ届いてから前面化するための待ち上限。
    public const int ReleaseWaitMilliseconds = 100;

    // 2026-11-22: 最小化の解除・前面化の成否を見届ける上限。応答しないアプリで長く待たないため。
    public const int ActivationWaitMilliseconds = 800;

    // 2026-11-22: 起動したアプリの窓を待つ上限。常駐だけして窓を出さないアプリを待ち続けないため。
    public const int LaunchWaitMilliseconds = 8000;

    // 2026-11-23: 起動したアプリの窓が出たら、表示中の円の色・状態を変える。そのために見張る上限。
    // 前面化の待ち（8秒）より遅い大きなアプリもあるので長め。見張るのは起動した物だけ、窓を読むのは円の表示中だけ。
    public const int OpenWatchMilliseconds = 60000;

    public const int WaitStepMilliseconds = 20;

    // 2026-11-22 右クリック最小化: 右ボタンより先に Shift を離した時、円を残して離しを待つ上限。
    // 離しは普通すぐ来る。届かなかった時（確認画面・ロック画面等）に円を残し続けないため。
    public const int RightReleaseWaitMilliseconds = 5000;

    // 2026-11-22 段階3: 隣の枠を横切る間、外周を開いたままにする猶予。止まればこの時間で隣に切り替わる。
    // 斜めに子へ向かう途中の一瞬の横切りを許し、隣を選ぶ時に待たされたと感じない長さ。実操作で見直す。
    public const int BranchGraceMilliseconds = 150;

    // 2026-11-22 段階3: 外周の手ぶれとみなす移動（物理px）。
    public const int BranchJitterPixels = 3;

    // 2026-11-22 段階3: 外周の並びの初期値（ユーザー合意）。設定化は段階4。
    public const BranchSort DefaultBranchSort = BranchSort.Name;

    // 2026-11-22 段階3: 外周が現れる動き。目で追え、選ぶのを待たせない長さ。Windows のアニメ無効時は出さない。
    public const int BranchAnimationMilliseconds = 110;

    // 2026-11-22 段階4: 長押し時間の設定幅。150未満は大文字入力で出てしまい、1500超は待てない。実操作で見直す。
    public const int HoldMinMilliseconds = 150, HoldMaxMilliseconds = 1500;

    // 2026-11-22 段階4: 円全体の設定幅（標準＝100）。下は 8枠のアイコンが押せる限度、上は 1080p の縦に収まる限度の見込み。
    public const int RingMinPercent = 60, RingMaxPercent = 160;

    // 2026-11-22 段階4: 中央の設定幅（標準＝100）。下は名前が読める限度、上はアイコンに触れない限度。
    public const int CentreMinPercent = 70, CentreMaxPercent = 140;

    // 2026-11-22 段階4: ドラッグと見なす移動（DIP、画面と円の倍率を掛ける）。押した枠を出ることも条件なので小さめ。
    public const double DragDip = 10;

    // 2026-11-22: 設定のスライダー・数字を、保存ボタン無しで反映するまでの待ち（ユーザー要望で即時反映に）。
    // 動かしている間の毎目盛りでは保存せず、手を止めたらすぐ変わったと感じる長さ。
    public const int SettingsApplyDelayMilliseconds = 300;

    // 2026-11-22 ホイール長押し: 待ちの間にこれより動いたら、長押しでなくドラッグとして下へ返す（物理px）。
    // ボタンを押し込む時の手ぶれ（数px）は許し、視点移動・自動スクロールは待たせない。実操作で見直す。
    public const int WheelHoldMovePixels = 8;

    // 2026-11-22 ホイール長押し: 離しが見えない状況（管理者の窓・確認画面）がこれだけ続いたら諦める。
    // 前面が切り替わる一瞬に読めないことがあり（検査で1回発生、原因未特定）、その1回で円を消さないため。
    public const int ReleaseUnseenMilliseconds = 500;

    // 2026-11-22 ホイールのダブルクリック: 2回目を待つ上限（Windows の設定の方が短ければそちら）。
    // 普通のホイールクリックがこの分遅れて届くので、Windows 既定の500ではなく CursorJump の連打判定と同じ値。実操作で見直す。
    // 2026-11-23: 設定ファイル（AppSettings.WheelDoubleClickMilliseconds）で変えられるようにした。これはその既定値。
    public const int WheelDoubleClickMilliseconds = 350;

    // 2026-11-23 ホイールのダブルクリックの待ちの設定幅（設定ファイルでだけ変える。暫定）。
    // 下: これより短いと手で2回押すのが間に合わない見込み（未計測）。
    // 上: 普通のホイールクリックがこの分遅れて届くので、1秒を超える遅れは許さない。
    // どちらも Windows のダブルクリック時間の方が短ければ、そちらが効く（InputHooks.PressWheel）。
    public const int WheelDoubleClickMinMilliseconds = 150, WheelDoubleClickMaxMilliseconds = 1000;

    // 2026-11-23 設定画面の作り直し: 動作の記録を残す行数。12行では数分前の「開かない」まで遡れなかった。
    public const int KeptLogLines = 300;

    // 2026-11-26 保存の置き換えが一時的に断られた時のやり直し（JsonStore.ReplaceWithRetry）。
    // 実測では 20ms 後の1回目で7回とも成功。余裕を見て3回まで（最悪 60ms 画面スレッドが待つ。断られた時だけ）。
    public const int SaveRetryCount = 3, SaveRetryDelayMilliseconds = 20;

    // 2026-12-08 入力の監視の見張り（HookWatch）。ドック接続で画面を増やした後に Shift で円が出なくなった（再起動で直った）。
    // 確かめる間隔と、入力がフックに届くまでの猶予。猶予は普段の遅れ（数ms）より十分長く、Windows が外す上限（1秒）より短い。
    // 「届いていない」が2回続いたら付け直す（管理者の窓から戻った直後など、一時的に見えなかっただけの時に付け直さない）。
    // 気付くまで、外された後の最初の入力から1〜2秒。付け直しても入力は失わない（同じスレッドで付けてから外す）。
    public const int HookCheckMilliseconds = 500, HookGraceMilliseconds = 300, HookMisses = 2;

    // 2026-12-08 呼び出しキーの2回押し（ユーザー指示）。仮の値で、実操作で見直す。
    // Tap: 1回目を「短く押した」と見なす上限。「両方」では長押しの時間を超えると先に長押しで開くので、実際はその短い方。
    // Gap: 1回目を離してから2回目を押すまでの上限。ホイールのダブルクリックの初期値と同じ。
    public const int DoublePressTapMilliseconds = 300, DoublePressGapMilliseconds = 350;

    // 2026-12-08 付け直しを動作状況に書く間隔の下限。見えない入力を作る物が常にある環境で、記録を埋めない。
    public const int HookNoticeMilliseconds = 60000;
}
