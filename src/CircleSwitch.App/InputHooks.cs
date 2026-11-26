using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <param name="Note">ホイールボタンの扱いの記録（合図ではない）。</param>
internal readonly record struct InputSignal(HoldSignal Kind, ScreenPoint Point, WheelNote? Note = null);

/// <summary>
/// 入力の観測。CursorJump の KeyboardHookService の作法（フック内は判定だけ・重い処理は画面側へ投函）を流用し、専用スレッドに分けた。
///
/// 守ること:
/// - 握りつぶすのは次の2つだけ（どちらも 2026-11-22 ユーザー指示。広げない）。
///   1. 円の表示中に押された右ボタンと、その対の離し（下のアプリにメニューを出さない）
///   2. ダブルクリックか分かるまで預かったホイールボタンと、その対の離し（WheelButton。違えば作り直して返す）。
///      （ホイールの長押しで開く方式は 2026-11-23 に廃止）
///      ダブルクリックで開いた円の中央・外のホイールクリック（取消）も含む
///   他は必ず CallNextHookEx の値を返す。例外が起きた時も必ず通す。
/// - フック内で画面・ファイル・他プロセスに触れない。遅いと Windows に無言で外される（上限1秒）。
///   例外は、ホイールボタンを預かる前に1回だけ読む窓の情報（相手の応答を待たない読取りだけ。COM は使わない）。
/// - 入力を送るのはフックを抜けた後（WheelButtonSender）。
/// </summary>
internal sealed class InputHooks : IDisposable
{
    private readonly Dispatcher _ui;
    private readonly Action<InputSignal> _onSignal;
    private readonly Action<Exception> _onError;
    private readonly Native.HookProc _keyboardProc;
    private readonly Native.HookProc _mouseProc;
    private HoldDetector _detector;
    private HoldDetector? _nextDetector;
    private (TriggerKey Key, int Milliseconds) _applied;
    private readonly WheelButton _wheel;
    private readonly Func<AppSettings> _settings;
    private readonly Thread _thread;
    private readonly RightButtonGate _right = new();
    private readonly ManualResetEventSlim _ready = new();
    private Dispatcher? _loop;
    private DispatcherTimer? _timer;
    private IntPtr _keyboard, _mouse;
    private Exception? _startError;

    // 画面側が書き、フック側が読む。参照の差し替えなので途中の値は見えない。
    private volatile MenuShape? _menu;
    private volatile TestArea? _test;

    private sealed record TestArea(ScreenRect Rect);

    /// <summary>「他に押されている物」として見るキーとボタン。設定画面の試す欄も同じ物を使う。</summary>
    internal static readonly int[] Watched =
    [
        Native.VK_LSHIFT, Native.VK_RSHIFT, Native.VK_LCONTROL, Native.VK_RCONTROL,
        Native.VK_LMENU, Native.VK_RMENU, Native.VK_LWIN, Native.VK_RWIN,
        Native.VK_LBUTTON, Native.VK_RBUTTON, Native.VK_MBUTTON, Native.VK_XBUTTON1, Native.VK_XBUTTON2,
    ];

    internal int[] TriggerKeys { get; private set; }

    internal InputHooks(Dispatcher ui, Func<AppSettings> settings, Action<InputSignal> onSignal, Action<Exception> onError)
    {
        _settings = settings;
        _ui = ui;
        _onSignal = onSignal;
        _onError = onError;
        _keyboardProc = OnKeyboard;
        _mouseProc = OnMouse;
        _wheel = new WheelButton(Native.VK_MBUTTON, Tuning.WheelHoldMovePixels, Tuning.ReleaseUnseenMilliseconds, Return, Note);
        var start = settings();
        TriggerKeys = KeysOf(start.Trigger);
        _applied = (start.Trigger, start.HoldMilliseconds);
        _detector = CreateDetector(TriggerKeys, start.HoldMilliseconds);
        _thread = new Thread(Run) { IsBackground = true, Name = "InputHooks", Priority = ThreadPriority.Highest };
    }

