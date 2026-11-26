using System;
using System.Windows;
using System.Windows.Media;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// 解像度・拡大率の違う画面でも、物理ピクセルの指定どおりに置く。
/// CursorJump の知見を流用（2026-11-22）: 比較と指定は物理px、画面の拡大率は点から引く、
/// カーソル移動は DPI コンテキストを明示（CursorService.JumpTo の DpiContext 方式）。
/// </summary>
internal static class PhysicalPlacement
{
    // 窓の拡大率は、置いた結果（面積の多い画面）で変わりうる。変わらなくなるまで合わせる上限
    private const int Attempts = 3;

    /// <summary>窓の拡大率が何であっても、描画と窓の実寸が factor どおりになるようにする。</summary>
    /// <param name="design">倍率100%での一辺（DIP）。</param>
    internal static void Centre(Window window, IntPtr hwnd, ScaleTransform content, double design, double factor, ScreenPoint centre)
    {
        int size = (int)Math.Ceiling(design * factor);
        for (int i = 0; i < Attempts; i++)
        {
            uint dpi = Native.GetDpiForWindow(hwnd);
            double windowScale = dpi / 96.0;
            content.ScaleX = content.ScaleY = factor / windowScale;
            window.Width = window.Height = size / windowScale;
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, centre.X - size / 2, centre.Y - size / 2, size, size, Native.SWP_NOACTIVATE);
            if (Native.GetDpiForWindow(hwnd) == dpi) return;
        }
    }

    internal static double ScaleAt(ScreenPoint point)
    {
        var monitor = Native.MonitorFromPoint(new Native.POINT { X = point.X, Y = point.Y }, Native.MONITOR_DEFAULTTONEAREST);
        // 失敗したら 100% として出す（出ないよりよい）
        return Native.GetDpiForMonitor(monitor, Native.MDT_EFFECTIVE_DPI, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1;
    }

    /// <returns>指定の所へ届いたか。</returns>
    internal static bool MoveCursor(ScreenPoint to)
    {
        var previous = Native.SetThreadDpiAwarenessContext(Native.PerMonitorAwareV2);
        try
        {
            // 倍率の違う画面をまたぐと、1回目はずれることがある
            for (int i = 0; i < 2; i++)
            {
                Native.SetCursorPos(to.X, to.Y);
                var now = Native.CursorPosition();
                if (Math.Abs(now.X - to.X) <= Tuning.StillPixels && Math.Abs(now.Y - to.Y) <= Tuning.StillPixels) return true;
            }
            return false;
        }
        finally
        {
            if (previous != IntPtr.Zero) Native.SetThreadDpiAwarenessContext(previous);
        }
    }
}
