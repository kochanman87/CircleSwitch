using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace CircleSwitch.App;

/// <summary>
/// ショートカット（.lnk）のリンク先を読む。外部パッケージなしで、Windows の IShellLinkW を使う。
/// 読むだけで、ショートカットの解決（Resolve）はしない（探索で時間がかかったり、確認の窓が出たりしないように）。
/// 画面（STA）のスレッドから呼ぶ。
/// </summary>
internal static class ShortcutReader
{
    private const int MaxPath = 1024;

    /// <summary>リンク先の実行ファイル（.exe）のパス。.exe でない・存在しない・読めない時は null。</summary>
    internal static string? ExeOf(string linkPath)
    {
        object? link = null;
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"), throwOnError: true)!; // ShellLink
            link = Activator.CreateInstance(type);
            if (link is null) return null;
            ((IPersistFile)link).Load(linkPath, 0); // STGM_READ
            var text = new StringBuilder(MaxPath);
            ((IShellLinkW)link).GetPath(text, text.Capacity, IntPtr.Zero, 0);
            string target = text.ToString();
            if (target.Length == 0) return null; // ストアアプリなど、ファイルのパスを持たない
            if (!string.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase)) return null;
            return File.Exists(target) ? target : null;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidCastException or ArgumentException)
        {
            return null;
        }
        finally
        {
            if (link is not null && Marshal.IsComObject(link)) Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        // 並びは Windows の定義どおり（入れ替えると別の関数が呼ばれる）。使うのは GetPath だけ
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int maxChars, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int maxChars);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int maxChars);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int maxChars);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int maxChars, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }

    [ComImport, Guid("0000010B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile
    {
        // IPersist から続く並び
        void GetClassID(out Guid classId);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, int mode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string fileName, [MarshalAs(UnmanagedType.Bool)] bool remember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string fileName);
    }
}
