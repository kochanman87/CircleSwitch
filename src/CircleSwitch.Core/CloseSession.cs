using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

/// <summary>
/// 候補を1回表示している間の「閉じる」の記録。窓には触れない。
/// 1回の操作で1窓（最後に使った窓から）。閉じる操作をした行は、離しても切替・起動に化けさせない。
/// </summary>
public sealed class CloseSession
{
    private readonly HashSet<string> _apps = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<long> _requested = [];

    public void Reset()
    {
        _apps.Clear();
        _requested.Clear();
    }

    /// <returns>閉じる要求を送る窓。もう無ければ null（同じ窓へ2度送らない）。</returns>
    public AppWindowInfo? TakeNext(AppEntry entry, Func<AppWindowInfo, bool> isOpen)
    {
        if (!entry.IsRunning) return null;
        _apps.Add(entry.AppKey); // 既に閉じていても、この行で離した時に起動しない

        var next = entry.Windows.FirstOrDefault(w => !_requested.Contains(w.Handle) && isOpen(w));
        if (next is not null) _requested.Add(next.Handle);
        return next;
    }

    /// <summary>外周で指した窓を閉じる。</summary>
    public AppWindowInfo? Take(AppEntry entry, AppWindowInfo window, Func<AppWindowInfo, bool> isOpen)
    {
        _apps.Add(entry.AppKey);
        if (!isOpen(window))
        {
            _requested.Add(window.Handle); // 既に無い。離しても切替に化けない
            return null;
        }
        return _requested.Add(window.Handle) ? window : null;
    }

    public bool WasRequested(AppWindowInfo window) => _requested.Contains(window.Handle);

    public bool WasUsed(AppEntry entry) => _apps.Contains(entry.AppKey);

    public int Remaining(AppEntry entry) => entry.Windows.Count(w => !_requested.Contains(w.Handle));

    /// <returns>要求したのに残っている窓（保存の確認待ちなど）。離した時はこれを前へ出す。</returns>
    public AppWindowInfo? StillOpen(AppEntry entry, Func<AppWindowInfo, bool> isOpen) =>
        entry.Windows.FirstOrDefault(w => _requested.Contains(w.Handle) && isOpen(w));
}
