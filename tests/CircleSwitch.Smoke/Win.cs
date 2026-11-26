using System;
using System.Runtime.InteropServices;

namespace CircleSwitch.Smoke;

/// <summary>通し試験用の Win32。製品側の宣言を使い回さない（製品の誤りを試験が引き継がないため）。</summary>
internal static class Win
{
    [StructLayout(LayoutKind.Sequential)] internal struct Pt { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct Rc { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] private struct Ki { public ushort Vk, Scan; public uint Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct Mi { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Explicit)] private struct U { [FieldOffset(0)] public Ki K; [FieldOffset(0)] public Mi M; }
    [StructLayout(LayoutKind.Sequential)] private struct In { public uint Type; public U U; }

    internal delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")] private static extern uint SendInput(uint count, In[] inputs, int size);
    [DllImport("user32.dll")] internal static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Pt p);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr h, int command);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr h, out Rc r);
    [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Pt p);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)] internal static extern IntPtr FindWindow(string? cls, string title);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] internal static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")] internal static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] internal static extern IntPtr GetModuleHandle(string? name);

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint op);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);

    /// <summary>候補表の範囲だけを撮る（画面全体は撮らない）。保存先は git 管理外。</summary>
    internal static void Capture(Rc r, string path)
    {
        int w = r.R - r.L, h = r.B - r.T;
        var screen = GetDC(IntPtr.Zero);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, w, h);
        var old = SelectObject(memory, bitmap);
        BitBlt(memory, 0, 0, w, h, screen, r.L, r.T, 0x00CC0020);
        SelectObject(memory, old);
        try
        {
            var image = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, System.Windows.Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            using var file = System.IO.File.Create(path);
            png.Save(file);
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Lii { public uint Size, Time; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref Lii info);

    internal static double IdleSeconds()
    {
        var info = new Lii { Size = 8 };
        GetLastInputInfo(ref info);
        return unchecked((uint)Environment.TickCount - info.Time) / 1000.0;
    }

    internal static uint Pid(IntPtr h)
    {
        GetWindowThreadProcessId(h, out var id);
        return id;
    }

    internal static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    internal static void Key(ushort vk, ushort scan, bool up)
    {
        var input = new In { Type = 1, U = new U { K = new Ki { Vk = vk, Scan = scan, Flags = up ? 2u : 0u } } };
        if (SendInput(1, [input], Marshal.SizeOf<In>()) != 1) throw new InvalidOperationException("SendInput");
    }

    internal static void Mouse(uint flags, int data = 0)
    {
        var input = new In { Type = 0, U = new U { M = new Mi { Flags = flags, Data = unchecked((uint)data) } } };
        if (SendInput(1, [input], Marshal.SizeOf<In>()) != 1) throw new InvalidOperationException("SendInput");
    }
}
