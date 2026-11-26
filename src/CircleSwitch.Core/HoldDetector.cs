using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

/// <summary>ClickAndClose: ダブルクリックで開いた円でアプリを左クリックした。円を閉じてから切替・起動する。</summary>
public enum HoldSignal { None, Show, Click, Commit, Cancel, PageNext, PagePrevious, RightPressed, RightReleased, ClickAndClose }

/// <summary>円の上で左クリックした物。円を閉じるかの判断に使う。</summary>
public enum ClickTarget
{
    /// <summary>自動の空き枠など、何も無い所。右ボタンを押している間のクリックもこれ。</summary>
    None,
    /// <summary>アプリ（起動中への切替・未起動の起動・外周の窓）。</summary>
    App,
    /// <summary>「+」の外周に並んだ登録の候補。</summary>
    Candidate,
    /// <summary>下の空いた固定の枠（「+」）。</summary>
    AddSlot,
}

/// <param name="TriggerKeys">呼び出しキー。どれか1個を単独で押した時だけ成立する（完全一致。他のキーが加われば不成立）。</param>
/// <param name="AlsoWatchHeld">押下を見逃していても「押されている」と確かめる対象（修飾キー・マウスボタン）。</param>
/// <param name="NeverHeld">離した通知が来ないことがあるキー（日本語入力の切替等）。押した瞬間の割込みとしてだけ扱う。</param>
public sealed record HoldOptions(
    IReadOnlySet<int> TriggerKeys,
    int HoldMilliseconds,
    IReadOnlyCollection<int> AlsoWatchHeld,
    IReadOnlySet<int> NeverHeld,
    int LatchButton = 0);

/// <summary>
/// 長押しの状態機械。
/// 表示後に閉じるのは「呼び出しキーを離す／中央か外をクリック」だけ。左クリック・他のキー・ホイールでは閉じない。
/// 例外（2026-11-23 ユーザー決定）: ダブルクリックで開いた円（IsLatched）では、アプリの左クリックでも閉じる。
/// 右クリック・ホイールクリック・ドラッグ・「+」とその候補では閉じない。キーで開いた円は今までどおり。
/// 入力を観測するだけで、握りつぶす判断は持たない。
/// isDown は「いま処理中の入力を反映する前」の押下状態を返す前提（Windows の低レベルフックの仕様）。
/// 1本のスレッドからだけ呼ぶ。
/// </summary>
public sealed class HoldDetector(HoldOptions options, Func<int, bool> isDown, Func<bool>? mayShow = null)
{
    private enum State { Idle, Pending, Showing, Blocked }

    private const int NoKey = 0;

    private readonly HashSet<int> _pressed = [];
    private State _state;
    private int _key;
    private long _since;
    private bool _releaseSelects;

    public bool IsActive => _state != State.Idle;
    public bool IsShowing => _state == State.Showing;
    public bool IsWaiting => _state == State.Pending;

    /// <summary>離すキーの無い表示（ダブルクリックで開いた）。閉じるのは中央・外のクリックだけ。</summary>
    public bool IsLatched => IsShowing && _key == NoKey;

    /// <summary>何も押されていなくて、円も出ていない。</summary>
    public bool IsFree() => _state == State.Idle && !IsAnythingElseHeld(NoKey);

    public HoldSignal Latch()
    {
        if (_state != State.Idle || IsAnythingElseHeld(options.LatchButton)) return HoldSignal.None;
        _key = NoKey;
        _state = State.Showing;
        _releaseSelects = false;
        return HoldSignal.Show;
    }

    /// <param name="synthetic">Windows が作る偽の Shift（テンキー操作時）。割込みとして扱う。</param>
    public HoldSignal KeyDown(int key, long now, bool synthetic = false)
    {
        if (synthetic) return Interrupt();

        if (options.TriggerKeys.Contains(key))
        {
            if (_state == State.Idle)
            {
                Begin(key, now);
                return HoldSignal.None;
            }
            if (key == _key)
            {
                if (isDown(key)) return HoldSignal.None; // 押しっぱなしの自動連打

                // 離した通知を見逃していた。今回は新しい押下として数え直す。
                var missed = IsShowing ? HoldSignal.Cancel : HoldSignal.None;
                Begin(key, now);
                return missed;
            }
        }

        if (!options.NeverHeld.Contains(key)) _pressed.Add(key);
        return Interrupt();
    }

