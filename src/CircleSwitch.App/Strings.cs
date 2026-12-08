using System.Globalization;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>画面に出す文言はここだけ。日本語と英語を持ち、Use で切り替える。</summary>
internal static class Strings
{
    private static bool _ja = OsIsJapanese();

    private static bool OsIsJapanese() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ja", System.StringComparison.OrdinalIgnoreCase);

    private static string T(string ja, string en) => _ja ? ja : en;

    /// <summary>Auto は OS の表示言語が日本語なら日本語、それ以外は英語。</summary>
    internal static void Use(UiLanguage language) => _ja = language switch
    {
        UiLanguage.Japanese => true,
        UiLanguage.English => false,
        _ => OsIsJapanese(),
    };

    // ---- 全体 ----
    internal static string ProductName => T("サークルスイッチ", "CircleSwitch");
    internal static string StatusTitle => T("サークルスイッチ 動作状況", "CircleSwitch Status");
    internal static string PopupTitle => T("アプリ切り替え 候補", "CircleSwitch Candidates");
    internal static string LabelTitle => T("アプリ切り替え 名前", "CircleSwitch Name");
    internal static string BranchTitle => T("アプリ切り替え 外周", "CircleSwitch Outer Ring");
    internal static string Running => T("動作中", "Running");
    internal static string HowTo => T(
        "Shift を長押しすると、カーソルの所に円が出ます。\n" +
        "長押しするキーと時間は「アプリ設定」で変えられます。\n" +
        "「アプリ設定」でマウスを「使う」にすると、ホイールボタンのダブルクリックでも出せます。\n" +
        "アプリの上でキーを離すと、そのアプリに切り替わります。\n" +
        "アプリを左クリックしても切り替わります。キーで開いた円は出たままです。\n" +
        "ダブルクリックで開いた円は、アプリを左クリックすると切り替えて閉じます。\n" +
        "同じアプリの窓が複数ある時は、外周に広がります。\n" +
        "外周の窓が9個以上なら、ホイールで送ります。\n" +
        "右クリックで最小化し、もう一度選ぶと元に戻ります。\n" +
        "ホイールクリックで、その窓を閉じます。\n" +
        "アイコンをドラッグして別の枠で離すと、位置を入れ替えます。\n" +
        "下半分は登録したアプリの場所です。「+」を押すと、起動中のアプリから登録できます。\n" +
        "下の枠の幅が「登録数に合わせる」の時は「+」が出ません。「アプリ設定」から登録します。\n" +
        "円はキーを離す・中央を押す・円の外をクリックすると閉じます。",
        "Hold Shift and the circle appears at the cursor.\n" +
        "Change the key and the hold time under App settings.\n" +
        "Set Mouse to Use under App settings to open it with a wheel-button double-click too.\n" +
        "Release the key over an app to switch to it.\n" +
        "Left-clicking an app also switches. A circle opened by the key stays open.\n" +
        "A circle opened by a double-click switches and closes when you left-click an app.\n" +
        "An app with several windows opens an outer ring.\n" +
        "With 9 or more windows there, use the wheel to page.\n" +
        "Right-click to minimize; choose it again to restore.\n" +
        "Middle-click to close that window.\n" +
        "Drag an icon onto another slot to swap their positions.\n" +
        "The lower half holds your registered apps. Click a + to add a running app.\n" +
        "With \"Fit to apps\" there is no +. Register under App settings.\n" +
        "The circle closes when you release the key, press the centre, or click outside.");
    internal static string ExitHint => T(
        "この窓を閉じても動き続けます。終了するには、タスクバー右下のアイコンを右クリックして「終了」を選びます。",
        "Closing this window keeps the app running. To quit, right-click the tray icon and choose Exit.");
    internal static string Exit => T("終了", "Exit");
    internal static string LogLabel => T("直近の動き（保存しません）", "Recent activity (not saved)");
    internal static string CursorNotMoved => T("カーソルを円の中心へ移せなかった", "Couldn't move the cursor to the centre");
    internal static string EmptySlot => T("空き", "Empty");
    internal static string Page(int page, int pages) => $"{page + 1}/{pages}";
    internal static string Unregistered => T("未登録", "Not set");
    internal static string ActionSwitch => T("切替", "Switch");
    internal static string ActionLaunch => T("起動", "Launch");
    /// <summary>窓が1つのアプリで、題名の下に出す行（「Excel ・ 切替」）。</summary>
    internal static string AppAndAction(string app, string action) => $"{app} ・ {action}";
    internal static string NotRunning => T("未起動・選ぶと起動", "Not running - choose to launch");
    internal static string Notepad => T("メモ帳", "Notepad");
    internal static string Paint => T("ペイント", "Paint");
    internal static string AlreadyRunning => T(
        "既に起動しています。タスクバー右下のアイコンから設定や終了ができます。",
        "Already running. Use the tray icon to open Settings or exit.");
    internal static string StartFailed => T("開始できませんでした。", "Couldn't start.");
    internal static string StoppedByError => T(
        "問題が起きたため終了しました（入力は元どおりです）。",
        "Stopped because of a problem (your input is back to normal).");

