using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <param name="Note">ホイールボタン・戻る・進むの扱いの記録（合図ではない）。</param>
/// <param name="Button">Note の対象（仮想キー）。</param>
internal readonly record struct InputSignal(HoldSignal Kind, ScreenPoint Point, WheelNote? Note = null, int Button = 0);

/// <summary>
/// 入力の観測。CursorJump の KeyboardHookService の作法（フック内は判定だけ・重い処理は画面側へ投函）を流用し、専用スレッドに分けた。
///
/// 守ること:
/// - 握りつぶすのは次の2つだけ（どちらも 2026-11-22 ユーザー指示。広げない）。
///   1. 円の表示中に押された右ボタンと、その対の離し（下のアプリにメニューを出さない）
///   2. ダブルクリックか分かるまで預かったホイールボタンと、その対の離し（WheelButton。違えば作り直して返す）。
///      （ホイールの長押しで開く方式は 2026-11-23 に廃止）
///      ダブルクリックで開いた円の中央・外のホイールクリック（取消）も含む
///   3. 長押しか分かるまで預かった戻る・進むボタン（設定したどちらか1つ）と、その対の離し（2026-11-26 ユーザー指示。
///      同じ WheelButton の長押し。短押し・動いた・他の入力では作り直して返す）。
///      「離した時: 残す」で残した円の表示中は、それを閉じる長押しか分かるまで預かる（2026-11-28 ユーザー指示）
///   他は必ず CallNextHookEx の値を返す。例外が起きた時も必ず通す。
/// - フック内で画面・ファイル・他プロセスに触れない。遅いと Windows に無言で外される（上限1秒）。
///   例外は、ホイールボタンを預かる前に1回だけ読む窓の情報（相手の応答を待たない読取りだけ。COM は使わない）。
/// - 入力を送るのはフックを抜けた後（WheelButtonSender）。
/// - 外されたら付け直す（HookWatch。2026-12-08 ドック接続の後に円が出なくなった）。
/// </summary>
internal sealed class InputHooks : IDisposable
{
    private readonly Dispatcher _ui;
    private readonly Action<InputSignal> _onSignal;
    private readonly Action<Exception> _onError;
    private readonly Action<string> _log;
    private readonly HookWatch _watch = new(Tuning.HookGraceMilliseconds, Tuning.HookMisses);
    private DispatcherTimer? _watchTimer;
    private long? _noticedAt;
    private readonly Native.HookProc _keyboardProc;
    private readonly Native.HookProc _mouseProc;
    private HoldDetector _detector;
    private HoldDetector? _nextDetector;
    private (TriggerKey Key, int Milliseconds, SideButton Side, KeyOpen Open) _applied;
    private readonly WheelButton _wheel;

    /// <summary>戻る（XBUTTON1）・進む（XBUTTON2）。設定で選んだ方だけ預かる（SideButtons.ModeFor）。</summary>
    private readonly WheelButton _back, _forward;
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

    /// <param name="log">動作状況に書く（画面スレッドで呼ぶ）。</param>
    internal InputHooks(Dispatcher ui, Func<AppSettings> settings, Action<InputSignal> onSignal, Action<Exception> onError, Action<string> log)
    {
        _settings = settings;
        _ui = ui;
        _onSignal = onSignal;
        _onError = onError;
        _log = log;
        _keyboardProc = OnKeyboard;
        _mouseProc = OnMouse;
        _wheel = Button(Native.VK_MBUTTON);
        _back = Button(SideButtons.BackKey);
        _forward = Button(SideButtons.ForwardKey);
        var start = settings();
        TriggerKeys = KeysOf(start.Trigger);
        _applied = (start.Trigger, start.HoldMilliseconds, start.Side, start.KeyOpen);
        _detector = CreateDetector(TriggerKeys, start.HoldMilliseconds, start.Side, start.KeyOpen);
        _thread = new Thread(Run) { IsBackground = true, Name = "InputHooks", Priority = ThreadPriority.Highest };
    }

