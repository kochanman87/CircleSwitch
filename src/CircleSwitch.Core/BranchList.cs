using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

public enum BranchSort { Name, Recent }

/// <summary>外周に並べる窓の順・名前・ページ。</summary>
public static class BranchList
{
    private static readonly string[] Separators = [" - ", " – ", " — "];

    /// <summary>1窓なら外周は出さない。</summary>
    public static bool HasBranch(AppEntry? entry) => entry?.Windows.Count > 1;

    public static IReadOnlyList<AppWindowInfo> Order(AppEntry entry, BranchSort sort) => sort == BranchSort.Recent
        ? entry.Windows // AppCatalog が最後に使った順にしてある
        : entry.Windows
            .OrderBy(w => Label(w.Title, entry.Name), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(w => w.Handle)
            .ToArray();

    /// <summary>題名の前か後ろに付くアプリ名を1つ落とす（「売上.xlsx - Excel」→「売上.xlsx」）。</summary>
    public static string Label(string title, string appName)
    {
        string text = title.Trim();
        foreach (var separator in Separators)
        {
            int last = text.LastIndexOf(separator, StringComparison.Ordinal);
            if (last > 0 && IsAppName(text[(last + separator.Length)..])) return text[..last].Trim();

            int first = text.IndexOf(separator, StringComparison.Ordinal);
            if (first > 0 && IsAppName(text[..first])) return text[(first + separator.Length)..].Trim();
        }
        return text.Length > 0 ? text : appName;

        bool IsAppName(string part) =>
            part.Equals(appName, StringComparison.OrdinalIgnoreCase)
            || (part.Length >= 3 && $" {appName} ".Contains($" {part} ", StringComparison.OrdinalIgnoreCase));
    }

    public static int PageCount(int count) => Math.Max(1, (count + BranchLayout.PageSize - 1) / BranchLayout.PageSize);

    /// <summary>端で止まる（一周すると、何ページ目か分からなくなる）。</summary>
    public static int StepPage(int page, int step, int count) => Math.Clamp(page + step, 0, PageCount(count) - 1);

    public static IReadOnlyList<T> Page<T>(IReadOnlyList<T> items, int page) =>
        items.Skip(page * BranchLayout.PageSize).Take(BranchLayout.PageSize).ToArray();
}