    // ---- ログ ----
    internal static string WindowCount(int count) => T($"{count} 窓", count == 1 ? "1 window" : $"{count} windows");
    internal static string Shown(int apps, long readMs, long drawMs) => T(
        $"表示: {apps} アプリ（一覧 {readMs}ms＋描画 {drawMs}ms）",
        $"Shown: {apps} apps (list {readMs} ms + draw {drawMs} ms)");
    internal static string Cancelled => T("取消", "Cancelled");
    internal static string InputRehooked => T(
        "入力の監視に入力が届いていなかったため、付け直した",
        "Input wasn't reaching the input monitor; reattached it");
    internal static string Switched(string app) => T($"切替: {app}", $"Switched: {app}");
    internal static string SwitchFailed(string app, ActivationResult result) => result switch
    {
        ActivationResult.Gone => T($"失敗: {app}（窓が閉じていた）", $"Failed: {app} (window was closed)"),
        ActivationResult.NotResponding => T($"失敗: {app}（応答なし）", $"Failed: {app} (not responding)"),
        _ => T($"失敗: {app}（Windows が前面化を許可しなかった）", $"Failed: {app} (Windows didn't allow it)"),
    };
    internal static string Launched(string app) => T($"起動: {app}", $"Launched: {app}");
    internal static string LaunchedBehind(string app) => T($"起動: {app}（前面化はしなかった）", $"Launched: {app} (not brought to front)");
    internal static string AllCloseRequested => T("閉じる指示済み", "Close requested");
    internal static string Remaining(int count) => T($"残り {count} 窓", count == 1 ? "1 left" : $"{count} left");
    internal static string CloseRequested(string app) => T($"閉じる: {app}", $"Closing: {app}");
    internal static string CloseNotSent(string app, CloseResult result) => result switch
    {
        CloseResult.Busy => T($"閉じられない: {app}（確認画面などを開いている）", $"Can't close: {app} (a dialog is open)"),
        CloseResult.Gone => T($"既に閉じていた: {app}", $"Already closed: {app}"),
        _ => T($"閉じられない: {app}（Windows が許可しなかった）", $"Can't close: {app} (Windows didn't allow it)"),
    };
    internal static string MinimizedState => T("最小化中", "Minimized");
    internal static string Minimized(string app) => T($"最小化: {app}", $"Minimized: {app}");
    internal static string MinimizeFailed(string app) => T(
        $"最小化できない: {app}（Windows が許可しなかった）",
        $"Can't minimize: {app} (Windows didn't allow it)");
    /// <summary>扱いの記録。戻る・進むボタンの物は頭の「ホイール」をそのボタンの名前にする。</summary>
    internal static string Wheel(WheelNote note, int button)
    {
        string text = Wheel(note);
        string name = button switch
        {
            SideButtons.BackKey => T("戻るボタン", "Back button"),
            SideButtons.ForwardKey => T("進むボタン", "Forward button"),
            _ => "",
        };
        if (name == "") return text;
        int colon = text.IndexOf(':');
        return name + text[colon..];
    }