    private static int[] KeysOf(TriggerKey key) => key switch
    {
        TriggerKey.LeftShift => [Native.VK_LSHIFT],
        TriggerKey.RightShift => [Native.VK_RSHIFT],
        TriggerKey.Ctrl => [Native.VK_LCONTROL, Native.VK_RCONTROL],
        TriggerKey.LeftCtrl => [Native.VK_LCONTROL],
        TriggerKey.RightCtrl => [Native.VK_RCONTROL],
        TriggerKey.Alt => [Native.VK_LMENU, Native.VK_RMENU],
        TriggerKey.LeftAlt => [Native.VK_LMENU],
        TriggerKey.RightAlt => [Native.VK_RMENU],
        TriggerKey.Win => [Native.VK_LWIN, Native.VK_RWIN],
        TriggerKey.LeftWin => [Native.VK_LWIN],
        TriggerKey.RightWin => [Native.VK_RWIN],
        _ => [Native.VK_LSHIFT, Native.VK_RSHIFT],
    };

    /// <summary>
    /// 呼び出しキーと時間の変更。判定は監視のスレッドで差し替える。
    /// ホイールの開き方と待ち時間は判定器に持たせず、押すたびに設定から読む（PressWheel）。
    /// </summary>
    internal void Reload()
    {
        var now = _settings();
        if (_applied == (now.Trigger, now.HoldMilliseconds, now.Side, now.KeyOpen)) return;
        _applied = (now.Trigger, now.HoldMilliseconds, now.Side, now.KeyOpen);
        var keys = KeysOf(now.Trigger);
        TriggerKeys = keys;
        _loop?.BeginInvoke(() =>
        {
            _nextDetector = CreateDetector(keys, now.HoldMilliseconds, now.Side, now.KeyOpen);
            UseNextDetector();
        });
    }

    /// <summary>長押しの最中・表示中には差し替えない（離した合図を失い、円が残る）。</summary>
    private void UseNextDetector()
    {
        if (_nextDetector is not { } next || _detector.IsActive || NeedsButtonClock) return;
        _detector = next;
        _nextDetector = null;
    }

    private HoldDetector CreateDetector(int[] keys, int milliseconds, SideButton side, KeyOpen open)
    {
        var triggers = SideButtons.Triggers(keys, side);
        return new(new HoldOptions(
                // 長押しで開くのはキーと、設定した戻る・進むボタン（ホイールの長押しは 2026-11-23 に廃止）
                triggers,
                milliseconds,
                Watched,
                // CapsLock、かな、漢字、IMEオン/オフ、英数・ひらがな・半角/全角、文字の直接入力
                new HashSet<int> { 0x14, 0x15, 0x16, 0x19, 0x1A, 0xE7, 0xF0, 0xF1, 0xF2, 0xF3, 0xF4, 0xF5 },
                Native.VK_MBUTTON,
                // キーの2回押し（2026-12-08）。戻る・進むボタンはいつも長押し
                HoldKeys: open == KeyOpen.DoublePress ? triggers.Where(SideButtons.IsButton).ToHashSet() : null,
                DoubleKeys: open == KeyOpen.Hold ? null : keys.ToHashSet()),
            IsHeld,
            () => ShowGuard.MayShow(_settings()),
            // 設定の参照を読むだけ（ファイルに触れない）。開く時に毎回読むので、判定器の作り直しは要らない。
            // キーボードと戻る・進むで別の設定（2026-11-29 ユーザー指示）
            key => _settings().KeepsOpen(side: SideButtons.IsButton(key)));
    }

    // 預かった押下は Windows の押下状態に出ない
    private bool IsHeld(int key) => Native.IsKeyDown(key)
        || (key == Native.VK_MBUTTON && _wheel.IsPressed)
        || (key == SideButtons.BackKey && _back.IsPressed)
        || (key == SideButtons.ForwardKey && _forward.IsPressed);

    private WheelButton Button(int key) =>
        new(key, Tuning.WheelHoldMovePixels, Tuning.ReleaseUnseenMilliseconds, step => Return(key, step), note => Note(key, note));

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

