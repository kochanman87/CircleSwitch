using System;

namespace CircleSwitch.Core;

/// <summary>ホイールボタンでの開き方（呼び出しキーに加えて）。</summary>
/// <remarks>
/// Hold（長押し）は 2026-11-23 に廃止（ユーザー指示。開き方は「ダブルクリック／使わない」の2択）。
/// 古い設定ファイルを読めるよう値は残し、AppSettings.Normalize で Off に読み替える。本番では WheelButton に渡らない。
/// </remarks>
public enum WheelOpen { Hold, DoubleClick, Off }

/// <summary>ホイールボタンをどう扱ったか。「開かない」時に理由が分かるよう、動作状況に出す（保存しない）。</summary>
public enum WheelNote { Opened, Clicked, Moved, OtherInput, Scrolled, OtherHeld, Busy, CannotReach, Suppressed, Lost }

/// <param name="Swallow">本物の入力を止めるか。</param>
public readonly record struct WheelResult(bool Swallow, HoldSignal Signal = HoldSignal.None);

/// <summary>
/// ホイールボタンの判断の全部（預かり＝WheelPressGate、円の状態＝HoldDetector）。Windows の呼出しは持たない。
/// - 長押し: 押して待つと開く。離すのが「キーを離す」の代わり。2026-11-23 廃止（設定からは渡らない。判定は残してある）。
/// - ダブルクリック: 2回目の押下で開く。離すキーが無いので、閉じるのは中央か外のクリック、
///   またはアプリの左クリック（HoldDetector.Click。2026-11-23 ユーザー決定）。
///   1回目は2回目が来ないと分かるまで預かる（先に届けるとタブが閉じる・貼り付くため）。
/// 判定器は設定変更で差し替わるので、毎回受け取る。1本のスレッドからだけ呼ぶ。
/// </summary>
/// <param name="send">入力を作って送る（フックを抜けてから送ること）。</param>
/// <param name="note">扱いの記録。</param>
public sealed class WheelButton(int button, int moveLimit, int unseenLimit, Action<WheelStep> send, Action<WheelNote> note)
{
    private readonly WheelPressGate _gate = new();
    private bool _double;
    private long _since, _window;

    public bool IsPressed => _gate.IsPressed;
    public bool IsUndecided => _gate.IsWaiting || _gate.IsBetween;

    /// <summary>時計を回しておく必要があるか。</summary>
    public bool NeedsClock => _gate.IsPressed || _gate.IsBetween;

    /// <param name="blocked">預かってはいけない理由。無ければ null。</param>
    /// <param name="onMenu">表示中の円・外周の上か。</param>
    public WheelResult Down(HoldDetector detector, ScreenPoint point, long now, WheelOpen mode, int doubleWindow,
        Func<WheelNote?> blocked, bool onMenu)
    {
        var signal = HoldSignal.None;
        if (_gate.IsPressed)
        {
            // 前の離しを見逃していた。残すと「既に押されている」扱いで、次が開かない
            send(_gate.Abandon());
            signal = detector.Lose();
            note(WheelNote.Lost);
        }

        if (_gate.IsBetween)
        {
            bool second = mode == WheelOpen.DoubleClick && now - _since <= _window
                && !_gate.MovedAway(point, moveLimit) && blocked() is null;
            if (second && detector.Latch(now) == HoldSignal.Show)
            {
                _gate.TakeOver();
                note(WheelNote.Opened);
                return new WheelResult(true, HoldSignal.Show);
            }
            send(_gate.ReturnNow());
            note(WheelNote.Clicked);
        }

        if (mode == WheelOpen.Hold && detector.IsKept)
        {
            // 「残す」で残した円（2026-11-28 ユーザー指示）: もう一度の長押しで閉じる。分かるまで預かり、
            // 短押しなら普通のクリックとして返す（円は残る）。押したままの連打など、数えない押下は今までどおり素通し
            detector.KeyDown(button, now);
            bool closing = detector.IsClosing;
            _double = false;
            _since = now;
            _window = doubleWindow;
            var held = _gate.Down(point, closing);
            send(held);
            return new WheelResult(held.Swallow, signal);
        }

        if (detector.IsLatched)
        {
            // 円の上なら円が受け取る（閉じる操作）。中央・外は取消にし、開いた時と同じボタンを下へ渡さない
            if (onMenu) return new WheelResult(false, signal);
            _gate.TakeOver();
            return new WheelResult(true, detector.PointerDown(onMenu: false));
        }

        bool take = false;
        if (mode != WheelOpen.Off)
        {
            if (detector.IsActive)
            {
                if (!detector.IsShowing) note(WheelNote.Busy);
            }
            else if (blocked() is { } reason) note(reason);
            else if (mode == WheelOpen.Hold)
            {
                detector.KeyDown(button, now);
                take = detector.IsWaiting;
                if (!take)
                {
                    detector.Lose();
                    note(WheelNote.OtherHeld);
                }
            }
            else
            {
                take = detector.IsFree(now);
                if (!take) note(WheelNote.OtherHeld);
            }
        }

        _double = mode == WheelOpen.DoubleClick;
        _since = now;
        _window = doubleWindow;
        var step = _gate.Down(point, take);
        send(step);
        return new WheelResult(step.Swallow, signal);
    }

    public WheelResult Up(HoldDetector detector, long now)
    {
        if (_double && _gate.IsWaiting && now - _since <= _window)
        {
            _since = now;
            return new WheelResult(_gate.Pause().Swallow);
        }

        var step = _gate.Up();
        if (!step.Swallow) return default;
        if (step.SendDown) note(WheelNote.Clicked);
        var signal = detector.KeyUp(button);
        send(step);
        return new WheelResult(true, signal);
    }

    public void Move(HoldDetector detector, ScreenPoint point)
    {
        if (_gate.MovedAway(point, moveLimit)) Interrupt(detector, WheelNote.Moved);
    }

    /// <summary>決まる前に他の操作が来た。預かった分をすぐ返す。</summary>
    public void Interrupt(HoldDetector detector, WheelNote reason)
    {
        if (!IsUndecided) return;
        // 長押しの候補から外す。残した円を閉じる長押しの途中なら、閉じる判定だけやめる（円は残す）
        if (!_double)
        {
            if (detector.IsClosing) detector.CancelClose();
            else detector.PointerDown(onMenu: false);
        }
        send(_gate.ReturnNow());
        note(reason);
    }

    public HoldSignal Tick(HoldDetector detector, long now, Func<bool> canSeeRelease)
    {
        if (_double && IsUndecided && now - _since > _window)
        {
            send(_gate.ReturnNow());
            note(WheelNote.Clicked);
        }

        bool watched = _gate.IsPressed || detector.IsLatched;
        if (_gate.LostRelease(!watched || canSeeRelease(), now, unseenLimit))
        {
            send(_gate.Abandon());
            note(WheelNote.Lost);
            return detector.Lose();
        }

        var signal = detector.Tick(now);
        if (!_double && _gate.IsWaiting && detector.ClosedByHold(button))
        {
            // この押下の長押しで残した円を閉じた。押しも離しも下へ渡さない
            _gate.TakeOver();
        }
        else if (!_double && _gate.IsWaiting && !detector.IsWaiting && !detector.IsClosing)
        {
            send(_gate.Follow(waiting: false, showing: detector.IsShowing));
            note(detector.IsShowing ? WheelNote.Opened : WheelNote.Suppressed);
        }
        return signal;
    }

    /// <summary>終了。押しっぱなしを残さない。</summary>
    public WheelStep Stop() => _gate.IsBetween ? _gate.ReturnNow() : _gate.Abandon();
}