    internal static string Wheel(WheelNote note) => note switch
    {
        WheelNote.Opened => T("ホイール: 開いた", "Wheel: opened"),
        WheelNote.Clicked => T("ホイール: 普通のクリックとして渡した", "Wheel: passed on as a click"),
        WheelNote.Moved => T("ホイール: 開かない（押している間に動いた）", "Wheel: not opened (the mouse moved)"),
        WheelNote.OtherInput => T("ホイール: 開かない（途中で他のキー・ボタン）", "Wheel: not opened (another key or button)"),
        WheelNote.Scrolled => T("ホイール: 開かない（途中でホイールが回った）", "Wheel: not opened (the wheel turned)"),
        WheelNote.OtherHeld => T("ホイール: 開かない（他のキー・ボタンが押されている）", "Wheel: not opened (something else is held)"),
        WheelNote.Busy => T("ホイール: 開かない（呼び出しキーの判定中）", "Wheel: not opened (trigger key in progress)"),
        WheelNote.CannotReach => T("ホイール: 開かない（管理者の窓などの上）", "Wheel: not opened (over an elevated window)"),
        WheelNote.Suppressed => T("ホイール: 開かない（全画面か除外アプリが前面）", "Wheel: not opened (full screen or excluded app)"),
        _ => T("ホイール: 離しが届かず中止", "Wheel: stopped (release not received)"),
    };
    internal static string Error(string kind) => T($"エラー: {kind}", $"Error: {kind}");

    // ---- ドラッグ入替・保存 ----
    internal static string DragSwap => T("ここで離すと入れ替え", "Release to swap");
    internal static string DragBlocked => T("ここには移せない", "Can't move here");
    internal static string DragCancel => T("離すと元のまま", "Release to leave as is");
    internal static string DragPin => T("ここで離すと登録", "Release to pin here");
    internal static string DragUnpin => T("ここで離すと登録を外して移す", "Release to unpin and move here");
    internal static string Unpinned(string app) => T($"登録を外した: {app}", $"Unpinned: {app}");
    internal static string Swapped(string app) => T($"入れ替え: {app}", $"Swapped: {app}");
    internal static string SaveFailed => T("保存できなかった", "Couldn't save");
    internal static string SettingsBroken => T(
        "設定を読めなかったため初期値で起動。次に保存する時、元のファイルは別名で残す",
        "Settings couldn't be read, so defaults are in use. On the next save, the old file is kept under another name");
    internal static string SettingsTooNew => T(
        "新しい版の設定のため読めない。上書きしない",
        "These settings are from a newer version and can't be read. They won't be overwritten");

    // ---- 「+」からの登録 ----
    internal static string AddClick => T("クリックで登録", "Click to add an app");
    internal static string AddChoose => T("外周から選ぶ", "Pick from outer ring");
    internal static string AddNoCandidates => T("候補なし", "No apps to add");
    internal static string AddDone => T("登録しました", "Added");
    // 2026-11-24 自動角度で登録が0個の時の下半分（押しても何もしない。暫定）
    internal static string RegisterInSettings => T("設定画面から登録", "Add apps in Settings");
    internal static string AddHere => T("この枠に登録", "Add to this slot");
    internal static string Registered(string app) => T($"登録: {app}", $"Added: {app}");

    // ---- トレイ ----
    internal static string TraySettings => T("設定", "Settings");
    internal static string TrayStatus => T("動作状況", "Status");
    internal static string TrayExit => T("終了", "Exit");

    // ---- 設定窓 ----
    internal static string SettingsTitle => T("サークルスイッチ 設定", "CircleSwitch Settings");
    /// <summary>設定画面の左上の版（2026-11-28 ユーザー指示: CursorJump のようにアイコンと版を出す）。版が読めなければ空。</summary>
    internal static string BrandVersion(string version) => version is "" or "-" ? "" : $"v{version}";
    internal static string InUse => T("使用中", "In use");
    internal static string On => T("オン", "On");
    internal static string Off => T("オフ", "Off");

