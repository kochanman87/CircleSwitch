using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace CircleSwitch.Smoke;

/// <summary>
/// 段階2（円）の通し試験（合成入力による代用操作）。
///
/// 安全策:
/// - 60秒以上無操作の時だけ始める。本物の入力を検知したら中止する。
/// - 入力を送るのは、前面が試験用の窓の時だけ。クリックは真下も試験用の窓の時だけ。
/// - 選ぶ・閉じるのは試験用アプリの行だけ。ユーザーのアプリは選ばない・閉じない・保存しない。
/// - 起動したプロセスは全て時間制限付き。後始末はアプリを終了してからキーを離す（誤決定させない）。
///
/// 限界: 合成入力は本物と等価ではない。IME、他の常駐アプリ（CursorJump は合成マウス入力を無視する）、
/// 前面化の制限（ForegroundLockTimeout）は、実操作・別の PC で確かめる。
/// </summary>
internal static class Program
{
    private const string TargetName = "SmokeTarget", LaunchName = "SmokeLaunch";
    private const string PopupTitle = "アプリ切り替え 候補", StatusTitle = "サークルスイッチ 動作状況";
    // 円が画面端でずれない位置（入力先窓の中ほど）。円の半径が大きくてもずらされない所に置く。
    private const int HomeX = 560, HomeY = 360;
    private const ushort Shift = 0xA0, KeyA = 0x41, Esc = 0x1B;
    private const uint LeftDown = 0x2, LeftUp = 0x4, RightDown = 0x8, RightUp = 0x10, MiddleDown = 0x20, MiddleUp = 0x40, WheelFlag = 0x800;
    private const string SaveDialogTitle = "SmokeTarget 保存確認";
    private const int LifetimeSeconds = 120;

    private static readonly List<string> Report = [];
    private static readonly HashSet<uint> OwnProcesses = [(uint)Environment.ProcessId];
    private static readonly ConcurrentDictionary<(int, int), byte> OwnMoves = new();
    private static volatile string? _abort;
    private static volatile bool _appMovesCursor;
    private static int _failed, _passed, _clicksBelow, _rightUpsBelow;
    private static bool _shiftDown, _leftDown, _middleDown, _rightDown;
    private static Window _field = null!;
    private static TextBox _box = null!;
    private static IntPtr _fieldHandle;
    private static Process? _app, _target;
    private static string _binDir = "", _root = "", _launchExe = "";

