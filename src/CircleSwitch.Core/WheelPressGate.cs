using System;

namespace CircleSwitch.Core;

/// <param name="Swallow">本物の入力を止めるか。</param>
/// <param name="SendDown">預かった押下を作って送る。</param>
/// <param name="SendUp">離しを作って送る。</param>
/// <param name="At">押下を返す場所＝本物が押された所（動いた先で返すと隣の物を押す）。</param>
public readonly record struct WheelStep(bool Swallow, bool SendDown = false, bool SendUp = false, ScreenPoint? At = null);

/// <summary>
/// ホイールボタンの預かりと返し（2026-11-22 ユーザー指示「ホイール長押しで開く」）。
/// - 長押しか分かるまで押下を預かる。
/// - 短押し・動かした・他の入力が混ざった → 預かった押下を返す。普通のクリック・ドラッグとして届く。
/// - 長押しになった → 押しも離しも下へ渡さない。
/// 止めた押下には、その離しも必ず止める（片方だけ届かせない）。作って送った押下には、必ず離しも送る。
/// 入力は自分では送らない。1本のスレッドからだけ呼ぶ。
/// </summary>
public sealed class WheelPressGate
{
    private enum State { Idle, Waiting, Between, Returned, Holding, SwallowUp }

    private State _state;
    private ScreenPoint _start;
    private long? _unseenSince;

    /// <summary>物理的に押されたままか（止めた押下は Windows の押下状態に出ない）。</summary>
    public bool IsPressed => _state is State.Waiting or State.Returned or State.Holding;

    public bool IsWaiting => _state == State.Waiting;

    /// <summary>ダブルクリック待ちで、1回目のクリックを丸ごと預かっている。</summary>
    public bool IsBetween => _state == State.Between;

    /// <summary>1回目の離しも預かる。</summary>
    public WheelStep Pause()
    {
        if (_state != State.Waiting) return default;
        _state = State.Between;
        return new WheelStep(true);
    }

    /// <summary>今の押下と、その離しを下へ渡さない（ダブルクリックの2回目、中央・外での取消）。</summary>
    public void TakeOver()
    {
        _state = State.Holding;
        _unseenSince = null;
    }

    /// <summary>預かった分を今返す。押している最中なら押しだけ、離した後なら1クリック分。</summary>
    public WheelStep ReturnNow()
    {
        if (_state == State.Waiting)
        {
            _state = State.Returned;
            return new WheelStep(false, SendDown: true, At: _start);
        }
        if (_state != State.Between) return default;
        _state = State.Idle;
        return new WheelStep(false, SendDown: true, SendUp: true, At: _start);
    }

    /// <param name="take">預かるか（長押しの候補か）。</param>
    public WheelStep Down(ScreenPoint point, bool take)
    {
        // 前の離しを見逃していた。返した押下が残っていれば先に離す
        bool sendUp = _state == State.Returned;
        _state = take ? State.Waiting : State.Idle;
        _start = point;
        _unseenSince = null;
        return new WheelStep(take, SendUp: sendUp);
    }

    /// <summary>待っている間に、長押しと見なせない所まで動いたか。</summary>
    public bool MovedAway(ScreenPoint point, int limit) =>
        _state is State.Waiting or State.Between && (Math.Abs(point.X - _start.X) > limit || Math.Abs(point.Y - _start.Y) > limit);

    /// <summary>離しの見えない状況が limit 続いたか。一瞬だけなら諦めない。</summary>
    public bool LostRelease(bool canSee, long now, int limit)
    {
        if (canSee)
        {
            _unseenSince = null;
            return false;
        }
        _unseenSince ??= now;
        return now - _unseenSince >= limit;
    }

    /// <summary>長押しの判定の今の状態に合わせる。</summary>
    /// <param name="waiting">まだ長押しになりうる。</param>
    /// <param name="showing">長押しが成立して円が出た。</param>
    public WheelStep Follow(bool waiting, bool showing)
    {
        if (_state != State.Waiting || waiting) return default;
        if (showing)
        {
            _state = State.Holding;
            return default;
        }
        _state = State.Returned;
        return new WheelStep(false, SendDown: true, At: _start);
    }

    public WheelStep Up()
    {
        var was = _state;
        _state = State.Idle;
        return was switch
        {
            State.Waiting => new WheelStep(true, SendDown: true, SendUp: true, At: _start),
            State.Returned => new WheelStep(true, SendUp: true),
            State.Holding or State.SwallowUp => new WheelStep(true),
            _ => default,
        };
    }

    /// <summary>離しが届かない状況（管理者の窓が前面・確認画面・終了）。押しっぱなしを残さない。</summary>
    public WheelStep Abandon()
    {
        if (!IsPressed) return default;
        bool sendUp = _state == State.Returned;
        _state = State.SwallowUp;
        return new WheelStep(false, SendUp: sendUp);
    }
}