    public HoldSignal KeyUp(int key, bool synthetic = false)
    {
        if (synthetic) return Interrupt();

        _pressed.Remove(key);
        if (_state == State.Idle || key != _key) return HoldSignal.None;

        var result = !IsShowing ? HoldSignal.None : _releaseSelects ? HoldSignal.Commit : HoldSignal.Cancel;
        _state = State.Idle;
        return result;
    }

    /// <param name="onMenu">表示中の候補表の上か。上ならクリックは表が受け取る。</param>
    public HoldSignal PointerDown(bool onMenu) => !IsShowing ? Interrupt() : onMenu ? HoldSignal.None : Dismiss();

    /// <param name="onMenu">塗ってある所の上か。中央・外は取消（どちらも下のアプリへは通さない）。</param>
    public HoldSignal RightDown(bool onMenu) => !IsShowing ? Interrupt() : onMenu ? HoldSignal.RightPressed : Dismiss();

    /// <param name="pageStep">送れる外周の上で回した時だけ ±1。それ以外は 0（表示中は何もしない。待ち中は割込み）。</param>
    public HoldSignal Wheel(int pageStep = 0) =>
        !IsShowing ? Interrupt()
        : pageStep > 0 ? HoldSignal.PageNext
        : pageStep < 0 ? HoldSignal.PagePrevious
        : HoldSignal.None;

    /// <param name="target">押した物。円の上の物は画面側でしか分からないので、押した時に調べて渡す。</param>
    public HoldSignal Click(ClickTarget target)
    {
        if (!IsShowing) return HoldSignal.None;
        if (!ClosesOnClick(target)) return HoldSignal.Click;
        // 離すキーが無いので、待つ物も無い
        _state = State.Idle;
        return HoldSignal.ClickAndClose;
    }

    /// <summary>この左クリックで円を閉じるか（ダブルクリックで開いた円で、アプリを押した時だけ）。</summary>
    public bool ClosesOnClick(ClickTarget target) => IsLatched && target == ClickTarget.App;

    public HoldSignal Tick(long now)
    {
        // 押した直後は押下状態がまだ反映されていないことがあるので、長押し時間までは確かめない。
        if (_state == State.Idle || IsLatched || now - _since < options.HoldMilliseconds) return HoldSignal.None;

        if (!isDown(_key))
        {
            // 離した通知が届かなかった（管理者権限アプリ・ロック画面等）。切替はしない。
            var result = IsShowing ? HoldSignal.Cancel : HoldSignal.None;
            _state = State.Idle;
            return result;
        }

        if (_state != State.Pending) return HoldSignal.None;

        // 全画面・除外アプリの時は「表示中」にしない（表示中にすると右クリックを止めてしまう）
        if (IsAnythingElseHeld(_key) || mayShow?.Invoke() == false)
        {
            _state = State.Blocked;
            return HoldSignal.None;
        }

        _state = State.Showing;
        _releaseSelects = true;
        return HoldSignal.Show;
    }

    /// <summary>離しが届かないと分かった。切替はしない。</summary>
    public HoldSignal Lose()
    {
        var result = IsShowing ? HoldSignal.Cancel : HoldSignal.None;
        _state = State.Idle;
        return result;
    }

    private void Begin(int key, long now)
    {
        _key = key;
        _since = now;
        _pressed.Remove(key);
        // 既に押されていた（起動前から押していた等）なら、長さが分からないので成立させない。
        _state = isDown(key) || IsAnythingElseHeld(key) ? State.Blocked : State.Pending;
    }

    private bool IsAnythingElseHeld(int except)
    {
        _pressed.RemoveWhere(k => !isDown(k));
        return _pressed.Any(k => k != except) || options.AlsoWatchHeld.Any(k => k != except && isDown(k));
    }

    private HoldSignal Interrupt()
    {
        if (_state is State.Idle or State.Blocked) return HoldSignal.None;

        if (IsShowing)
        {
            // 他のキーでは閉じない。ただし文字入力などの途中なので、離した時に切替へ化けさせない
            _releaseSelects = false;
            return HoldSignal.None;
        }
        _state = State.Blocked;
        return HoldSignal.None;
    }

    private HoldSignal Dismiss()
    {
        // 離すキーが無ければ、待つ物も無い
        _state = IsLatched ? State.Idle : State.Blocked;
        return HoldSignal.Cancel;
    }
}
