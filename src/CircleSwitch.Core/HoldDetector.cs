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
/// <param name="HoldKeys">長押しで開くキー。null は TriggerKeys の全部（2回押しだけの設定では、戻る・進むボタンだけになる）。</param>
/// <param name="DoubleKeys">2回押しで開くキー（TriggerKeys のうち。null は無し）。2026-12-08 ユーザー指示。</param>
/// <param name="TapMilliseconds">2回押しの1回目を「短く押した」と見なす上限。</param>
/// <param name="GapMilliseconds">1回目を離してから2回目を押すまでの上限。</param>
public sealed record HoldOptions(
    IReadOnlySet<int> TriggerKeys,
    int HoldMilliseconds,
    IReadOnlyCollection<int> AlsoWatchHeld,
    IReadOnlySet<int> NeverHeld,
    int LatchButton = 0,
    IReadOnlySet<int>? HoldKeys = null,
    IReadOnlySet<int>? DoubleKeys = null,
    int TapMilliseconds = Tuning.DoublePressTapMilliseconds,
    int GapMilliseconds = Tuning.DoublePressGapMilliseconds);

/// <summary>
/// 長押しの状態機械。
/// 表示後に閉じるのは「呼び出しキーを離す／中央か外をクリック」だけ。左クリック・他のキー・ホイールでは閉じない。
/// 例外（2026-12-09 ユーザー指示）: キーボードの呼び出しキーを押したままの円で、修飾キー以外のキーを押したら取消（大文字の入力。IsTyping）。
/// 例外（2026-11-23 ユーザー決定）: ダブルクリックで開いた円（IsLatched）では、アプリの左クリックでも閉じる。
/// 「離した時: 残す」（keepOpen。2026-11-28 ユーザー指示）では、長押しで開いた円も出た時点で IsLatched にする
/// （離すキーを持たない＝閉じ方はダブルクリックの円と同じ）。
/// 加えて、残した円（IsKept）は呼び出しキー・設定した戻る進むボタンを「もう一度長押し」しても閉じる（2026-11-28 ユーザー指示）。
/// ダブルクリックで開いた円にはこの閉じ方を付けない。
/// 呼び出しキーの2回押し（2026-12-08 ユーザー指示）: 1回目は呼び出しキーだけを短く押して離す（間に他の入力があれば数えない）。
/// 間を置かずに同じキーを押した瞬間に出す。出た後は長押しで出た円と同じで、設定「離した時」に従う
/// （閉じる: 2回目のキーを離すと選んで閉じる。残す: 残した円になる。2026-12-09 ユーザー指示）。
/// 右クリック・ホイールクリック・ドラッグ・「+」とその候補では閉じない。キーで開いた円は今までどおり。
/// 入力を観測するだけで、握りつぶす判断は持たない。
/// isDown は「いま処理中の入力を反映する前」の押下状態を返す前提（Windows の低レベルフックの仕様）。
/// 1本のスレッドからだけ呼ぶ。
/// </summary>
/// <param name="keepOpen">
/// 長押しで開いた円を離しても残すか。引数は開いたキー・ボタン（キーボードとマウスで別の設定。2026-11-29 ユーザー指示）。
/// 開く時に毎回読む。
/// </param>
public sealed class HoldDetector(HoldOptions options, Func<int, bool> isDown, Func<bool>? mayShow = null, Func<int, bool>? keepOpen = null)
{
    private enum State { Idle, Pending, Showing, Blocked }

    private const int NoKey = 0;

    private readonly HashSet<int> _pressed = [];

    // 他のアプリが作った押下（PowerToys の割り当て等）を最後に見た時刻。離しが来ないまま残ることがあるので、
    // 押されている扱いは Tuning.InjectedHeldMilliseconds まで（2026-12-20）
    private readonly Dictionary<int, long> _injectedAt = [];
    private State _state;
    private int _key;
    private long _since;
    private bool _releaseSelects;

    // 「残す」で残した円（_kept）と、それを閉じるための2回目の長押し（_closeKey を押した時刻 _closeSince）
    private bool _kept, _closedByHold;
    private int _closeKey;
    private long _closeSince;

    // 2回押し: 1回目に短く押して離したキーと離した時刻
    private int _tapKey;
    private long _tapAt;

    public bool IsActive => _state != State.Idle;

    /// <summary>2回押しの1回目を覚えている（クリック・ホイールが来たら取り消すため、待機中でも知らせてもらう）。</summary>
    public bool IsTapPending => _tapKey != NoKey;
    public bool IsShowing => _state == State.Showing;
    public bool IsWaiting => _state == State.Pending;

    /// <summary>離すキーの無い表示（ダブルクリックで開いた）。閉じるのは中央・外のクリックだけ。</summary>
    public bool IsLatched => IsShowing && _key == NoKey;

