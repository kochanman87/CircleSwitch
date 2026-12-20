using System;
using System.Runtime.InteropServices;
using System.Text;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>Win32 の宣言だけ。判断は書かない。座標はすべて物理ピクセル（PerMonitorV2）。</summary>
internal static class Native
{
    internal const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
    internal const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
    // 低レベルフックの KBDLLHOOKSTRUCT.Flags: 他のアプリが SendInput 等で作った入力
    internal const uint LLKHF_INJECTED = 0x10;
    internal const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205, WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_XBUTTONDOWN = 0x20B, WM_XBUTTONUP = 0x20C;
    internal const int WM_MOUSEWHEEL = 0x20A, WM_MOUSEHWHEEL = 0x20E;
    internal const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
    internal const int WM_SYSCOMMAND = 0x112, SC_CLOSE = 0xF060, SC_MINIMIZE = 0xF020, SC_RESTORE = 0xF120;

    internal const int VK_LBUTTON = 0x01, VK_RBUTTON = 0x02, VK_MBUTTON = 0x04, VK_XBUTTON1 = 0x05, VK_XBUTTON2 = 0x06;
    internal const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12;
    internal const int VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    internal const int VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LMENU = 0xA4, VK_RMENU = 0xA5;

    internal const int GWL_EXSTYLE = -20, GWL_STYLE = -16, GW_OWNER = 4;
    internal const long WS_CAPTION = 0xC00000, WS_THICKFRAME = 0x40000;
    internal const uint GA_ROOTOWNER = 3;
    internal const long WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000;
    internal const int DWMWA_CLOAK = 13, DWMWA_CLOAKED = 14;
    internal const int SW_MINIMIZE = 6, SW_SHOWMINNOACTIVE = 7, SW_RESTORE = 9;
    internal const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
    internal static readonly IntPtr HWND_TOPMOST = new(-1);
    internal const uint MONITOR_DEFAULTTONEAREST = 2;
    internal const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    internal const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0;

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int Left, Top, Right, Bottom;
        public readonly ScreenRect ToScreenRect() => new(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KBDLLHOOKSTRUCT { public uint VkCode, ScanCode, Flags, Time; public UIntPtr ExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MSLLHOOKSTRUCT { public POINT Point; public uint MouseData, Flags, Time; public UIntPtr ExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LASTINPUTINFO { public uint Size, Time; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

    internal delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    internal delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    internal delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

    // 入力
    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    internal static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    internal static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] internal static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] internal static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);

    // 窓の列挙
    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll")] internal static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsHungAppWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr GetLastActivePopup(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] internal static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] internal static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int capacity);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int capacity);
    [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int size);

    // 前面化
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll")] internal static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")]
    internal static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(IntPtr hook);

    // 閉じる（× と同じ要求。強制終了の API は置かない）
    [DllImport("user32.dll")] internal static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    internal static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    // 配置
    internal const int MDT_EFFECTIVE_DPI = 0;
    internal static readonly IntPtr PerMonitorAwareV2 = new(-4);
    [DllImport("shcore.dll")] internal static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr MonitorFromPoint(POINT point, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    /// <summary>表示状態のまま画面に出さない。位置決めと描画が終わるまで隠すために使う。</summary>
    internal static void SetCloak(IntPtr hwnd, bool hidden)
    {
        int value = hidden ? 1 : 0;
        // 失敗しても表示は続ける（位置は表示前に合わせてある）
        _ = DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref value, sizeof(int));
    }

    /// <summary>
    /// 窓のタイトルバーを暗く（または元に）する。DWMWA_USE_IMMERSIVE_DARK_MODE（20）。
    /// 古い Windows では効かないが、失敗しても何もしない（色が明るいままになるだけ）。
    /// </summary>
    internal static void SetDarkTitleBar(IntPtr hwnd, bool dark)
    {
        if (hwnd == IntPtr.Zero) return;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const uint SWP_NOZORDER = 0x4, SWP_FRAMECHANGED = 0x20;
        int value = dark ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int)) != 0) return;
        // 表示中に切り替えた時、枠をすぐ描き直させる（位置・大きさ・前後は変えない）
        _ = SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WTA_OPTIONS { public uint Flags, Mask; }

    [DllImport("uxtheme.dll")] private static extern int SetWindowThemeAttribute(IntPtr hwnd, int attribute, ref WTA_OPTIONS options, int size);

    /// <summary>
    /// タイトルバーに窓の題名を描かない（2026-11-26 ユーザー指示。設定画面）。題名そのものは残すので、
    /// タスクバー・Alt+Tab・読み上げには名前が出る。左上のアイコンも描かない（2026-11-26 ユーザー指示。
    /// 描かないだけなので、タスクバー・Alt+Tab のアイコンは残る）。失敗しても何もしない（題名とアイコンが見えるだけ）。
    /// </summary>
    internal static void HideCaption(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        const int WTA_NONCLIENT = 1;
        const uint WTNCA_NODRAWCAPTION = 0x1, WTNCA_NODRAWICON = 0x2;
        const uint flags = WTNCA_NODRAWCAPTION | WTNCA_NODRAWICON;
        var options = new WTA_OPTIONS { Flags = flags, Mask = flags };
        _ = SetWindowThemeAttribute(hwnd, WTA_NONCLIENT, ref options, Marshal.SizeOf<WTA_OPTIONS>());
    }

    internal static bool IsKeyDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    internal static ScreenPoint CursorPosition()
    {
        GetCursorPos(out var p);
        return new ScreenPoint(p.X, p.Y);
    }

    internal static ScreenRect WorkAreaAt(ScreenPoint point)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        var monitor = MonitorFromPoint(new POINT { X = point.X, Y = point.Y }, MONITOR_DEFAULTTONEAREST);
        if (!GetMonitorInfo(monitor, ref info)) throw new InvalidOperationException("GetMonitorInfo failed");
        return info.Work.ToScreenRect();
    }

    internal static ScreenRect? MonitorRectOf(IntPtr hwnd)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        return GetMonitorInfo(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref info) ? info.Monitor.ToScreenRect() : null;
    }

    internal static uint ProcessIdOf(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var id);
        return id;
    }

    internal static string TitleOf(IntPtr hwnd)
    {
        // 他プロセスの窓は OS が持つ題名を読むだけなので、相手が固まっていても待たない
        var text = new StringBuilder(512);
        GetWindowText(hwnd, text, text.Capacity);
        return text.ToString();
    }

    internal static string ClassOf(IntPtr hwnd)
    {
        var text = new StringBuilder(256);
        GetClassName(hwnd, text, text.Capacity);
        return text.ToString();
    }

    /// <summary>実際のパス。アプリの鍵には使わない（更新で変わる。鍵は AppIdentifier）。</summary>
    internal static string? PathOfProcess(uint processId)
    {
        var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process == IntPtr.Zero) return null;
        try
        {
            var text = new StringBuilder(32768);
            int size = text.Capacity;
            return QueryFullProcessImageName(process, 0, text, ref size) ? text.ToString() : null;
        }
        finally { CloseHandle(process); }
    }
}