    // 2026-11-25 ユーザー承認: 左の項目は「アプリ設定／全般／ヘルプ」の3つ
    internal static string PageApp => T("アプリ設定", "App settings");
    internal static string PageGeneral => T("全般", "General");
    internal static string PageHelp => T("ヘルプ", "Help");

    // アプリ設定の起動の2行（2026-11-24 ユーザー指示で ed14a2e の形に戻した物）
    internal static string KeyboardLabel => T("キーボード", "Keyboard");
    internal static string MouseLabel => T("マウス", "Mouse");
    internal static string HoldLabel => T("長押しの時間", "Hold time");
    internal static string HoldBefore => T("を", "held for");
    // 2026-12-08 ユーザー指示: 「秒長押し」をプルダウンにして2回押しを選べるようにした（HoldAfter はその1つ目）
    internal static string KeyOpenLabel => T("開き方", "How to open");
    internal static string KeyOpenBefore(KeyOpen open) => open == KeyOpen.DoublePress ? T("を", "") : HoldBefore;
    internal static string KeyOpenName(KeyOpen open) => open switch
    {
        KeyOpen.DoublePress => T("2回押し", "pressed twice"),
        KeyOpen.Both => T("秒長押しか2回押し", "s, or pressed twice"),
        _ => HoldAfter,
    };
    internal static string HoldAfter => T("秒長押し", "s");
    internal static string WheelDoubleClickLabel => T("ホイールボタンのダブルクリック", "Wheel button double-click");
    internal static string WheelUse => T("使う", "Use");
    internal static string SideHoldLabel => T("戻る・進むボタンの長押し", "Hold the Back / Forward button");
    internal static string SideOff => T("使わない", "Don't use");
    internal static string SideBack => T("戻る", "Back");
    internal static string SideForward => T("進む", "Forward");
    // 2026-11-28 ユーザー決定（案A）: 「動作」の行に「離した時 [閉じる｜残す]」
    internal static string ActionLabel => T("動作", "Behavior");
    internal static string ReleaseKeyLabel => T("キーを離した時", "On key release");
    internal static string ReleaseSideLabel => T("戻る・進むを離した時", "On Back / Forward release");
    internal static string ReleaseClose => T("閉じる", "Close");
    internal static string ReleaseKeep => T("残す", "Keep open");
    internal static string WheelDontUse => T("使わない", "Don't use");
    internal static string HoldMore => T("増やす", "Increase");
    internal static string HoldLess => T("減らす", "Decrease");

    internal static string SlotTitle(int number, BottomSlot slot) => slot.Kind switch
    {
        SlotKind.Pinned => T($"下の枠 {number}：{slot.App?.Name}", $"Slot {number}: {slot.App?.Name}"),
        _ => T($"下の枠 {number}：空き", $"Slot {number}: empty"),
    };
    internal static string RunningApps => T("起動中", "Running");
    internal static string RefreshList => T("一覧を更新", "Refresh list");
    internal static string BrowseFile => T("ファイル…", "File…");
    internal static string Pinned => T("登録済み", "Pinned");
    internal static string RemoveApp(string app) => T($"{app} を外す", $"Remove {app}");
    internal static string NoFreeSlot(int max) => T($"下の枠がいっぱいです（{max}個）", $"All {max} lower slots are full");
    internal static string AddFromList => T("一覧から追加", "Add from the list");