    private static int[] KeysOf(TriggerKey key) => key switch
    {
        TriggerKey.LeftShift => [Native.VK_LSHIFT],
        TriggerKey.RightShift => [Native.VK_RSHIFT],
        TriggerKey.Ctrl => [Native.VK_LCONTROL, Native.VK_RCONTROL],
        TriggerKey.LeftCtrl => [Native.VK_LCONTROL],
        TriggerKey.RightCtrl => [Native.VK_RCONTROL],
        _ => [Native.VK_LSHIFT, Native.VK_RSHIFT],
    };

    /// <summary>
    /// 呼び出しキーと時間の変更。判定は監視のスレッドで差し替える。
    /// ホイールの開き方と待ち時間は判定器に持たせず、押すたびに設定から読む（PressWheel）。
    /// </summary>
    internal void Reload()
    {
        var now = _settings();
        if (_applied == (now.Trigger, now.HoldMilliseconds)) return;
        _applied = (now.Trigger, now.HoldMilliseconds);
        var keys = KeysOf(now.Trigger);
        TriggerKeys = keys;
        _loop?.BeginInvoke(() =>
        {
            _nextDetector = CreateDetector(keys, now.HoldMilliseconds);
            UseNextDetector();
        });
    }

    /// <summary>長押しの最中・表示中には差し替えない（離した合図を失い、円が残る）。</summary>
    private void UseNextDetector()
    {
        if (_nextDetector is not { } next || _detector.IsActive || _wheel.NeedsClock) return;
        _detector = next;
        _nextDetector = null;
    }

    private HoldDetector CreateDetector(int[] keys, int milliseconds) =>
        new(new HoldOptions(
                // 長押しで開くのはキーだけ（ホイールの長押しは 2026-11-23 に廃止）
                new HashSet<int>(keys),
                milliseconds,
                Watched,
                // CapsLock、かな、漢字、IMEオン/オフ、英数・ひらがな・半角/全角、文字の直接入力
                new HashSet<int> { 0x14, 0x15, 0x16, 0x19, 0x1A, 0xE7, 0xF0, 0xF1, 0xF2, 0xF3, 0xF4, 0xF5 },
                Native.VK_MBUTTON),
            IsHeld,
            () => ShowGuard.MayShow(_settings()));

    // 預かった押下は Windows の押下状態に出ない
    private bool IsHeld(int key) => Native.IsKeyDown(key) || (key == Native.VK_MBUTTON && _wheel.IsPressed);

    internal void Start()
    {
        _thread.Start();
        _ready.Wait();
        if (_startError is not null) throw new InvalidOperationException("入力の監視を開始できない", _startError);
    }

    internal void SetMenu(MenuShape? menu) => _menu = menu;

    internal void SetTestArea(ScreenRect? area) => _test = area is { } rect ? new TestArea(rect) : null;

    /// <summary>円を出せなかった。「出ている」扱いを残さない（右クリックを止め続ける）。</summary>
    internal void ShowFailed() => _loop?.BeginInvoke(() =>
    {
        _detector.Lose();
        SyncClock();
    });

    /// <param name="target">押した物（画面側が押した時に調べる）。閉じるかは判定器が決める。</param>
    internal void Click(ScreenPoint point, ClickTarget target) =>
        _loop?.BeginInvoke(() =>
        {
            Report(_detector.Click(target), point);
            SyncClock();
        });

