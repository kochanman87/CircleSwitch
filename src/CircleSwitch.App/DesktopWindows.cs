using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>今ある窓を読み、どのアプリの窓かを決める。窓には一切手を加えない。</summary>
internal sealed class DesktopWindows
{
    private const string StoreFrameClass = "ApplicationFrameWindow";
    private readonly ShellInterop _shell = new();
    private readonly uint _ownProcess = (uint)Environment.ProcessId;
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);

    internal IReadOnlyList<AppWindowInfo> Read()
    {
        var handles = new List<IntPtr>();
        Native.EnumWindows((hwnd, _) => { handles.Add(hwnd); return true; }, IntPtr.Zero);

        var result = new List<AppWindowInfo>();
        for (int z = 0; z < handles.Count; z++)
        {
            var hwnd = handles[z];
            if (!Native.IsWindowVisible(hwnd)) continue;

            var title = Native.TitleOf(hwnd);
            var className = Native.ClassOf(hwnd);
            long style = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
            bool cloaked = Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_CLOAKED, out var value, sizeof(int)) == 0 && value != 0;
            bool hasArea = Native.IsIconic(hwnd)
                || (Native.GetWindowRect(hwnd, out var rect) && rect.Right > rect.Left && rect.Bottom > rect.Top);

            var traits = new WindowTraits(
                Visible: true,
                Cloaked: cloaked,
                OnCurrentDesktop: null,
                ToolWindow: (style & Native.WS_EX_TOOLWINDOW) != 0,
                AppWindow: (style & Native.WS_EX_APPWINDOW) != 0,
                Owned: Native.GetWindow(hwnd, Native.GW_OWNER) != IntPtr.Zero,
                NoActivate: (style & Native.WS_EX_NOACTIVATE) != 0,
                OwnProcess: Native.ProcessIdOf(hwnd) == _ownProcess,
                ClassName: className,
                HasTitle: title.Length > 0,
                HasArea: hasArea);

            // 仮想デスクトップの問合せは別プロセスとの通信なので、他の条件を通った窓だけに行う
            if (!WindowRules.IsSwitchable(traits)) continue;
            if (!WindowRules.IsSwitchable(traits with { OnCurrentDesktop = _shell.IsOnCurrentDesktop(hwnd) })) continue;

            var (key, name) = Identify(hwnd, className, title);
            result.Add(new AppWindowInfo(hwnd.ToInt64(), key, name, title, z, Native.IsIconic(hwnd)));
        }
        return result;
    }

    /// <summary>今の仮想デスクトップ。枠の位置をデスクトップごとに覚えるために使う。</summary>
    /// <param name="current">Read の結果（全て今のデスクトップの窓）。</param>
    internal Guid CurrentDesktop(IReadOnlyList<AppWindowInfo> current)
    {
        foreach (var window in current)
        {
            if (_shell.DesktopIdOf(new IntPtr(window.Handle)) is { } id) return id;
        }
        return Guid.Empty;
    }

    private (string Key, string Name) Identify(IntPtr hwnd, string className, string title)
    {
        var process = Native.ProcessIdOf(hwnd);

        if (className == StoreFrameClass)
        {
            // ストアアプリの外枠は共通のプロセスなので、実行ファイルでは区別できない
            if (ShellInterop.AppUserModelId(hwnd) is { Length: > 0 } id) return ($"aumid:{id}", title);

            uint content = 0;
            Native.EnumChildWindows(hwnd, (child, _) =>
            {
                var owner = Native.ProcessIdOf(child);
                if (owner == process) return true;
                content = owner;
                return false;
            }, IntPtr.Zero);
            if (content == 0) return ($"hwnd:{hwnd}", title);
            process = content;
        }

        return AppIdentifier.OfProcess(process) is { } app ? (app.Key, NameOf(app.Path)) : ($"pid:{process}", title);
    }

    internal string NameOf(string path)
    {
        if (_names.TryGetValue(path, out var cached)) return cached;

        string? name = null;
        try { name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ExternalException)
        {
            // 説明を読めなければファイル名で表示する
        }
        if (string.IsNullOrEmpty(name)) name = Path.GetFileNameWithoutExtension(path);
        return _names[path] = name;
    }
}

/// <summary>窓を最後に使った順番を覚える。最小化すると重なり順では分からなくなるため。保存はしない。</summary>
internal sealed class RecentWindows : IDisposable
{
    private readonly Dictionary<long, long> _order = [];
    private readonly Native.WinEventProc _proc;
    private readonly IntPtr _hook;
    private long _next;

    internal RecentWindows()
    {
        _proc = (_, _, hwnd, _, _, _, _) => Remember(hwnd);
        _hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _proc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
        Remember(Native.GetForegroundWindow());
    }

    private void Remember(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        long order = ++_next;
        _order[hwnd.ToInt64()] = order;
        // 確認画面などの子の窓を使ったら、持ち主の窓を使ったことにする
        var root = Native.GetAncestor(hwnd, Native.GA_ROOTOWNER);
        if (root != IntPtr.Zero) _order[root.ToInt64()] = order;
    }

    internal void ForgetClosed()
    {
        foreach (var handle in _order.Keys.Where(h => !Native.IsWindow(new IntPtr(h))).ToArray())
            _order.Remove(handle);
    }

    internal long OrderOf(long handle) => _order.GetValueOrDefault(handle);

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) Native.UnhookWinEvent(_hook);
    }
}