    /// <summary>「離した時: 残す」で残した円。もう一度の長押しでも閉じる。</summary>
    public bool IsKept => IsLatched && _kept;

    /// <summary>残した円を閉じる長押しを数えている途中。</summary>
    public bool IsClosing => IsKept && _closeKey != NoKey;

    /// <summary>直前に、このキー・ボタンの長押しで残した円を閉じた（その押下は離すまで何もしない）。</summary>
    public bool ClosedByHold(int key) => _state == State.Blocked && _closedByHold && _key == key;

    /// <summary>閉じる長押しの途中で他の操作が来た（動いた等）。円は閉じない。</summary>
    public void CancelClose() => _closeKey = NoKey;

    /// <summary>何も押されていなくて、円も出ていない。</summary>
    public bool IsFree(long now) => _state == State.Idle && !IsAnythingElseHeld(NoKey, now);

    public HoldSignal Latch(long now)
    {
        if (_state != State.Idle || IsAnythingElseHeld(options.LatchButton, now)) return HoldSignal.None;
        _key = NoKey;
        _state = State.Showing;
        _releaseSelects = false;
        _kept = false;
        _closeKey = NoKey;
        _tapKey = NoKey;
        return HoldSignal.Show;
    }

    /// <param name="synthetic">Windows が作る偽の Shift（テンキー操作時）。割込みとして扱う。</param>
    /// <param name="injected">
    /// 他のアプリが作った押下（低レベルフックの LLKHF_INJECTED）。割込みとしては同じに扱うが、
    /// 「押されている」と数えるのは最後に見てから Tuning.InjectedHeldMilliseconds まで。
    /// PowerToys で英数キーを Tab に割り当てると、英数の離しが来ないため Tab の押下だけが届き、
    /// Windows の押下状態でも Tab が押されたままになる（2026-12-16 調査）。いつまでも数えると2回押し・長押しで開かなくなる。
    /// </param>
    public HoldSignal KeyDown(int key, long now, bool synthetic = false, bool injected = false)
    {
        if (synthetic) return Interrupt();

        if (options.TriggerKeys.Contains(key))
        {
            if (_state == State.Idle)
            {
                bool second = IsSecondPress(key, now);
                Begin(key, now);
                return second ? OpenByDouble() : HoldSignal.None;
            }
            if (IsKept)
            {
                if (key == _closeKey) return HoldSignal.None; // 押しっぱなしの自動連打
                // 新しく押した時だけ数える（開いた時のキーを押したままの連打は数えない）
                if (_closeKey == NoKey && !isDown(key))
                {
                    _closeKey = key;
                    _closeSince = now;
                    return HoldSignal.None;
                }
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

        if (!options.NeverHeld.Contains(key))
        {
            _pressed.Add(key);
            if (injected) _injectedAt[key] = now;
            else _injectedAt.Remove(key);
        }
        if (IsTyping(key))
        {
            // 大文字の入力（Shift を押したまま A）で、A の前に円が出てしまった。すぐ消す（2026-12-09 ユーザー指示）
            _tapKey = NoKey;
            _closeKey = NoKey;
            _state = State.Blocked; // 呼び出しキーを離すまで開き直さない
            return HoldSignal.Cancel;
        }
        return Interrupt();
    }

    /// <summary>
    /// キーボードの呼び出しキーで開いて、まだそのキーを押している円で、文字などのキーを押した。
    /// 修飾キー・マウス（AlsoWatchHeld）と日本語入力の切替（NeverHeld）は数えない。
    /// 戻る・進むボタンで開いた円・残した円・ダブルクリックの円は今までどおり（他のキーでは閉じない）。
    /// </summary>
    private bool IsTyping(int key) =>
        IsShowing && !IsLatched && !SideButtons.IsButton(_key)
        && !options.TriggerKeys.Contains(key) && !options.AlsoWatchHeld.Contains(key) && !options.NeverHeld.Contains(key);

    /// <param name="now">離した時刻。2回押しの判定に使う（null なら2回押しとして数えない）。</param>
    public HoldSignal KeyUp(int key, bool synthetic = false, long? now = null)
    {
        if (synthetic) return Interrupt();

        _pressed.Remove(key);
        _injectedAt.Remove(key);
        if (key == _closeKey) _closeKey = NoKey;
        if (_state == State.Idle || key != _key) return HoldSignal.None;

        if (_state == State.Pending && now is { } at && at - _since <= options.TapMilliseconds && options.DoubleKeys?.Contains(key) == true)
        {
            // 1回目の短い押し。円は出さず、2回目を待つ
            _tapKey = key;
            _tapAt = at;
        }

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
        if (IsLatched) return _kept ? TickClose(now) : HoldSignal.None;
        if (_state == State.Idle || now - _since < options.HoldMilliseconds) return HoldSignal.None;

        if (!isDown(_key))
        {
            // 離した通知が届かなかった（管理者権限アプリ・ロック画面等）。切替はしない。
            var result = IsShowing ? HoldSignal.Cancel : HoldSignal.None;
            _state = State.Idle;
            return result;
        }

        if (_state != State.Pending) return HoldSignal.None;
        if (options.HoldKeys is { } holds && !holds.Contains(_key)) return HoldSignal.None; // 2回押しだけのキー

        // 全画面・除外アプリの時は「表示中」にしない（表示中にすると右クリックを止めてしまう）
        if (IsAnythingElseHeld(_key, now) || mayShow?.Invoke() == false)
        {
            _state = State.Blocked;
            return HoldSignal.None;
        }

        return Show();
    }

    /// <summary>残した円で、もう一度の長押しが成立したら閉じる。閉じた押下は離すまで Blocked（開き直さない）。</summary>
    private HoldSignal TickClose(long now)
    {
        if (_closeKey == NoKey || now - _closeSince < options.HoldMilliseconds) return HoldSignal.None;
        if (!isDown(_closeKey))
        {
            _closeKey = NoKey; // 離した通知を見逃していた
            return HoldSignal.None;
        }
        _key = _closeKey;
        _since = now;
        _closeKey = NoKey;
        _kept = false;
        _closedByHold = true;
        _state = State.Blocked;
        return HoldSignal.Cancel;
    }

    /// <summary>離しが届かないと分かった。切替はしない。</summary>
    public HoldSignal Lose()
    {
        var result = IsShowing ? HoldSignal.Cancel : HoldSignal.None;
        _state = State.Idle;
        return result;
    }

    /// <summary>この押下が2回押しの2回目か。1回目の記録は、成否にかかわらずここで使い切る。</summary>
    private bool IsSecondPress(int key, long now)
    {
        bool second = _tapKey == key && now - _tapAt <= options.GapMilliseconds && options.DoubleKeys?.Contains(key) == true;
        _tapKey = NoKey;
        return second;
    }

    /// <summary>2回目の押下（Begin の後）で出す。他に押されている・出さない状況なら長押しと同じく Blocked。</summary>
    private HoldSignal OpenByDouble()
    {
        if (_state != State.Pending) return HoldSignal.None;
        if (mayShow?.Invoke() == false)
        {
            _state = State.Blocked;
            return HoldSignal.None;
        }
        return Show();
    }

    /// <summary>
    /// 出す。離した時の振る舞いは長押しでも2回押しでも同じで、設定「離した時」で決まる（2026-12-09 ユーザー指示）。
    /// 閉じる: 押しているキーを離すと選んで閉じる。残す: 離すキーを持たない表示にする（設定は開く時に読む）。
    /// </summary>
    private HoldSignal Show()
    {
        _state = State.Showing;
        _releaseSelects = true;
        _kept = false;
        _closeKey = NoKey;
        if (keepOpen?.Invoke(_key) == true)
        {
            // 押したままのキーは「他に押されている物」として残す
            if (!options.NeverHeld.Contains(_key)) _pressed.Add(_key);
            _key = NoKey;
            _releaseSelects = false;
            _kept = true;
        }
        return HoldSignal.Show;
    }

    private void Begin(int key, long now)
    {
        _key = key;
        _since = now;
        _closedByHold = false;
        _pressed.Remove(key);
        _injectedAt.Remove(key);
        // 既に押されていた（起動前から押していた等）なら、長さが分からないので成立させない。
        _state = isDown(key) || IsAnythingElseHeld(key, now) ? State.Blocked : State.Pending;
    }

    private bool IsAnythingElseHeld(int except, long now)
    {
        // 他のアプリが作った押下は、Windows の押下状態も離しが来るまで「押されたまま」なので、時間で見切る
        _pressed.RemoveWhere(k => !isDown(k)
            || (_injectedAt.TryGetValue(k, out long at) && now - at > Tuning.InjectedHeldMilliseconds));
        foreach (int k in _injectedAt.Keys.Where(k => !_pressed.Contains(k)).ToList()) _injectedAt.Remove(k);
        return _pressed.Any(k => k != except) || options.AlsoWatchHeld.Any(k => k != except && isDown(k));
    }

    private HoldSignal Interrupt()
    {
        _tapKey = NoKey; // 2回押しの間に他の入力があれば数えない
        if (_state is State.Idle or State.Blocked) return HoldSignal.None;

        if (IsShowing)
        {
            _closeKey = NoKey; // 閉じる長押しの途中なら取りやめる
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
