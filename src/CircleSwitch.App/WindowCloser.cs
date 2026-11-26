using System;

namespace CircleSwitch.App;

internal enum CloseResult { Requested, Gone, Busy, Refused }

/// <summary>
/// 窓の × と同じ要求（WM_SYSCOMMAND / SC_CLOSE）を送るだけ。
/// 強制終了しない。保存するか・閉じるかは相手のアプリが決める。
/// https://learn.microsoft.com/windows/win32/menurc/wm-syscommand
/// </summary>
internal static class WindowCloser
{
    internal static CloseResult Request(IntPtr window)
    {
        if (!Native.IsWindow(window)) return CloseResult.Gone;
        // 確認画面などを開いている間は × も押せない。その下の本体を閉じに行かない
        if (!Native.IsWindowEnabled(window)) return CloseResult.Busy;

        return Native.PostMessage(window, Native.WM_SYSCOMMAND, new IntPtr(Native.SC_CLOSE), IntPtr.Zero)
            ? CloseResult.Requested
            : CloseResult.Refused;
    }
}
