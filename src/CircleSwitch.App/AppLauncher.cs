using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using CircleSwitch.Core;

namespace CircleSwitch.App;

internal static class AppLauncher
{
    /// <returns>前面まで出せたか。false は、起動はしたが窓が出ない、または待つ間にユーザーが他の窓へ移った。</returns>
    internal static async Task<bool> LaunchAsync(RegisteredApp app, DesktopWindows desktop)
    {
        var before = Native.GetForegroundWindow();
        var info = new ProcessStartInfo(AppIdentifier.LaunchTarget(app.LaunchPath))
        {
            UseShellExecute = true,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        await Task.Run(() => Process.Start(info)?.Dispose());

        AppWindowInfo? window = null;
        long end = Environment.TickCount64 + Tuning.LaunchWaitMilliseconds;
        while (window is null && Environment.TickCount64 < end)
        {
            await Task.Delay(Tuning.WaitStepMilliseconds * 10);
            window = desktop.Read().FirstOrDefault(w => string.Equals(w.AppKey, app.AppKey, StringComparison.OrdinalIgnoreCase));
        }
        if (window is null) return false;

        var hwnd = new IntPtr(window.Handle);
        var front = Native.GetForegroundWindow();
        // 起動を待つ間にユーザーが他へ移っていたら奪わない
        if (front != IntPtr.Zero && front != before && Native.ProcessIdOf(front) != Native.ProcessIdOf(hwnd)) return false;

        return await WindowActivator.ActivateAsync(hwnd) == ActivationResult.Done;
    }
}