    [STAThread]
    private static int Main(string[] args)
    {
        Win.SetProcessDpiAwarenessContext(new IntPtr(-4));
        var role = Path.GetFileNameWithoutExtension(Environment.ProcessPath);
        if (role is TargetName or LaunchName) return RunTarget(role);

        if (args.Length != 1) return 2;
        _root = Path.GetFullPath(args[0]);
        _binDir = AppContext.BaseDirectory;
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        double idle = Win.IdleSeconds();
        if (idle < 60)
        {
            Console.WriteLine($"SKIP: 操作中（無操作 {idle:F0} 秒）。入力は送っていない");
            return 3;
        }
        if (Process.GetProcessesByName("CircleSwitch.App").Length > 0)
        {
            Console.WriteLine("SKIP: アプリが起動中。入力は送っていない");
            return 3;
        }

        var wpf = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // 円が画面の上端・左端でずれないよう、文字は窓の中ほど（右寄り）に置く。
        _box = new TextBox { FontSize = 40, Text = "0123456789", Height = 110, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(400, 0, 0, 0) };
        InputMethod.SetIsInputMethodEnabled(_box, false);
        _field = new Window
        {
            Title = "Smoke 入力先",
            Content = _box,
            Width = 1000,
            Height = 600,
            Left = 60,
            Top = 60,
            WindowStartupLocation = WindowStartupLocation.Manual,
        };
        _field.PreviewMouseDown += (_, _) => Interlocked.Increment(ref _clicksBelow);
        _field.PreviewMouseUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Right) Interlocked.Increment(ref _rightUpsBelow);
        };
        _box.ContextMenu = null; // 万一右クリックが抜けても、メニューで試験を止めない
        _field.Show();
        _fieldHandle = new WindowInteropHelper(_field).Handle;

        var watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(LifetimeSeconds - 20) };
        watchdog.Tick += (_, _) => _abort ??= "時間切れ";
        watchdog.Start();

        using var watcher = new PhysicalInputWatcher(reason => _abort ??= reason, (x, y) => _appMovesCursor || OwnMoves.ContainsKey((x, y)));
        var worker = new Thread(() =>
        {
            RunScenarios();
            wpf.Dispatcher.Invoke(wpf.Shutdown);
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.MTA); // UI Automation の呼出し側
        worker.Start();
        wpf.Run();

        foreach (var line in Report) Console.WriteLine(line);
        Console.WriteLine($"{_passed}/{_passed + _failed} passed" + (_abort is null ? "" : $"  中止: {_abort}"));
        return _failed == 0 && _abort is null ? 0 : 1;
    }

    private static int RunTarget(string role)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
        Window Make(string title, double left) => new()
        {
            Title = title,
            Width = 480,
            Height = 360,
            Left = left,
            Top = 700,
            WindowStartupLocation = WindowStartupLocation.Manual,
        };

        var first = Make($"{role} 1", 100);
        if (role == TargetName)
        {
            // 未保存のアプリの代わり: 閉じる要求に確認画面で答え、自分では閉じない
            first.Closing += (_, e) =>
            {
                e.Cancel = true;
                var dialog = new Window { Title = SaveDialogTitle, Owner = first, ShowInTaskbar = false, Width = 320, Height = 160, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                first.Dispatcher.BeginInvoke(new Action(() => dialog.ShowDialog()));
            };
        }
        first.Show();
        if (role == TargetName)
        {
            Make($"{role} 2", 620).Show();
            // タスクバーに出ない窓。「2 窓」に数えられてはいけない
            var hidden = Make($"{role} tool", 1150);
            hidden.ShowInTaskbar = false;
            hidden.WindowStyle = WindowStyle.ToolWindow;
            hidden.Show();
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(LifetimeSeconds) };
        timer.Tick += (_, _) => app.Shutdown();
        timer.Start();
        return app.Run();
    }

    private static void RunScenarios()
    {
        Win.GetCursorPos(out var savedCursor);
        IntPtr savedFront = IntPtr.Zero;
        try
        {
            Sleep(400);
            savedFront = Win.GetForegroundWindow();

            var targetExe = Path.Combine(_binDir, TargetName + ".exe");
            _launchExe = Path.Combine(_binDir, LaunchName + ".exe");
            var ownExe = Path.Combine(_binDir, "CircleSwitch.Smoke.exe");
            File.Copy(ownExe, targetExe, overwrite: true);
            File.Copy(ownExe, _launchExe, overwrite: true);

            _target = Start(targetExe);
            _app = Start(Path.Combine(_root, "publish", "CircleSwitch", "CircleSwitch.App.exe"),
                "--exit-after", $"{LifetimeSeconds}", "--status", "on", "--pin", _launchExe);
            Check("アプリと試験用の窓が起動", Until(() =>
                Find(StatusTitle) != IntPtr.Zero && Find($"{TargetName} 2") != IntPtr.Zero, 15000));
            Sleep(700);

            var one = Find($"{TargetName} 1");
            var two = Find($"{TargetName} 2");
            if (one == IntPtr.Zero || two == IntPtr.Zero) throw new InvalidOperationException("試験用の窓が無い");

            Win.SetWindowPos(_fieldHandle, IntPtr.Zero, 60, 60, 1000, 600, 0);
            Timing();
            Misfires();
            Switching(one, two);
            PlusMenu();
            WheelHold();
            Dragging();
            Launching();
            ScreenEdges();
            RightMinimize(one, two);
            MiddleClose(one, two);
            Closing();
        }
        catch (Exception e)
        {
            _failed++;
            Report.Add($"FAIL  中断: {e.Message}");
        }
        finally
        {
            // 先にアプリを終了してフックを外す。その後で離せば、決定として扱われない。
            Kill(_app);
            if (_shiftDown) Win.Key(Shift, 0x2A, up: true);
            if (_leftDown) Win.Mouse(LeftUp);
            if (_middleDown) Win.Mouse(MiddleUp);
            if (_rightDown) Win.Mouse(RightUp);

            Kill(_target);
            foreach (var p in Process.GetProcessesByName(LaunchName))
            {
                using (p)
                {
                    if (string.Equals(p.MainModule?.FileName, _launchExe, StringComparison.OrdinalIgnoreCase)) Kill(p);
                }
            }

            if (_abort is null)
            {
                Win.SetCursorPos(savedCursor.X, savedCursor.Y);
                if (savedFront != IntPtr.Zero) Win.SetForegroundWindow(savedFront);
            }
            Report.Add($"INFO  終了時の Shift 押下={Win.IsDown(Shift)} 左ボタン押下={Win.IsDown(1)}");
        }
    }

    /// <summary>押してから窓が見えるまで。初回（描画の初期化を含む）と2回目以降を分けて見る。</summary>
    private static void Timing()
    {
        FocusField();
        MoveHome();
        for (int i = 1; i <= 6; i++)
        {
            ShiftPress();
            var watch = Stopwatch.StartNew();
            bool shown = Until(PopupVisible, 2000);
            Report.Add($"INFO  表示までの時間 {i}回目 {watch.ElapsedMilliseconds}ms（表示={shown}）");
            if (i == 2)
            {
                Sleep(300);
                Win.Capture(PopupRect(), Path.Combine(_root, ".cache", "smoke", "popup.png"));
            }
            ShiftRelease();
            Check($"表示と取消の繰返し {i}回目", shown && Until(() => !PopupVisible(), 1000));
            Sleep(200);
        }
        ReportLog("FIRST");
    }

    private static string ReportLog(string label)
    {
        var log = AutomationElement.FromHandle(Find(StatusTitle))
            .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "log"));
        if (log?.GetCurrentPattern(ValuePattern.Pattern) is not ValuePattern value) return "失敗: 記録を読めない";
        var text = value.Current.Value;
        foreach (var line in text.Split('\n')) Report.Add($"INFO  {label} {line.Trim()}");
        return text;
    }

    private static void Misfires()
    {
        FocusField();
        MoveHome();

        ShiftPress();
        Sleep(120);
        ShiftRelease();
        Sleep(500);
        Check("短押しでは出ない", !PopupVisible());

        ShiftPress();
        Sleep(200);
        Check("時間前には出ない", !PopupVisible());
        var watch = Stopwatch.StartNew();
        Check("長押しで出る", Until(PopupVisible, 1500));
        Report.Add($"INFO  押してから表示まで 約{200 + watch.ElapsedMilliseconds}ms");
        Check("出てもフォーカスを奪わない", Win.GetForegroundWindow() == _fieldHandle);
        var rect = PopupRect();
        Check("窓の中心がカーソル（±2px）", Near(Centre(rect), HomeX, HomeY));
        ShiftRelease();
        Check("動かさず離すと取消", Until(() => !PopupVisible(), 1000));
        Check("取消後も元の窓のまま", Win.GetForegroundWindow() == _fieldHandle);
        Check("取消後もカーソルは元の位置", Near(CursorNow(), HomeX, HomeY));

        // 中央は環でないので、クリックは下の窓へ通り、候補は取消になる
        ShiftPress();
        Check("（再表示）", Until(PopupVisible, 1500));
        int belowCentre = Volatile.Read(ref _clicksBelow);
        LeftPress();
        LeftRelease();
        Check("中央のクリックは下の窓へ通る", Until(() => Volatile.Read(ref _clicksBelow) > belowCentre, 1000));
        Check("中央のクリックで取消", Until(() => !PopupVisible(), 1000));
        ShiftRelease();
        Sleep(150);
        Check("中央のクリックで取消した後も元の窓のまま", Win.GetForegroundWindow() == _fieldHandle);

        SetText("");
        ShiftPress();
        Sleep(120);
        Tap(KeyA, 0x1E);
        Sleep(500);
        Check("大文字入力では出ない", !PopupVisible());
        ShiftRelease();
        Sleep(150);
        Check("大文字がそのまま届く", Text() == "A");

        ShiftPress();
        Check("（再表示）", Until(PopupVisible, 1500));
        Tap(KeyA, 0x1E);
        Sleep(300);
        Check("表示後に文字を打っても消えない", PopupVisible());
        ShiftRelease();
        Sleep(150);
        Check("その文字も届く", Text() == "AA");

        Tap(KeyA, 0x1E);
        Sleep(150);
        Check("Shift が押されたまま残らない", Text() == "AAa");

        ShiftPress();
        Check("（再表示）", Until(PopupVisible, 1500));
        Tap(Esc, 0x01);
        Sleep(300);
        Check("Esc でも消えない", PopupVisible());
        ShiftRelease();

        foreach (var (label, delay) in new[] { ("待ち中", 120), ("表示後", 600) })
        {
            SetText("0123456789");
            OnUi(() => { _box.Focus(); _box.CaretIndex = 0; });
            var end = OnUi(() =>
            {
                var r = _box.GetRectFromCharacterIndex(6);
                return _box.PointToScreen(new Point(r.X, r.Y + r.Height / 2));
            });
            Move((int)end.X, (int)end.Y);
            ShiftPress();
            Sleep(delay);
            LeftPress();
            LeftRelease();
            Sleep(500);
            Check($"範囲選択（{label}のクリック）で出たまま残らない", !PopupVisible());
            ShiftRelease();
            Check($"範囲選択（{label}のクリック）が成立", OnUi(() => _box.SelectionLength) >= 5);
        }

        Move(HomeX, HomeY + 20);
        LeftPress();
        ShiftPress();
        Sleep(600);
        Check("ドラッグ中の Shift では出ない", !PopupVisible());
        LeftRelease();
        Sleep(400);
        Check("ドラッグ終了後にも出ない", !PopupVisible());
        ShiftRelease();

        ShiftPress();
        Sleep(120);
        Guard(click: true);
        Win.Mouse(WheelFlag, -120);
        Sleep(500);
        Check("横スクロールでは出ない", !PopupVisible());
        ShiftRelease();
    }

    private static void Switching(IntPtr one, IntPtr two)
    {
        // 2 → 1 の順に使い、1 は最大化してから最小化。重なり順では 2 が手前になる
        Front(two);
        Front(one);
        Win.ShowWindowAsync(one, 3);
        Check("（試験の準備: 最大化）", Until(() => Win.IsZoomed(one), 2000));
        Sleep(400);
        FocusField();
        Win.ShowWindowAsync(one, 7);
        Check("（試験の準備: 最小化）", Until(() => Win.IsIconic(one), 2000));
        Sleep(400);

        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        var row = RowPoint(TargetName);
        Check("2窓に集約（タスクバーに出ない窓は数えない）", StatusOf(TargetName) == "2 窓");
        Move(row.X, row.Y);
        Sleep(120);
        ShiftRelease();
        Check("離して決定: 最後に使った窓へ", Until(() => Win.GetForegroundWindow() == one, 2000));
        Check("最小化から戻る", !Win.IsIconic(one));
        Check("最大化の状態で戻る", Win.IsZoomed(one));
        Check("候補が消える", !PopupVisible());

        Win.ShowWindowAsync(one, 9);
        Sleep(500);
        FocusField();
        Sleep(300);

        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        row = RowPoint(TargetName);
        Move(row.X, row.Y);
        Sleep(120);
        int below = Volatile.Read(ref _clicksBelow);
        LeftPress();
        Sleep(80);
        Check("候補を押してもフォーカスを奪わない", Win.GetForegroundWindow() == _fieldHandle);
        LeftRelease();
        Check("クリックで決定", Until(() => Win.GetForegroundWindow() == one, 2000));
        Check("決定クリックが下へ抜けない", Volatile.Read(ref _clicksBelow) == below);
        Sleep(300);
        Check("左クリックでは消えない", PopupVisible());
        ShiftRelease();
        Sleep(400);
        Check("その後離すと閉じ、二重に動かない", Win.GetForegroundWindow() == one && !PopupVisible());
    }

    private static void WheelHold()
    {
        FocusField();
        MoveHome();
        int below = Volatile.Read(ref _clicksBelow);
        MiddlePress();
        Check("ホイール長押し: 出る", Until(PopupVisible, 1500));
        Check("ホイール長押し: 押しが下へ抜けない", Volatile.Read(ref _clicksBelow) == below);
        MiddleRelease();
        Check("ホイール長押し: 中央で離すと閉じる", Until(() => !PopupVisible(), 1000));
        Check("ホイール長押し: 離しも下へ抜けない", Volatile.Read(ref _clicksBelow) == below);

        MiddleClick();
        Check("ホイール短押し: 普通のクリックとして届く", Until(() => Volatile.Read(ref _clicksBelow) == below + 1, 1000));
        Sleep(500);
        Check("ホイール短押し: 円は出ない", !PopupVisible());
    }

    /// <summary>「+」の候補が出て、右・ホイールクリックで候補のアプリに触らない。登録まではしない（利用者のアプリが並ぶため選ばない）。</summary>
    private static void PlusMenu()
    {
        FocusField();
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        var ring = PopupRect();
        var (cx, cy) = Centre(ring);
        double radius = (ring.R - ring.L) / 2.0 * 190 / 193 * 0.73, angle = (90 + 1.5 * 30) * Math.PI / 180;
        Move(cx + (int)(radius * Math.Sin(angle)), cy - (int)(radius * Math.Cos(angle)));
        LeftPress();
        LeftRelease();
        Sleep(300);
        var branch = Find("アプリ切り替え 外周");
        Check("＋: 外周に候補が出る", branch != IntPtr.Zero && AutomationElement.FromHandle(branch).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty, "window:-1")) is not null);
        Check("＋: 円は出たまま", PopupVisible());
        Check("＋: フォーカスを奪わない", Win.GetForegroundWindow() == _fieldHandle);
        MoveHome();
        ShiftRelease();
        Check("＋: 中央で離すと何もせず閉じる", Until(() => !PopupVisible(), 1000) && Win.GetForegroundWindow() == _fieldHandle);
    }

    /// <summary>試験用に固定した1個（未起動）を、下の空き枠との間で動かす。</summary>
    private static void Dragging()
    {
        FocusField();
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        var home = RowPoint(LaunchName);
        var auto = RowPoint(TargetName);
        var ring = PopupRect();
        var (cx, cy) = Centre(ring);
        // 下の2枠目（真右から時計回り）のアイコンの位置
        double radius = (ring.R - ring.L) / 2.0 * 190 / 193 * 0.73, angle = (90 + 1.5 * 30) * Math.PI / 180;
        var second = new Win.Pt { X = cx + (int)(radius * Math.Sin(angle)), Y = cy - (int)(radius * Math.Cos(angle)) };
        bool At(Win.Pt expected) { var p = RowPoint(LaunchName); return Near(p, expected.X, expected.Y); }
        int below = Volatile.Read(ref _clicksBelow);

        DragTo(home, auto);
        LeftRelease();
        Sleep(300);
        Check("ドラッグ: 固定は上へ混ざらない", At(home) && PopupVisible());

        DragTo(home, new Win.Pt { X = cx, Y = cy });
        LeftRelease();
        Sleep(300);
        Check("ドラッグ: 中央で離すと元のまま。円は出たまま", At(home) && PopupVisible());

        DragTo(home, second);
        LeftRelease();
        Sleep(300);
        Check("ドラッグ: 入れ替わる", At(second));
        Check("ドラッグ: 円は出たまま", PopupVisible());
        Check("ドラッグ: 下へ抜けない", Volatile.Read(ref _clicksBelow) == below);
        ShiftRelease();
        Sleep(500);
        Check("ドラッグ: 置いた所で離しても起動しない",
            !PopupVisible() && Find($"{LaunchName} 1") == IntPtr.Zero && Win.GetForegroundWindow() == _fieldHandle);

        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        Check("ドラッグ: 次に出しても同じ位置", At(second));
        DragTo(second, home);
        ShiftRelease();
        Check("ドラッグ: 途中で Shift を離すと閉じる", Until(() => !PopupVisible(), 1000));
        LeftRelease();
        Sleep(500);
        Check("ドラッグ: 途中で離しても切替・起動しない", Win.GetForegroundWindow() == _fieldHandle);

        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        Check("ドラッグ: 途中でやめた分は入れ替わらない", At(second));
        DragTo(second, home);
        LeftRelease();
        Sleep(300);
        Check("ドラッグ: 元の枠へ戻せる", At(home));
        ShiftRelease();
        Sleep(300);
    }

    private static void DragTo(Win.Pt from, Win.Pt to)
    {
        Move(from.X, from.Y);
        LeftPress();
        for (int i = 1; i <= 4; i++) Move(from.X + (to.X - from.X) * i / 4, from.Y + (to.Y - from.Y) * i / 4);
    }

    private static void Launching()
    {
        FocusField();
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        var row = RowPoint(LaunchName);
        Check("未起動と表示", StatusOf(LaunchName) == "未起動・選ぶと起動");
        Move(row.X, row.Y);
        Sleep(120);
        ShiftRelease();

        // 試験プロセスとして認める（前面の検査に使う）
        bool started = Until(() =>
        {
            var found = Process.GetProcessesByName(LaunchName);
            foreach (var p in found) using (p) OwnProcesses.Add((uint)p.Id);
            return found.Length == 1 && Find($"{LaunchName} 1") != IntPtr.Zero;
        }, 10000);
        Check("未起動アプリを起動", started);
        Check("起動した窓が前面", Until(() => Win.GetForegroundWindow() == Find($"{LaunchName} 1"), 8000));
        Sleep(500);

        FocusField();
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        row = RowPoint(LaunchName);
        Check("起動後は未起動表示が消える", StatusOf(LaunchName) is { } status && status != "未起動・選ぶと起動");
        Move(row.X, row.Y);
        Sleep(120);
        ShiftRelease();
        Check("起動済みなら切替", Until(() => Win.GetForegroundWindow() == Find($"{LaunchName} 1"), 2000));
        var processes = Process.GetProcessesByName(LaunchName);
        Check("二重に起動しない", processes.Length == 1);
        foreach (var p in processes) p.Dispose();
    }

    private static void ScreenEdges()
    {
        int left = Win.GetSystemMetrics(76);
        int top = Win.GetSystemMetrics(77);
        int width = Win.GetSystemMetrics(78);
        int height = Win.GetSystemMetrics(79);
        int primaryRight = Win.GetSystemMetrics(0);
        int primaryBottom = Win.GetSystemMetrics(1);

        // (カーソル, その画面の左右と下)
        var cases = new List<(int X, int Y, int L, int R, int B)> { (primaryRight - 8, primaryBottom - 80, 0, primaryRight, primaryBottom) };
        if (left < 0) cases.Add((-8, 400, left, 0, top + height));
        if (left + width > primaryRight) cases.Add((primaryRight + 8, 400, primaryRight, left + width, top + height));

        foreach (var c in cases)
        {
            FocusField();
            Move(c.X, c.Y);
            // 画面端ではアプリがカーソルを動かす。この間だけ「移動」は人の操作と数えない（キー・ボタンは見張り続ける）
            _appMovesCursor = true;
            ShiftPress();
            Check($"画面端で表示（{c.X},{c.Y}）", Until(PopupVisible, 1500));
            Sleep(250);
            var r = PopupRect();
            Check($"窓が同じ画面内に収まる（{r.L},{r.T})-({r.R},{r.B}）", r.L >= c.L && r.R <= c.R && r.T >= 0 && r.B <= c.B);
            Check("カーソルが円の中心へ移る（±2px）", Near(CursorNow(), (r.L + r.R) / 2, (r.T + r.B) / 2));
            ShiftRelease();
            Check("取消", Until(() => !PopupVisible(), 1000));
            Check("取消でカーソルが元の位置へ戻る", Until(() => Near(CursorNow(), c.X, c.Y), 1000));
            Sleep(100);
            _appMovesCursor = false;
        }
    }

    private static void RightMinimize(IntPtr one, IntPtr two)
    {
        Front(one);
        Front(two); // 最後に使ったのは 2
        FocusField();
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        var row = RowPoint(TargetName);
        var away = RowPoint(LaunchName);
        Move(row.X, row.Y);
        int below = Volatile.Read(ref _clicksBelow), ups = Volatile.Read(ref _rightUpsBelow);
        RightPress();
        RightRelease();
        Check("右クリックで最後に使った窓が最小化", Until(() => Win.IsIconic(two), 2000));
        Check("最小化は1窓だけ", !Win.IsIconic(one));
        Check("最小化しても候補は出たまま", PopupVisible());
        Check("最小化してもフォーカスを奪わない", Win.GetForegroundWindow() == _fieldHandle);
        RightPress();
        RightRelease();
        Check("もう一度で次の窓", Until(() => Win.IsIconic(one), 2000));
        Check("最小化中と表示", Until(() => StatusOf(TargetName) == "最小化中", 1500));
        Check("右クリックが下へ抜けない", Volatile.Read(ref _clicksBelow) == below && Volatile.Read(ref _rightUpsBelow) == ups);
        ShiftRelease();
        Check("最小化した所で離すと消える", Until(() => !PopupVisible(), 1000));
        Sleep(700);
        Check("離しても元に戻らない", Win.IsIconic(one) && Win.IsIconic(two) && Win.GetForegroundWindow() == _fieldHandle);

        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        Check("次に出した時も最小化中", StatusOf(TargetName) == "最小化中");
        Move(row.X, row.Y);
        Sleep(120);
        ShiftRelease();
        Check("もう一度選ぶと元に戻る", Until(() => Win.GetForegroundWindow() == two && !Win.IsIconic(two), 2500));

        Win.ShowWindowAsync(one, 4);
        Sleep(400);
        FocusField();
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        Move(row.X, row.Y);
        RightPress();
        Move(away.X, away.Y);
        RightRelease();
        Sleep(400);
        Check("違う物の上で離したら最小化しない", !Win.IsIconic(one) && !Win.IsIconic(two));
        MoveHome();
        ShiftRelease();
        Check("（取消）", Until(() => !PopupVisible(), 1000));

        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        Move(row.X, row.Y);
        below = Volatile.Read(ref _clicksBelow);
        ups = Volatile.Read(ref _rightUpsBelow);
        RightPress();
        ShiftRelease();
        Sleep(400);
        Check("右ボタンより先に Shift を離しても切替にしない", Win.GetForegroundWindow() == _fieldHandle);
        Check("右ボタンを離すまで候補は残る", PopupVisible());
        RightRelease();
        Check("その後に離すと最小化して消える", Until(() => !PopupVisible() && Win.IsIconic(two), 2000));
        Check("その離しが下へ抜けない", Volatile.Read(ref _clicksBelow) == below && Volatile.Read(ref _rightUpsBelow) == ups);

        // 報告された不具合の再現: 右で最小化 → 左で戻す → もう一度、の間ずっと円が出たまま
        Win.ShowWindowAsync(two, 4);
        Sleep(400);
        FocusField();
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        Move(row.X, row.Y);
        IntPtr last = IntPtr.Zero;
        for (int i = 1; i <= 2; i++)
        {
            RightPress();
            RightRelease();
            Check($"再現{i}: 右クリックで最小化", Until(() => Win.IsIconic(one) != Win.IsIconic(two), 2000));
            var down = Win.IsIconic(one) ? one : two;
            if (i == 2) Check("再現2: 戻した窓をもう一度最小化できる", down == last);
            last = down;
            Sleep(700); // 連打扱いにしない
            LeftPress();
            LeftRelease();
            Check($"再現{i}: 左クリックで元に戻る", Until(() => !Win.IsIconic(down) && Win.GetForegroundWindow() == down, 2500));
            Sleep(300);
            Check($"再現{i}: 円は出たまま", PopupVisible());
            Check($"再現{i}: 戻した窓の下に隠れない", OwnProcesses.Contains(Win.Pid(Win.WindowFromPoint(row))) && Win.Pid(Win.WindowFromPoint(row)) == (uint)_app!.Id);
        }
        ShiftRelease();
        Check("再現: Shift を離すと閉じる", Until(() => !PopupVisible(), 1000));
        Win.ShowWindowAsync(one, 4);
        Win.ShowWindowAsync(two, 4);
        Sleep(400);

        // 前面の窓を最小化
        Front(one);
        Move(HomeX, HomeY);
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        Move(row.X, row.Y);
        RightPress();
        Check("（前面の窓を最小化する準備）", Win.GetForegroundWindow() == one);
        RightRelease();
        Check("前面の窓も最小化", Until(() => Win.IsIconic(one), 2000));
        Check("候補の窓が前面にならない", Win.GetForegroundWindow() != Find(PopupTitle));
        // 次に前面になる窓は利用者の窓のことがある。離すだけなので入力は送らない
        ShiftRelease();
        Win.ShowWindowAsync(one, 4);
        Win.ShowWindowAsync(two, 4);
        Sleep(500);
        FocusField();

        foreach (var (label, outside) in new[] { ("中央", false), ("円の外", true) })
        {
            MoveHome();
            ShiftPress();
            Check("（表示）", Until(PopupVisible, 1500));
            if (outside)
            {
                var p = OutsidePoint();
                Move(p.X, p.Y);
            }
            below = Volatile.Read(ref _clicksBelow);
            ups = Volatile.Read(ref _rightUpsBelow);
            RightPress();
            Check($"{label}の右クリックは取消", Until(() => !PopupVisible(), 1000));
            RightRelease();
            ShiftRelease();
            Sleep(150);
            Check($"{label}の右クリックは押しも離しも下へ通さない", Volatile.Read(ref _clicksBelow) == below && Volatile.Read(ref _rightUpsBelow) == ups);
        }

        MoveHome();
        below = Volatile.Read(ref _clicksBelow);
        ups = Volatile.Read(ref _rightUpsBelow);
        RightPress();
        RightRelease();
        Check("円が出ていなければ右クリックは普通に通る", Until(() => Volatile.Read(ref _clicksBelow) == below + 1 && Volatile.Read(ref _rightUpsBelow) == ups + 1, 1000));

        below = Volatile.Read(ref _clicksBelow);
        ShiftPress();
        Sleep(100);
        RightPress();
        RightRelease();
        Sleep(400);
        Check("待ち中の Shift＋右クリックは普通に通り、円は出ない", Volatile.Read(ref _clicksBelow) == below + 1 && !PopupVisible());
        ShiftRelease();
    }

    private static void RightPress()
    {
        Guard(click: true);
        Win.Mouse(RightDown);
        _rightDown = true;
        Sleep(40);
    }

    private static void RightRelease()
    {
        ThrowIfAborted();
        Win.Mouse(RightUp);
        _rightDown = false;
        Sleep(60);
    }

    private static void MiddleClose(IntPtr one, IntPtr two)
    {
        Front(one);
        Front(two); // 最後に使ったのは 2
        var launched = Find($"{LaunchName} 1");
        FocusField();
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        var before = PopupRect();
        var row = RowPoint(TargetName);
        var other = RowPoint(LaunchName);
        Move(row.X, row.Y);
        int below = Volatile.Read(ref _clicksBelow);
        MiddleClick();
        Check("ホイールクリックで最後に使った窓が閉じる", Until(() => !Win.IsWindowVisible(two), 2000));
        Check("閉じるのは1窓だけ", Win.IsWindowVisible(one));
        Check("候補は出たまま", PopupVisible());
        Check("残りの数が出る", Until(() => StatusOf(TargetName) == "残り 1 窓", 1000));
        var after = PopupRect();
        var same = RowPoint(LaunchName);
        var sameTarget = RowPoint(TargetName);
        Check("閉じても枠と円の位置が動かない", after.L == before.L && after.T == before.T
            && same.X == other.X && same.Y == other.Y && sameTarget.X == row.X && sameTarget.Y == row.Y);
        Check("他のアプリは閉じない", Win.IsWindowVisible(launched));
        Check("フォーカスを奪わない", Win.GetForegroundWindow() == _fieldHandle);
        Check("ホイールクリックが下へ抜けない", Volatile.Read(ref _clicksBelow) == below);
        ShiftRelease();
        Check("閉じた行で離すと消える", Until(() => !PopupVisible(), 1000));
        Sleep(600);
        Check("残りの窓へ切り替わらない", Win.GetForegroundWindow() == _fieldHandle);

        // 押した行と離した行が違う
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        row = RowPoint(LaunchName);
        var away = RowPoint(TargetName);
        Move(row.X, row.Y);
        MiddlePress();
        Move(away.X, away.Y);
        MiddleRelease();
        Sleep(400);
        Check("違う行で離したら閉じない", Win.IsWindowVisible(launched) && Win.IsWindowVisible(one));

        Move(row.X, row.Y);
        Sleep(700); // 連打扱いにしない
        MiddleClick();
        Check("登録アプリも閉じる", Until(() => !Win.IsWindowVisible(launched), 2000));
        ShiftRelease();
        Sleep(1500);
        Check("閉じた登録アプリを起動し直さない", Find($"{LaunchName} 1") == IntPtr.Zero);

        FocusField();
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        var outside = OutsidePoint();
        Move(outside.X, outside.Y);
        MiddleClick();
        Check("円の外のホイールクリックは取消", Until(() => !PopupVisible(), 1000) && Win.IsWindowVisible(one));
        ShiftRelease();

        Sleep(700);
        MoveHome();
        ShiftPress();
        Check("（表示）", Until(PopupVisible, 1500));
        row = RowPoint(TargetName);
        Move(row.X, row.Y);
        MiddleClick();
        Check("未保存なら相手の確認画面が出る", Until(() => Find(SaveDialogTitle) != IntPtr.Zero, 3000));
        Check("強制終了しない", Win.IsWindowVisible(one) && !_target!.HasExited);
        ShiftRelease();
        Check("離すと確認画面が前に出る", Until(() => Win.GetForegroundWindow() == Find(SaveDialogTitle), 3000));
    }

    private static void Closing()
    {
        var status = Find(StatusTitle);
        var log = ReportLog("LAST");
        Check("アプリ側にエラーが無い", !log.Contains("エラー") && !log.Contains("失敗"));

        if (AutomationElement.FromHandle(status).GetCurrentPattern(WindowPattern.Pattern) is WindowPattern window) window.Close();
        Check("窓を閉じると終了する", _app!.WaitForExit(5000) && _app.ExitCode == 0);

        FocusField();
        MoveHome();
        ShiftPress();
        Sleep(700);
        Check("終了後は反応しない", Find(PopupTitle) == IntPtr.Zero);
        ShiftRelease();
    }

    // ── 操作 ──

    private static void Guard(bool click = false)
    {
        ThrowIfAborted();
        var front = Win.GetForegroundWindow();
        if (front == IntPtr.Zero || !OwnProcesses.Contains(Win.Pid(front)))
            throw new InvalidOperationException("前面が試験用の窓でないため入力しない");
        if (!click) return;
        Win.GetCursorPos(out var p);
        if (!OwnProcesses.Contains(Win.Pid(Win.WindowFromPoint(p))))
            throw new InvalidOperationException("真下が試験用の窓でないためクリックしない");
    }

    private static void ThrowIfAborted()
    {
        if (_abort is { } reason) throw new InvalidOperationException(reason);
    }

    private static void ShiftPress()
    {
        Guard();
        Win.Key(Shift, 0x2A, up: false);
        _shiftDown = true;
    }

    private static void ShiftRelease()
    {
        ThrowIfAborted();
        Win.Key(Shift, 0x2A, up: true);
        _shiftDown = false;
        Sleep(60);
    }

    private static void Tap(ushort vk, ushort scan)
    {
        Guard();
        Win.Key(vk, scan, up: false);
        Win.Key(vk, scan, up: true);
    }

    private static void LeftPress()
    {
        Guard(click: true);
        Win.Mouse(LeftDown);
        _leftDown = true;
        Sleep(40);
    }

    private static void LeftRelease()
    {
        ThrowIfAborted();
        Win.Mouse(LeftUp);
        _leftDown = false;
        Sleep(60);
    }

    private static void MiddleClick()
    {
        MiddlePress();
        MiddleRelease();
    }

    private static void MiddlePress()
    {
        Guard(click: true);
        Win.Mouse(MiddleDown);
        _middleDown = true;
        Sleep(40);
    }

    private static void MiddleRelease()
    {
        ThrowIfAborted();
        Win.Mouse(MiddleUp);
        _middleDown = false;
        Sleep(60);
    }

    private static void Move(int x, int y)
    {
        ThrowIfAborted();
        OwnMoves[(x, y)] = 0;
        Win.SetCursorPos(x, y);
        Sleep(60);
    }

    private static void FocusField()
    {
        Front(_fieldHandle);
        OnUi(() => _box.Focus());
    }

    private static void Front(IntPtr window)
    {
        ThrowIfAborted();
        if (Win.IsIconic(window)) Win.ShowWindowAsync(window, 9);
        Win.SetForegroundWindow(window);
        if (!Until(() => Win.GetForegroundWindow() == window, 2000))
            throw new InvalidOperationException("試験用の窓を前面にできない");
        Sleep(250);
    }

    // ── 観測 ──

    private static IntPtr Find(string title)
    {
        var h = Win.FindWindow(null, title);
        return h != IntPtr.Zero && OwnProcesses.Contains(Win.Pid(h)) ? h : IntPtr.Zero;
    }

    private static bool PopupVisible()
    {
        var h = Find(PopupTitle);
        return h != IntPtr.Zero && Win.IsWindowVisible(h);
    }

    private static Win.Rc PopupRect()
    {
        Win.GetWindowRect(Find(PopupTitle), out var r);
        return r;
    }

    private static Win.Pt RowPoint(string fileName)
    {
        Sleep(200);
        var r = (FindApp(fileName) ?? throw new InvalidOperationException($"候補に {fileName} のアプリが無い")).Current.BoundingRectangle;
        return new Win.Pt { X = (int)(r.X + r.Width / 2), Y = (int)(r.Y + r.Height / 2) };
    }

    /// <summary>各アプリは Image 要素（AutomationId=app:exe名、HelpText=状態文字列）。</summary>
    private static AutomationElement? FindApp(string fileName) =>
        AutomationElement.FromHandle(Find(PopupTitle)).FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.AutomationIdProperty, "app:" + fileName),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Image)));

    /// <summary>状態文字列（1窓なら空）。アプリが無ければ null。</summary>
    private static string? StatusOf(string fileName) => FindApp(fileName)?.Current.HelpText;

    /// <summary>円の外で、真下が入力先窓になる点（中心から窓の幅の0.6倍より外。窓の正方形の外でもある）。</summary>
    private static Win.Pt OutsidePoint()
    {
        var r = PopupRect();
        int d = (int)((r.R - r.L) * 0.6) + 12, cx = (r.L + r.R) / 2, cy = (r.T + r.B) / 2;
        foreach (var (dx, dy) in new[] { (d, 0), (0, d), (-d, 0), (0, -d) })
        {
            var p = new Win.Pt { X = cx + dx, Y = cy + dy };
            if (Win.WindowFromPoint(p) == _fieldHandle) return p;
        }
        throw new InvalidOperationException("円の外に、真下が入力先窓になる点が無い");
    }

    private static void MoveHome() => Move(HomeX, HomeY);

    private static Win.Pt CursorNow()
    {
        Win.GetCursorPos(out var p);
        return p;
    }

    private static (int X, int Y) Centre(Win.Rc r) => ((r.L + r.R) / 2, (r.T + r.B) / 2);

    private static bool Near((int X, int Y) p, int x, int y) => Math.Abs(p.X - x) <= 2 && Math.Abs(p.Y - y) <= 2;
    private static bool Near(Win.Pt p, int x, int y) => Near((p.X, p.Y), x, y);

    private static string Text() => OnUi(() => _box.Text);
    private static void SetText(string text) => OnUi(() => { _box.Text = text; _box.CaretIndex = text.Length; });
    private static T OnUi<T>(Func<T> get) => _field.Dispatcher.Invoke(get);
    private static void OnUi(Action action) => _field.Dispatcher.Invoke(action);

    private static bool Until(Func<bool> condition, int limit)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < limit)
        {
            ThrowIfAborted();
            if (condition()) return true;
            Thread.Sleep(20);
        }
        return condition();
    }

    private static void Sleep(int milliseconds)
    {
        Thread.Sleep(milliseconds);
        ThrowIfAborted();
    }

    private static void Check(string name, bool ok)
    {
        if (ok) _passed++;
        else _failed++;
        Report.Add($"{(ok ? "PASS" : "FAIL")}  {name}");
    }

    private static Process Start(string exe, params string[] args)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var a in args) info.ArgumentList.Add(a);
        var p = Process.Start(info)!;
        OwnProcesses.Add((uint)p.Id);
        return p;
    }

    private static void Kill(Process? p)
    {
        if (p is null || p.HasExited) return;
        p.Kill();
        p.WaitForExit(5000);
    }
}

