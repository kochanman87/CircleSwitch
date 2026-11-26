using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

/// <param name="ZOrder">0 が一番手前。</param>
/// <param name="Minimized">読んだ時点で最小化されていたか。</param>
public sealed record AppWindowInfo(long Handle, string AppKey, string AppName, string Title, int ZOrder, bool Minimized = false);

public sealed record RegisteredApp(string AppKey, string Name, string LaunchPath)
{
    /// <summary>起動中のアプリを登録できる形にする。起動し直せない物（窓番号などでしか分からない物）は null。</summary>
    public static RegisteredApp? FromRunning(string key, string name)
    {
        if (key.StartsWith("pid:", StringComparison.Ordinal) || key.StartsWith("hwnd:", StringComparison.Ordinal)) return null;
        var path = AppKeys.LaunchPathOf(key);
        var app = new RegisteredApp(key, string.IsNullOrWhiteSpace(name) ? key : name, path);
        return AppSettings.CanLaunch(app) ? app : null;
    }
}

/// <param name="Windows">先頭が最後に使った窓。空なら未起動。</param>
public sealed record AppEntry(string AppKey, string Name, IReadOnlyList<AppWindowInfo> Windows, RegisteredApp? Registered)
{
    public bool IsRunning => Windows.Count > 0;
}

/// <summary>
/// 起動中は個数を切らずに全部返す。枠への割当（最大数・詰め方・入替）は別の部品が受け持つ。
/// </summary>
public sealed record AppCatalog(IReadOnlyList<AppEntry> Running, IReadOnlyList<AppEntry> Registered)
{
    /// <param name="lastUsed">窓を最後に使った順番（大きいほど新しい）。不明なら 0。</param>
    public static AppCatalog Build(
        IEnumerable<AppWindowInfo> windows,
        IReadOnlyList<RegisteredApp> registered,
        Func<long, long> lastUsed)
    {
        var groups = windows
            .GroupBy(w => w.AppKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => InUseOrder(g, lastUsed),
                StringComparer.OrdinalIgnoreCase);

        var bottom = registered
            .Select(r => new AppEntry(r.AppKey, r.Name, groups.GetValueOrDefault(r.AppKey, []), r))
            .ToArray();
        var registeredKeys = registered.Select(r => r.AppKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // 段階1の表示用に、使うたびに並びが動かない名前順。段階2で枠割当に置き換わる。
        var top = groups
            .Where(g => !registeredKeys.Contains(g.Key))
            .Select(g => new AppEntry(g.Key, g.Value.MinBy(w => w.Handle)!.AppName, g.Value, null))
            .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => e.AppKey, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new AppCatalog(top, bottom);
    }

    /// <summary>未起動だったアプリの窓が出ていれば、起動中にした物。表示中の円の書き換え用（並びは Build と同じ）。</summary>
    /// <returns>既に起動中、または窓がまだ無ければ null。</returns>
    public static AppEntry? Opened(AppEntry entry, IEnumerable<AppWindowInfo> windows, Func<long, long> lastUsed)
    {
        if (entry.IsRunning) return null;
        var mine = InUseOrder(windows.Where(w => string.Equals(w.AppKey, entry.AppKey, StringComparison.OrdinalIgnoreCase)), lastUsed);
        return mine.Count > 0 ? entry with { Windows = mine } : null;
    }

    private static IReadOnlyList<AppWindowInfo> InUseOrder(IEnumerable<AppWindowInfo> windows, Func<long, long> lastUsed) =>
        windows.OrderByDescending(w => lastUsed(w.Handle)).ThenBy(w => w.ZOrder).ToArray();
}