    // ヘルプ（2026-11-25 ユーザー承認: 文章の箇条書きをやめてアニメーションと4つのタイル）
    /// <summary>キーキャップの文字。左右の指定は名前だけにする（「左 Shift」も「Shift」）。</summary>
    internal static string KeyCap(TriggerKey key) => key switch
    {
        TriggerKey.Ctrl or TriggerKey.LeftCtrl or TriggerKey.RightCtrl => "Ctrl",
        TriggerKey.Alt or TriggerKey.LeftAlt or TriggerKey.RightAlt => "Alt",
        TriggerKey.Win or TriggerKey.LeftWin or TriggerKey.RightWin => "Win",
        _ => "Shift",
    };
    internal static string HelpStepHold(string key) => T($"{key} を長押し", $"Hold {key}");
    // 2026-12-08 呼び出しキーの2回押し
    internal static string HelpStepTwice(string key) => T($"{key} を2回押す", $"Press {key} twice");
    internal static string HelpStepHoldOrTwice(string key) => T($"{key} を長押しか2回押し", $"Hold {key}, or press it twice");    internal static string HelpStepAim => T("アプリに合わせる", "Point at an app");
    internal static string HelpStepRelease => T("離すと切り替わる", "Release to switch");
    // 「離した時: 残す」の時のヘルプのアニメーション（2026-11-28 ユーザー指示: 今の設定どおりに見せる）
    internal static string HelpStepKept => T("離しても円は残る", "The circle stays after release");
    internal static string HelpStepClick => T("クリックで切り替わる", "Click to switch");
    internal static string HelpRightClick => T("右クリック", "Right-click");
    internal static string HelpMinimize => T("最小化", "Minimize");
    internal static string HelpWheelClick => T("ホイールクリック", "Wheel click");
    internal static string HelpClose => T("閉じる", "Close");
    internal static string HelpDrag => T("ドラッグ", "Drag");
    internal static string HelpSwap => T("入れ替え", "Swap");
    internal static string HelpCentreOutside => T("中央・外", "Centre or outside");
    internal static string HelpCancel => T("やめる", "Cancel");
    // ヘルプの一番下の CursorJump の案内（2026-11-28 ユーザー指示: 宣伝の文は書かず、名前と「同じ作者のアプリ」だけ）
    internal static string HelpSeeAlso => T("あわせて使う", "Works well with");
    internal static string HelpSameAuthor => T("同じ作者のアプリ", "By the same author");
    internal static string HelpOpenBooth => "BOOTH";
    internal static string HelpOpenGitHub => "GitHub";
    internal static string OpenLink => T("開く", "Open");
    internal static string LinkFailed => T("ブラウザで開けませんでした", "Couldn't open the browser");

    internal static string PickerTitle => T("アプリを選ぶ", "Choose an app");
    internal static string PickerRunning => T("今動いているアプリ", "Running apps");
    internal static string PickerNone => T("選べるアプリがありません", "No apps to choose from");
    internal static string PickFromFile => T("ファイルから選ぶ", "Choose from a file");
    internal static string ExeFilter => T("アプリ (*.exe)|*.exe", "Apps (*.exe)|*.exe");
    internal static string ExeOrLinkFilter => T(
        "アプリ・ショートカット (*.exe;*.lnk)|*.exe;*.lnk", "Apps and shortcuts (*.exe;*.lnk)|*.exe;*.lnk");
    internal static string LinkNotApp(string name) => T(
        $"{name} を、登録できるアプリ（.exe）として読み取れませんでした",
        $"Couldn't use {name} as a registrable app (.exe)");
    internal static string Ok => T("決定", "OK");
    internal static string TriggerLabel => T("呼び出しキー", "Trigger key");
    internal static string TriggerName(TriggerKey key) => key switch
    {
        TriggerKey.LeftShift => T("左 Shift", "Left Shift"),
        TriggerKey.RightShift => T("右 Shift", "Right Shift"),
        TriggerKey.Ctrl => T("Ctrl（左右どちらでも）", "Ctrl (either side)"),
        TriggerKey.LeftCtrl => T("左 Ctrl", "Left Ctrl"),
        TriggerKey.RightCtrl => T("右 Ctrl", "Right Ctrl"),
        TriggerKey.Alt => T("Alt（左右どちらでも）", "Alt (either side)"),
        TriggerKey.LeftAlt => T("左 Alt", "Left Alt"),
        TriggerKey.RightAlt => T("右 Alt", "Right Alt"),
        TriggerKey.Win => T("Windows（左右どちらでも）", "Windows (either side)"),
        TriggerKey.LeftWin => T("左 Windows", "Left Windows"),
        TriggerKey.RightWin => T("右 Windows", "Right Windows"),
        _ => T("Shift（左右どちらでも）", "Shift (either side)"),
    };
    internal static string NoFullscreen => T("全画面のアプリでは出さない", "Hide over full-screen apps");
    internal static string ExcludedLabel => T("除外するアプリ", "Excluded apps");
    internal static string Add => T("追加", "Add");
    internal static string AlreadyListed(string app) => T($"{app} は既に入っています", $"{app} is already in the list");
    internal static string RingPercentLabel => T("円の大きさ", "Circle size");
    internal static string CentrePercentLabel => T("中央の大きさ", "Centre size");
    internal static string SlotCountLabel => T("枠の数", "Slots");
    internal static string SizeLabel => T("大きさ", "Size");
    internal static string TopMaxLabel => T("上の枠の数", "Upper slots");
    internal static string BottomMaxLabel => T("下の枠の数", "Lower slots");
    internal static string BottomAngleLabel => T("下の枠の幅", "Lower slot width");
    internal static string BottomAngleFixed => T("均等", "Even");
    internal static string BottomAngleAuto => T("登録数に合わせる", "Fit to apps");
    internal static string SortLabel => T("同じアプリの窓", "Windows of one app");
    internal static string SortName => T("名前順", "By name");
    internal static string SortRecent => T("最近使った順", "Recently used");
    internal static string LanguageLabel => T("言語", "Language");
    internal static string ThemeLabel => T("テーマ", "Theme");
    internal static string ThemeDark => T("ダーク", "Dark");
    internal static string ThemeLight => T("ライト", "Light");
    internal static string ThemeSystem => T("Windows に合わせる", "Match Windows");
    internal static string LanguageAuto => T("自動 / Auto", "Auto / 自動");
    internal static string LanguageJapanese => "日本語";
    internal static string LanguageEnglish => "English";
    internal static string AutoStartLabel => T("Windows の起動時に開始", "Start with Windows");