/// <summary>人の入力を検知したら試験を中止する。観測だけで、握りつぶさない。</summary>
internal sealed class PhysicalInputWatcher : IDisposable
{
    private readonly Win.HookProc _keyboard, _mouse;
    private readonly IntPtr _keyboardHandle, _mouseHandle;

    internal PhysicalInputWatcher(Action<string> detected, Func<int, int, bool> isOwnMove)
    {
        _keyboard = (code, w, l) =>
        {
            if (code >= 0 && (Marshal.ReadInt32(l, 8) & 0x10) == 0) detected("人のキー入力");
            return Win.CallNextHookEx(IntPtr.Zero, code, w, l);
        };
        _mouse = (code, w, l) =>
        {
            if (code >= 0 && (Marshal.ReadInt32(l, 12) & 0x01) == 0)
            {
                bool own = (int)w == 0x200 && isOwnMove(Marshal.ReadInt32(l, 0), Marshal.ReadInt32(l, 4));
                if (!own) detected("人のマウス操作");
            }
            return Win.CallNextHookEx(IntPtr.Zero, code, w, l);
        };
        var module = Win.GetModuleHandle(null);
        _keyboardHandle = Win.SetWindowsHookEx(13, _keyboard, module, 0);
        _mouseHandle = Win.SetWindowsHookEx(14, _mouse, module, 0);
        if (_keyboardHandle == IntPtr.Zero || _mouseHandle == IntPtr.Zero)
            throw new InvalidOperationException("入力の見張りを開始できない");
    }

    public void Dispose()
    {
        Win.UnhookWindowsHookEx(_keyboardHandle);
        Win.UnhookWindowsHookEx(_mouseHandle);
    }
}
