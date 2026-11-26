using System;
using System.Linq;
using System.Runtime.InteropServices;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// 長押しが成立した瞬間に、円を出してよい場面かを見る（全画面・除外アプリ）。
/// 長押しの成立時（時計から）と、ホイールボタンを預かる前（フックの中から）に呼ばれる。相手のアプリの応答は待たない。
/// </summary>
internal static class ShowGuard
{
    private const string StoreFrameClass = "ApplicationFrameWindow";

    /// <param name="readStoreId">ストアアプリの識別名まで読む。COM なのでフックの中では使わない。</param>
    internal static bool MayShow(AppSettings settings, bool readStoreId = true)
    {
        var window = Native.GetForegroundWindow();
        if (window == IntPtr.Zero) return true;
        var process = Native.ProcessIdOf(window);
        if (process == (uint)Environment.ProcessId) return true;

        var className = Native.ClassOf(window);
        if (settings.DisableInFullscreen && IsFullscreen(window, className)) return false;
        if (settings.Excluded.Count == 0) return true;

        // 子の確認画面が前面でも、同じアプリとして扱う
        string? key = AppIdentifier.OfProcess(process)?.Key;
        if (readStoreId && className == StoreFrameClass && settings.Excluded.Any(a => a.AppKey.StartsWith("aumid:", StringComparison.Ordinal)))
        {
            try
            {
                if (ShellInterop.AppUserModelId(window) is { Length: > 0 } id) key = $"aumid:{id}";
            }
            catch (COMException) { } // 読めなければ実行ファイルで比べる
        }
        return !SuppressRules.IsExcluded(key, settings.Excluded);
    }

    private static bool IsFullscreen(IntPtr window, string className)
    {
        if (!Native.GetWindowRect(window, out var rect) || Native.MonitorRectOf(window) is not { } monitor) return false;
        long style = Native.GetWindowLongPtr(window, Native.GWL_STYLE).ToInt64();
        bool framed = (style & Native.WS_CAPTION) == Native.WS_CAPTION || (style & Native.WS_THICKFRAME) != 0;
        return SuppressRules.IsFullscreen(rect.ToScreenRect(), monitor, Native.IsZoomed(window), framed, className);
    }
}