    // 自動更新（2026-11-26）
    internal static string UpdateAutoLabel => T("起動時に新しい版を確認する", "Check for a new version at startup");
    internal static string UpdateVersionLabel(string version) => T($"今の版 {version}", $"Version {version}");
    internal static string UpdateCheckNow => T("今すぐ確認", "Check now");
    internal static string UpdateTitle => T("新しい版があります", "A new version is available");
    internal static string UpdateVersions(string current, string next) => T($"今の版 {current} → 新しい版 {next}", $"Current {current} → New {next}");
    internal static string UpdateNotes => T("変更点", "What's new");
    // 2026-11-29 ユーザー指示: 「更新して再起動」は Windows の再起動に見えるので「更新」だけ
    internal static string UpdateNow => T("更新", "Update");
    internal static string UpdateLater => T("後で", "Later");
    internal static string UpdateSkip => T("この版を飛ばす", "Skip this version");
    internal static string UpdateDownloading(int percent) => T($"ダウンロード中… {percent}%", $"Downloading… {percent}%");
    internal static string UpdateDownloadFailed => T("ダウンロードできませんでした。もう一度試すか、後で更新してください。", "The download failed. Try again, or update later.");
    internal static string UpdateLatest(string version) => T($"最新の版です（{version}）", $"You have the latest version ({version})");
    internal static string UpdateFound(string version) => T($"新しい版があります: {version}", $"New version available: {version}");
    internal static string UpdateNotInstalled => T(
        "更新の確認は、インストーラーで入れた版でだけ使えます（今は試用の exe で動いています）。",
        "Updates work only in the installed version (this is running from a trial exe).");
    internal static string UpdateCheckFailed => T(
        "新しい版を確認できませんでした。ネットにつながっているか確かめて、後でもう一度試してください。",
        "Couldn't check for a new version. Check your connection and try again later.");
    internal static string UpdateApplyFailed => T("更新を始められませんでした。", "Couldn't start the update.");
    internal static string UpdateFailedLog(string kind) => T($"更新の確認・取得に失敗: {kind}", $"Update check or download failed: {kind}");
    internal static string CancelButton => T("キャンセル", "Cancel");
    internal static string DuplicateApp(string app) => T($"{app} は2つの枠に入れられません", $"{app} can't be in two slots");
    internal static string AutoStartFailed => T(
        "自動起動の変更はできませんでした",
        "The startup setting couldn't be changed");
}
