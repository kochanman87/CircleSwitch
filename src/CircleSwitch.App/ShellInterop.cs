using System;
using System.Runtime.InteropServices;

namespace CircleSwitch.App;

/// <summary>仮想デスクトップの判定と、ストアアプリの識別名。読み取りだけに使う。</summary>
internal sealed class ShellInterop
{
    private readonly IVirtualDesktopManager? _desktops = CreateDesktopManager();

    private static IVirtualDesktopManager? CreateDesktopManager()
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a"), throwOnError: true)!;
            return (IVirtualDesktopManager?)Activator.CreateInstance(type);
        }
        catch (COMException) { return null; }
    }

    internal bool? IsOnCurrentDesktop(IntPtr hwnd)
    {
        if (_desktops is null) return null;
        return _desktops.IsWindowOnCurrentVirtualDesktop(hwnd, out var result) == 0 ? result : null;
    }

    internal Guid? DesktopIdOf(IntPtr hwnd)
    {
        if (_desktops is null) return null;
        return _desktops.GetWindowDesktopId(hwnd, out var id) == 0 && id != Guid.Empty ? id : null;
    }

    internal static string? AppUserModelId(IntPtr hwnd)
    {
        var id = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, ref id, out var store) != 0) return null;
        try
        {
            var key = new PropertyKey { FormatId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), PropertyId = 5 };
            if (store.GetValue(ref key, out var value) != 0) return null;
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : null; }
            finally { PropVariantClear(ref value); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid FormatId; public uint PropertyId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant { public ushort Type, Reserved1, Reserved2, Reserved3; public IntPtr Pointer, Extra; }

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid id, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] out bool onCurrent);
        [PreserveSig] int GetWindowDesktopId(IntPtr hwnd, out Guid id);
        [PreserveSig] int MoveWindowToDesktop(IntPtr hwnd, ref Guid id);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }
}
