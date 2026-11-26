using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// アプリの鍵を作る唯一の所（一覧・除外・全画面の判定・ファイル選択・保存済みの値）。読むだけで、何も変えない。
/// 鍵の決め方は Core の AppKeys。実際のパスをそのまま鍵にしない（更新で変わる）。
/// </summary>
internal static class AppIdentifier
{
    private const int Success = 0, InsufficientBuffer = 122;

    /// <summary>動いているプロセスの鍵。ファイルに触らないので、入力の監視の中からも呼べる。</summary>
    internal static (string Key, string Path)? OfProcess(uint processId)
    {
        var process = OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process == IntPtr.Zero) return null;
        try
        {
            var text = new char[32768];
            int size = text.Length;
            if (!QueryFullProcessImageName(process, 0, text, ref size)) return null;
            var path = new string(text, 0, size);

            // パッケージの外の exe が親から名前を受け継いでいても、別のアプリとして扱う
            if (AppKeys.Packaged(path) is not null)
            {
                uint length = 256; // AUMID の上限は130文字
                var id = new char[length];
                if (GetApplicationUserModelId(process, ref length, id) == Success && length > 1)
                    return (AppKeys.Store + new string(id, 0, (int)length - 1), path);
            }
            return (AppKeys.Stable(path), path);
        }
        finally { CloseHandle(process); }
    }

    /// <summary>選ばれたファイル・保存済みのパスの鍵。</summary>
    internal static string OfFile(string path)
    {
        if (AppKeys.Packaged(path) is not { } packaged) return AppKeys.StableOfFile(path, FoldersIn, File.Exists);

        var roots = InstalledRoots(packaged.Family);
        // 今入っていない物は、分かる時（次の起動）までそのまま
        if (roots.Count == 0) return path;
        foreach (var root in roots)
        {
            if (Manifest(root) is { } manifest && AppKeys.AppIdIn(manifest, packaged.Inside) is { } id)
                return $"{AppKeys.Store}{packaged.Family}!{id}";
        }
        return AppKeys.Stable(path);
    }

    internal static RegisteredApp RegistrationOfFile(string path, DesktopWindows desktop)
    {
        var key = OfFile(path);
        return new RegisteredApp(key, desktop.NameOf(path), AppKeys.LaunchPathOf(key));
    }

    /// <summary>起動に渡す物。* は今ある最新の版に直す。</summary>
    internal static string LaunchTarget(string launchPath) =>
        launchPath.Contains('*') && ExeOf(launchPath) is { } exe ? exe : launchPath;

    /// <summary>鍵から、今ある実行ファイル（アイコンの取り出し・起動用）。分からなければ null。</summary>
    internal static string? ExeOf(string key)
    {
        if (AppKeys.StoreApp(key) is { } store)
        {
            foreach (var root in InstalledRoots(store.Family))
            {
                if (Manifest(root) is not { } manifest || AppKeys.ExecutableIn(manifest, store.AppId) is not { } inside) continue;
                var exe = Path.Combine(root, inside);
                if (File.Exists(exe)) return exe;
            }
            return null;
        }
        if (key.StartsWith(AppKeys.Store, StringComparison.Ordinal)) return null;
        if (!key.Contains('*')) return key;

        if (AppKeys.Packaged(key) is { } packaged)
        {
            foreach (var root in InstalledRoots(packaged.Family))
            {
                if (AppKeys.Newest($@"{root.TrimEnd('\\')}\{packaged.Inside}", FoldersIn, File.Exists) is { } found) return found;
            }
            return null;
        }
        return AppKeys.Newest(key, FoldersIn, File.Exists);
    }

    private static IEnumerable<string> FoldersIn(string folder)
    {
        try
        {
            return Directory.EnumerateDirectories(folder + @"\").Select(d => Path.GetFileName(d)).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    private static string? Manifest(string root)
    {
        try { return File.ReadAllText(Path.Combine(root, "AppxManifest.xml")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>今このユーザーに入っている、そのパッケージの場所（WindowsApps は列挙できないので API に聞く）。</summary>
    private static IReadOnlyList<string> InstalledRoots(string family)
    {
        uint count = 0, length = 0;
        int result = GetPackagesByPackageFamily(family, ref count, null, ref length, IntPtr.Zero);
        if (result is not (Success or InsufficientBuffer) || count == 0 || length == 0) return [];

        var buffer = Marshal.AllocHGlobal(checked((int)length * sizeof(char)));
        try
        {
            var names = new IntPtr[count];
            if (GetPackagesByPackageFamily(family, ref count, names, ref length, buffer) != Success) return [];

            var roots = new List<string>();
            for (int i = 0; i < count; i++)
            {
                if (Marshal.PtrToStringUni(names[i]) is not { } full) continue;
                uint size = 0;
                if (GetPackagePathByFullName(full, ref size, null) != InsufficientBuffer || size < 2) continue;
                var path = new char[size];
                if (GetPackagePathByFullName(full, ref size, path) == Success && size > 1) roots.Add(new string(path, 0, (int)size - 1));
            }
            return roots;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, [Out] char[] path, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref uint length, [Out] char[] id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackagesByPackageFamily(string family, ref uint count, [In, Out] IntPtr[]? fullNames, ref uint length, IntPtr buffer);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackagePathByFullName(string fullName, ref uint length, [Out] char[]? path);
}
