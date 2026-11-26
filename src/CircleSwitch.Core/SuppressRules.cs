using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

/// <summary>前面の窓を見て、円を出さない場面か。</summary>
public static class SuppressRules
{
    private static readonly string[] Desktop = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    /// <summary>
    /// 画面全体を覆う窓。ただし普通の最大化（タスクバーの無い画面では全体を覆う）とデスクトップは含めない。
    /// </summary>
    /// <param name="hasFrame">題名の帯か、大きさ変更の枠がある。</param>
    public static bool IsFullscreen(ScreenRect window, ScreenRect monitor, bool maximized, bool hasFrame, string className)
    {
        if (Desktop.Contains(className) || (maximized && hasFrame)) return false;
        return window.Left <= monitor.Left && window.Top <= monitor.Top && window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;
    }

    /// <summary>完全一致（大文字小文字は区別しない）。</summary>
    public static bool IsExcluded(string? appKey, IReadOnlyList<RegisteredApp> excluded) =>
        appKey is not null && excluded.Any(a => string.Equals(a.AppKey, appKey, StringComparison.OrdinalIgnoreCase));
}
