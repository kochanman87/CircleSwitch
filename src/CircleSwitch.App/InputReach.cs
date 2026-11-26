using System;
using System.Runtime.InteropServices;

namespace CircleSwitch.App;

/// <summary>
/// 作った入力が届く相手か、本物の離しが見える状況か。読むだけで、相手のアプリの応答は待たない。
/// - SendInput は自分より権限の高い相手には届かず、失敗も分からない（UIPI。公式仕様）。
/// - その相手が前面の間と、確認画面・ロック画面の間は、低レベルフックに入力が来ない。
/// </summary>
internal static class InputReach
{
    private const uint TokenQuery = 0x8, DesktopReadObjects = 0x1;
    private const int TokenIntegrityLevel = 25;

    private static readonly int OwnLevel = LevelOf((uint)Environment.ProcessId) ?? 0x2000;

    /// <summary>その点の真下へ、作った入力が届くか。</summary>
    internal static bool CanSendTo(int x, int y)
    {
        var window = WindowFromPoint(new Native.POINT { X = x, Y = y });
        return window != IntPtr.Zero && !IsAbove(window);
    }

    /// <summary>その点の真下が、このアプリ自身の窓か。</summary>
    internal static bool IsOwn(int x, int y)
    {
        var window = WindowFromPoint(new Native.POINT { X = x, Y = y });
        return window != IntPtr.Zero && Native.ProcessIdOf(window) == (uint)Environment.ProcessId;
    }

    /// <summary>本物の離しを見られる状況か。</summary>
    internal static bool CanSeeRelease()
    {
        var desktop = OpenInputDesktop(0, false, DesktopReadObjects);
        if (desktop == IntPtr.Zero) return false; // 確認画面・ロック画面
        CloseDesktop(desktop);

        var front = Native.GetForegroundWindow();
        return front == IntPtr.Zero || !IsAbove(front); // 切替の一瞬は前面が無い
    }

    // 調べられない相手には届かないものとして扱う
    private static bool IsAbove(IntPtr window) => LevelOf(Native.ProcessIdOf(window)) is not { } level || level > OwnLevel;

    private static int? LevelOf(uint processId)
    {
        var process = OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process == IntPtr.Zero) return null;
        try
        {
            if (!OpenProcessToken(process, TokenQuery, out var token)) return null;
            try
            {
                var buffer = Marshal.AllocHGlobal(128);
                try
                {
                    if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, 128, out _)) return null;
                    var sid = Marshal.ReadIntPtr(buffer);
                    int count = Marshal.ReadByte(sid, 1);
                    return count == 0 ? null : Marshal.ReadInt32(sid, 8 + 4 * (count - 1));
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Native.POINT point);
    [DllImport("user32.dll")] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll")] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll")] private static extern bool GetTokenInformation(IntPtr token, int kind, IntPtr info, int size, out int needed);
}
