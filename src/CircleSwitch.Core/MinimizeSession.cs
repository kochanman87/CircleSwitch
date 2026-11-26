using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

/// <summary>
/// 候補を1回表示している間の「最小化」の記録。窓には触れない。
/// 1回の操作で1窓。最小化した所で離しても、元に戻す（＝切替）に化けさせない。
/// </summary>
public sealed class MinimizeSession
{
    private readonly HashSet<string> _apps = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<long> _requested = [];

    public void Reset()
    {
        _apps.Clear();
        _requested.Clear();
    }

    /// <param name="canMinimize">今も開いていて、最小化されていないか。</param>
    /// <returns>最後に使った順で次の1窓。もう無ければ null。</returns>
    public AppWindowInfo? TakeNext(AppEntry entry, Func<AppWindowInfo, bool> canMinimize)
    {
        if (!entry.IsRunning) return null;
        _apps.Add(entry.AppKey); // 既に全部最小化でも、ここで離した時に元へ戻さない

        var next = entry.Windows.FirstOrDefault(w => !_requested.Contains(w.Handle) && canMinimize(w));
        if (next is not null) _requested.Add(next.Handle);
        return next;
    }

    /// <summary>外周で指した窓。</summary>
    public AppWindowInfo? Take(AppEntry entry, AppWindowInfo window, Func<AppWindowInfo, bool> canMinimize)
    {
        _apps.Add(entry.AppKey);
        return _requested.Add(window.Handle) && canMinimize(window) ? window : null;
    }

    /// <summary>左クリックで元に戻した窓。もう一度最小化できる。</summary>
    public void Forget(AppWindowInfo window) => _requested.Remove(window.Handle);

    public bool WasUsed(AppEntry entry) => _apps.Contains(entry.AppKey);

    public bool WasRequested(AppWindowInfo window) => _requested.Contains(window.Handle);
}

/// <summary>
/// 右ボタンを下のアプリへ通さないための対応付け。
/// 押したのを止めたら、離したのも必ず止める（円が消えた後でも）。通した押下の離しは必ず通す。
/// </summary>
public sealed class RightButtonGate
{
    public bool Held { get; private set; }

    /// <returns>止めるか。</returns>
    public bool Down(bool showing) => Held = showing;

    /// <returns>止めるか。</returns>
    public bool Up()
    {
        bool held = Held;
        Held = false;
        return held;
    }
}
