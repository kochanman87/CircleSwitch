using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// 入っているアプリのアイコンを Windows から借りる（同梱しない・保存しない）。画面のスレッドから使う。
/// https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-ishellitemimagefactory-getimage
/// </summary>
internal sealed class IconStore
{
    private const int BiggerSizeOk = 0x1, IconOnly = 0x4;
    private readonly Dictionary<string, ImageSource> _cache = new(StringComparer.OrdinalIgnoreCase);

    internal ImageSource For(AppEntry entry)
    {
        if (_cache.TryGetValue(entry.AppKey, out var cached)) return cached;
        if (DemoRing.IconFor(entry.AppKey) is { } demo) return _cache[entry.AppKey] = demo; // README 用の見本（--demo）

        string? source = entry.AppKey switch
        {
            var key when key.StartsWith("aumid:", StringComparison.Ordinal) => @"shell:AppsFolder\" + key["aumid:".Length..],
            var key when key.StartsWith("pid:", StringComparison.Ordinal) || key.StartsWith("hwnd:", StringComparison.Ordinal) => null,
            var key => key,
        };
        // exe から取れる物は exe から（ストア系も。Shell に頼むと額縁付きの縮小になることがある）
        string? exe = source is null ? null : AppIdentifier.ExeOf(entry.AppKey);
        return _cache[entry.AppKey] = (exe is null ? null : FromExe(exe))
            ?? (source is null ? null : Load(source.Contains('*') ? exe ?? source : source))
            ?? Initial(entry.Name);
    }

    /// <summary>
    /// exe からは直接取り出す。Shell に頼むと、小さいアイコンしか無いアプリが額縁付きの縮小表示になる（2026-11-22 実測）。
    /// ストアアプリ等、取り出せない物は Shell に頼む。
    /// </summary>
    private static ImageSource? FromExe(string source)
    {
        if (!source.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;

        var handles = new IntPtr[1];
        int size = Tuning.IconPixels;
        PrivateExtractIcons(source, 0, size, size, handles, null, 1, 0);
        if (handles[0] == IntPtr.Zero) return null;
        try
        {
            var image = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(handles[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally { DestroyIcon(handles[0]); }
    }

    private static ImageSource? Load(string source)
    {
        var id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(source, IntPtr.Zero, ref id, out var factory) != 0) return null;

        var handle = IntPtr.Zero;
        try
        {
            int size = Tuning.IconPixels;
            if (factory.GetImage(new NativeSize { Width = size, Height = size }, BiggerSizeOk | IconOnly, out handle) != 0) return null;
            return ToImage(handle);
        }
        finally
        {
            if (handle != IntPtr.Zero) DeleteObject(handle);
            Marshal.ReleaseComObject(factory);
        }
    }

    /// <summary>WPF 標準の変換は透明度を落とすことがあるので、画素を上から下の順で読み直す。</summary>
    private static ImageSource? ToImage(IntPtr handle)
    {
        if (GetObject(handle, Marshal.SizeOf<BitmapInfo>(), out var info) == 0) return null;
        int width = info.Width, height = Math.Abs(info.Height);
        if (width <= 0 || height <= 0) return null;

        var header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var pixels = new byte[width * height * 4];
        var screen = GetDC(IntPtr.Zero);
        try
        {
            if (GetDIBits(screen, handle, 0, (uint)height, pixels, ref header, 0) == 0) return null;
        }
        finally { ReleaseDC(IntPtr.Zero, screen); }

        bool hasAlpha = false;
        for (int i = 3; i < pixels.Length && !hasAlpha; i += 4) hasAlpha = pixels[i] != 0;

        var image = BitmapSource.Create(width, height, 96, 96, hasAlpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, pixels, width * 4);
        image.Freeze();
        return image;
    }

    private static ImageSource Initial(string name)
    {
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.DrawEllipse(Brushes.SlateGray, null, new Point(32, 32), 30, 30);
            var text = new FormattedText(
                name.Length > 0 ? StringInfo.GetNextTextElement(name) : "?",
                CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Yu Gothic UI"), 30, Brushes.White, 1.0);
            dc.DrawText(text, new Point(32 - text.Width / 2, 32 - text.Height / 2));
        }
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public IntPtr Bits; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ClrUsed, ClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);
    [DllImport("user32.dll", EntryPoint = "PrivateExtractIconsW", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIcons(string file, int index, int width, int height, IntPtr[] icons, uint[]? ids, uint count, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] private static extern int GetObject(IntPtr handle, int size, out BitmapInfo info);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BitmapHeader header, uint usage);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(NativeSize size, int flags, out IntPtr bitmap);
    }
}
