using System;

namespace CircleSwitch.Core;

/// <summary>
/// 入力の監視（低レベルフック）が生きているかの見張り（2026-12-08 ユーザー報告）。
/// Windows は応答が遅れたフックを、知らせずに外す。ノート PC をドックにつないで画面を3枚にした後、
/// Shift を長押ししても円が出ず、動作状況にも何も出ず、再起動で直った。
/// Windows が数えた「最後の入力」（GetLastInputInfo）の後にフックへ何も来ていなければ、外されたと見て付け直させる。
/// 時刻はどれも Windows の起動からのミリ秒の下位32ビット（GetTickCount と同じ。約49日で一周するので差で比べる）。
/// 1本のスレッドからだけ呼ぶ。
/// </summary>
/// <param name="graceMilliseconds">入力からフックに届くまでの猶予。これより新しい入力はまだ判断しない。</param>
/// <param name="misses">付け直すまでに、続けて「届いていない」と見る回数。</param>
public sealed class HookWatch(int graceMilliseconds, int misses)
{
    private uint _seen;
    private uint? _first;
    private int _missed;

    /// <summary>フックに入力が来た（付け直した時も、その時点までは見たことにする）。</summary>
    public void Seen(uint now) => _seen = now;

    /// <param name="lastInput">Windows が数えた最後の入力の時刻。</param>
    /// <param name="canSee">今、フックに入力が来る状況か（管理者の窓が前面・確認画面・ロック画面では来ない）。
    /// 他のプロセスを開いて調べるので、届いていない疑いがある時だけ呼ぶ。来ない状況だった入力は、見たことにする。</param>
    /// <returns>付け直すべきか。true を返した時は、今までの入力を見たことにする。</returns>
    public bool Check(uint lastInput, uint now, Func<bool> canSee)
    {
        // 前に気付いた入力の後に、フックへ何か来た
        if (_first is { } first && !After(first, _seen)) Reset();
        if (!After(lastInput, _seen))
        {
            Reset();
            return false;
        }
        // 動かし続けていると最後の入力は常に新しいので、最初に気付いた「まだ来ていない入力」で待つ
        _first ??= lastInput;
        if ((int)(now - _first.Value) < graceMilliseconds) return false;
        if (!canSee())
        {
            _seen = lastInput;
            Reset();
            return false;
        }
        if (++_missed < misses) return false;
        _seen = now;
        Reset();
        return true;
    }

    private void Reset()
    {
        _first = null;
        _missed = 0;
    }

    private static bool After(uint a, uint b) => (int)(a - b) > 0;
}