            if (!Hook(out int error)) throw new Win32Exception(error);
            _watchTimer = new DispatcherTimer(DispatcherPriority.Background, _loop) { Interval = TimeSpan.FromMilliseconds(Tuning.HookCheckMilliseconds) };
            _watchTimer.Tick += OnWatch;
            _watchTimer.Start();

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
            var back = _back.Stop();
            var forward = _forward.Stop();
            Unhook();
            WheelButtonSender.Send(Native.VK_MBUTTON, left.SendDown, left.SendUp, left.At);
            WheelButtonSender.Send(SideButtons.BackKey, back.SendDown, back.SendUp, back.At);
            WheelButtonSender.Send(SideButtons.ForwardKey, forward.SendDown, forward.SendUp, forward.At);
            _ready.Set();
        }
    }

    /// <summary>
    /// フックを付ける。付いていれば、新しく付けてから古い方を外す（その間は入力を処理しないので、取りこぼしも二重もない）。
    /// 付けられなければ今のまま。
    /// </summary>
    private bool Hook(out int error)
    {
        var module = Native.GetModuleHandle(null);
        var keyboard = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyboardProc, module, 0);
        error = keyboard == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
        var mouse = keyboard == IntPtr.Zero ? IntPtr.Zero : Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, module, 0);
        if (keyboard != IntPtr.Zero && mouse == IntPtr.Zero) error = Marshal.GetLastWin32Error();
        if (mouse == IntPtr.Zero)
        {
            if (keyboard != IntPtr.Zero) Native.UnhookWindowsHookEx(keyboard);
            return false;
        }
        Unhook(); // Windows に外されていた物は、外しても何も起きない
        _keyboard = keyboard;
        _mouse = mouse;
        _watch.Seen((uint)Environment.TickCount);
        return true;
    }

    /// <summary>Windows が数えた最後の入力が、フックに来ていなければ付け直す。</summary>
    private void OnWatch(object? sender, EventArgs e)
    {
        try
        {
            var info = new Native.LASTINPUTINFO { Size = (uint)Marshal.SizeOf<Native.LASTINPUTINFO>() };
            if (!Native.GetLastInputInfo(ref info)) return;
            if (!_watch.Check(info.Time, (uint)Environment.TickCount, InputReach.CanSeeRelease)) return;
            if (!Hook(out _)) return; // 次の確認でまた試す

            long now = Environment.TickCount64;
            if (now - _noticedAt < Tuning.HookNoticeMilliseconds) return; // 初回（null）は比較が偽になり、書く
            _noticedAt = now;
            _ui.BeginInvoke(() => _log(Strings.InputRehooked));
        }
        catch (Exception ex) { Fail(ex); }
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
            long now = Environment.TickCount64;
            // 判定器の時計はホイールの側が回す（HoldDetector.Tick）。戻る・進むは預かっている間だけ、その後で合わせる
            var signals = new[]
            {
                _wheel.Tick(_detector, now, InputReach.CanSeeRelease),
                _back.NeedsClock ? _back.Tick(_detector, now, InputReach.CanSeeRelease) : HoldSignal.None,
                _forward.NeedsClock ? _forward.Tick(_detector, now, InputReach.CanSeeRelease) : HoldSignal.None,
            };
            if (!NeedsClock) _timer!.Stop();
            foreach (var signal in signals)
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
                _watch.Seen((uint)Environment.TickCount);
                UseNextDetector();
                var data = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
                int key = Normalize(data);
                // テンキーと Shift の併用時に Windows が作る偽の Shift は、走査コードに 0x200 が立つ
                bool synthetic = key is Native.VK_LSHIFT or Native.VK_RSHIFT && (data.ScanCode & 0x200) != 0;
                int message = (int)wParam;
                var signal = HoldSignal.None;

                if (message is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN)
                    signal = _detector.KeyDown(key, Environment.TickCount64, synthetic, injected: (data.Flags & Native.LLKHF_INJECTED) != 0);
                else if (message is Native.WM_KEYUP or Native.WM_SYSKEYUP)
                    signal = _detector.KeyUp(key, synthetic, Environment.TickCount64);

                if (message is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN) InterruptButtons(null, WheelNote.OtherInput);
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
            if (code >= 0) _watch.Seen((uint)Environment.TickCount);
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
            else if (code >= 0 && (message is Native.WM_XBUTTONDOWN or Native.WM_XBUTTONUP
                || (message == Native.WM_MOUSEMOVE && (_back.IsUndecided || _forward.IsUndecided))))
            {
                var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                if (data.ExtraInfo == WheelButtonSender.Mark) return Native.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);

                var point = new ScreenPoint(data.Point.X, data.Point.Y);
                if (message == Native.WM_MOUSEMOVE)
                {
                    _back.Move(_detector, point);
                    _forward.Move(_detector, point);
                }
                else
                {
                    // どちらのボタンかは mouseData の上位語（1=戻る、2=進む。公式仕様）
                    int key = (data.MouseData >> 16) == 2 ? SideButtons.ForwardKey : SideButtons.BackKey;
                    var side = key == SideButtons.ForwardKey ? _forward : _back;
                    if (message == Native.WM_XBUTTONDOWN) InterruptButtons(side, WheelNote.OtherInput);
                    var result = message == Native.WM_XBUTTONDOWN ? PressSide(side, key, point) : side.Up(_detector, Environment.TickCount64);
                    Report(result.Signal, point);
                    SyncClock();
                    if (result.Swallow) return new IntPtr(1);
                }
            }
            if (code >= 0 && message is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN or Native.WM_MBUTTONDOWN)
                InterruptButtons(message == Native.WM_MBUTTONDOWN ? _wheel : null, WheelNote.OtherInput);
            else if (code >= 0 && message is Native.WM_MOUSEWHEEL or Native.WM_MOUSEHWHEEL)
                InterruptButtons(null, WheelNote.Scrolled);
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

            // 移動は大量に来るので、待機中と同じく何もせず通す。2回押しの間のクリック・ホイールは1回目を取り消す
            if (code >= 0 && (_detector.IsActive || _detector.IsTapPending))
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

    /// <summary>
    /// 預かっている途中のボタン（except 以外）に「他の入力が来た」と知らせ、預かった分を返させる。
    /// 押した物自身は除く。ホイールの押下はホイールの側が自分で判断する（PressWheel）。
    /// </summary>
    private void InterruptButtons(WheelButton? except, WheelNote reason)
    {
        foreach (var button in new[] { _wheel, _back, _forward })
            if (!ReferenceEquals(button, except) && button.IsUndecided) button.Interrupt(_detector, reason);
    }

    /// <summary>戻る・進むの押下。設定したボタンだけ長押しの候補として預かる（他は素通し）。</summary>
    private WheelResult PressSide(WheelButton side, int key, ScreenPoint point)
    {
        UseNextDetector();
        var settings = _settings();
        var mode = SideButtons.ModeFor(settings.Side, key);
        // 設定していないボタンと、ダブルクリックで開いた円の表示中は、今までどおり何も預からない（止める例外を広げない）。
        // 「残す」で残した円の表示中は、もう一度の長押しで閉じるために預かる（2026-11-28 ユーザー指示）
        if (mode == WheelOpen.Off || (_detector.IsLatched && !_detector.IsKept)) return default;
        return side.Down(_detector, point, Environment.TickCount64, mode, 0, Blocked, _menu?.TakesClick(point) == true);

        WheelNote? Blocked() =>
            !InputReach.CanSendTo(point.X, point.Y) ? WheelNote.CannotReach
            : !ShowGuard.MayShow(settings, readStoreId: false) ? WheelNote.Suppressed
            : null;
    }

    private bool NeedsButtonClock => _wheel.NeedsClock || _back.NeedsClock || _forward.NeedsClock;

    private bool NeedsClock => _detector.IsActive || NeedsButtonClock;

    private void SyncClock()
    {
        bool needed = NeedsClock;
        if (_timer!.IsEnabled != needed) _timer.IsEnabled = needed;
    }

    private void Note(int button, WheelNote note) =>
        _ui.BeginInvoke(() => _onSignal(new InputSignal(HoldSignal.None, default, note, button)));

    /// <summary>送るのはフックを抜けてから（中で送ると、フックが入れ子で呼ばれる）。</summary>
    private void Return(int button, WheelStep step)
    {
        if (!step.SendDown && !step.SendUp) return;
        _loop?.BeginInvoke(DispatcherPriority.Send, () => WheelButtonSender.Send(button, step.SendDown, step.SendUp, step.At));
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