    private void Run()
    {
        try
        {
            _loop = Dispatcher.CurrentDispatcher;
            _timer = new DispatcherTimer(DispatcherPriority.Send, _loop) { Interval = TimeSpan.FromMilliseconds(Tuning.PollMilliseconds) };
            _timer.Tick += OnTick;

            var module = Native.GetModuleHandle(null);
            _keyboard = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyboardProc, module, 0);
            if (_keyboard == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            _mouse = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, module, 0);
            if (_mouse == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());

            _ready.Set();
            Dispatcher.Run();
        }
        catch (Exception e)
        {
            if (_ready.IsSet) Fail(e);
            else _startError = e;
        }
        finally
        {
            // 送る予約は終了で捨てられるので、直接送る
            var left = _wheel.Stop();
            Unhook();
            WheelButtonSender.Send(left.SendDown, left.SendUp, left.At);
            _ready.Set();
        }
    }

    private void Unhook()
    {
        if (_keyboard != IntPtr.Zero) Native.UnhookWindowsHookEx(_keyboard);
        if (_mouse != IntPtr.Zero) Native.UnhookWindowsHookEx(_mouse);
        _keyboard = _mouse = IntPtr.Zero;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        try
        {
            var signal = _wheel.Tick(_detector, Environment.TickCount64, InputReach.CanSeeRelease);
            if (!NeedsClock) _timer!.Stop();
            if (signal != HoldSignal.None) Report(signal, Native.CursorPosition());
        }
        catch (Exception ex) { Fail(ex); }
    }

    private IntPtr OnKeyboard(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (code >= 0)
            {
                UseNextDetector();
                var data = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
                int key = Normalize(data);
                // テンキーと Shift の併用時に Windows が作る偽の Shift は、走査コードに 0x200 が立つ
                bool synthetic = key is Native.VK_LSHIFT or Native.VK_RSHIFT && (data.ScanCode & 0x200) != 0;
                int message = (int)wParam;
                var signal = HoldSignal.None;

                if (message is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN)
                    signal = _detector.KeyDown(key, Environment.TickCount64, synthetic);
                else if (message is Native.WM_KEYUP or Native.WM_SYSKEYUP)
                    signal = _detector.KeyUp(key, synthetic);

                if (message is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN) _wheel.Interrupt(_detector, WheelNote.OtherInput);
                SyncClock();
                if (signal != HoldSignal.None) Report(signal, Native.CursorPosition());
            }
        }
        catch (Exception ex) { Fail(ex); }
        return Native.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            int message = (int)wParam;
            if (code >= 0 && (message is Native.WM_MBUTTONDOWN or Native.WM_MBUTTONUP
                || (message == Native.WM_MOUSEMOVE && _wheel.IsUndecided)))
            {
                var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                if (data.ExtraInfo == WheelButtonSender.Mark) return Native.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);

                var point = new ScreenPoint(data.Point.X, data.Point.Y);
                if (message == Native.WM_MOUSEMOVE) _wheel.Move(_detector, point);
                else
                {
                    var result = message == Native.WM_MBUTTONDOWN ? PressWheel(point) : _wheel.Up(_detector, Environment.TickCount64);
                    Report(result.Signal, point);
                    SyncClock();
                    if (result.Swallow) return new IntPtr(1);
                }
            }
            else if (code >= 0 && _wheel.IsUndecided)
            {
                if (message is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN or Native.WM_XBUTTONDOWN)
                    _wheel.Interrupt(_detector, WheelNote.OtherInput);
                else if (message is Native.WM_MOUSEWHEEL or Native.WM_MOUSEHWHEEL)
                    _wheel.Interrupt(_detector, WheelNote.Scrolled);
            }
            // 右ボタン。離しは、円が消えた後でも対になる分を止める
            if (code >= 0 && message == Native.WM_RBUTTONDOWN && _right.Down(_detector.IsShowing))
            {
                var point = PointOf(lParam);
                Report(_detector.RightDown(_menu?.TakesClick(point) == true), point);
                return new IntPtr(1);
            }
            if (code >= 0 && message == Native.WM_RBUTTONUP && _right.Up())
            {
                Report(HoldSignal.RightReleased, PointOf(lParam));
                return new IntPtr(1);
            }

            // 移動は大量に来るので、待機中と同じく何もせず通す
            if (code >= 0 && _detector.IsActive)
            {
                bool wheel = message is Native.WM_MOUSEWHEEL or Native.WM_MOUSEHWHEEL;
                bool press = message is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN or Native.WM_MBUTTONDOWN or Native.WM_XBUTTONDOWN;
                if (wheel || press)
                {
                    var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                    var point = new ScreenPoint(data.Point.X, data.Point.Y);
                    var menu = _menu;
                    var signal = wheel
                        ? OnWheel(message, data, point, menu)
                        : _detector.PointerDown(menu?.TakesClick(point) == true);
                    if (signal != HoldSignal.None) Report(signal, point);
                }
            }
        }
        catch (Exception ex) { Fail(ex); }
        return Native.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    private WheelResult PressWheel(ScreenPoint point)
    {
        UseNextDetector();
        var settings = _settings();
        // 設定ファイルの値（Normalize で範囲内）。Windows のダブルクリック時間の方が短ければそちら
        int window = Math.Min((int)Native.GetDoubleClickTime(), settings.WheelDoubleClickMilliseconds);
        // 試す欄の上は預からない。別の窓が上に重なっていれば、いつもどおり
        bool testing = _test is { Rect: var r } && point.X >= r.Left && point.X < r.Right && point.Y >= r.Top && point.Y < r.Bottom
            && InputReach.IsOwn(point.X, point.Y);
        var mode = testing ? WheelOpen.Off : settings.Wheel;
        return _wheel.Down(_detector, point, Environment.TickCount64, mode, window, Blocked,
            _menu?.TakesClick(point) == true);

        WheelNote? Blocked() =>
            !InputReach.CanSendTo(point.X, point.Y) ? WheelNote.CannotReach
            : !ShowGuard.MayShow(settings, readStoreId: false) ? WheelNote.Suppressed
            : null;
    }

    private bool NeedsClock => _detector.IsActive || _wheel.NeedsClock;

    private void SyncClock()
    {
        bool needed = NeedsClock;
        if (_timer!.IsEnabled != needed) _timer.IsEnabled = needed;
    }

    private void Note(WheelNote note) =>
        _ui.BeginInvoke(() => _onSignal(new InputSignal(HoldSignal.None, default, note)));

    /// <summary>送るのはフックを抜けてから（中で送ると、フックが入れ子で呼ばれる）。</summary>
    private void Return(WheelStep step)
    {
        if (!step.SendDown && !step.SendUp) return;
        _loop?.BeginInvoke(DispatcherPriority.Send, () => WheelButtonSender.Send(step.SendDown, step.SendUp, step.At));
    }

    private HoldSignal OnWheel(int message, Native.MSLLHOOKSTRUCT data, ScreenPoint point, MenuShape? menu)
    {
        if (!_detector.IsShowing || menu?.CanPage(point) != true) return _detector.Wheel();
        // ホイールクリック・右クリック中の手ぶれで送ると、押した物と違う窓を操作する（止めた右ボタンは押下状態に出ない）
        if (_right.Held || Native.IsKeyDown(Native.VK_MBUTTON) || message != Native.WM_MOUSEWHEEL) return HoldSignal.None;

        int delta = (short)(data.MouseData >> 16);
        return delta == 0 ? HoldSignal.None : _detector.Wheel(delta < 0 ? 1 : -1);
    }

    private static ScreenPoint PointOf(IntPtr lParam)
    {
        var p = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam).Point;
        return new ScreenPoint(p.X, p.Y);
    }

    /// <summary>左右の区別が無い修飾キーを、左右どちらかに直す（他アプリが作った入力向け）。</summary>
    private static int Normalize(Native.KBDLLHOOKSTRUCT data)
    {
        bool extended = (data.Flags & 1) != 0;
        return (int)data.VkCode switch
        {
            Native.VK_SHIFT => (data.ScanCode & 0xFF) == 0x36 ? Native.VK_RSHIFT : Native.VK_LSHIFT,
            Native.VK_CONTROL => extended ? Native.VK_RCONTROL : Native.VK_LCONTROL,
            Native.VK_MENU => extended ? Native.VK_RMENU : Native.VK_LMENU,
            var key => key,
        };
    }

    private void Report(HoldSignal kind, ScreenPoint point)
    {
        if (kind == HoldSignal.None) return;
        var signal = new InputSignal(kind, point);
        _ui.BeginInvoke(DispatcherPriority.Send, () => _onSignal(signal));
    }

    private void Fail(Exception e)
    {
        // フックの外へ例外を出さない。画面側が終了処理中なら通知先も無い。
        try { _ui.BeginInvoke(() => _onError(e)); }
        catch (InvalidOperationException) { }
    }

    public void Dispose()
    {
        var loop = _loop;
        if (loop is null) return;
        loop.BeginInvokeShutdown(DispatcherPriority.Send);
        // 戻らなくても、プロセス終了時に Windows がフックを外す
        _thread.Join(TimeSpan.FromSeconds(1));
    }
}
