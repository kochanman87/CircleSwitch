using System;
using System.IO;
using System.Security;
using CircleSwitch.Core;
using Microsoft.Win32;

namespace CircleSwitch.App;

/// <summary>Windows 起動時の自動開始（現在のユーザーの Run）。書くのは設定の保存だけ。起動時の同期やログはしない。</summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>読むだけ。値があれば有効とみなす。</summary>
    internal static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
            return key?.GetValue(AppIdentity.Id) is string { Length: > 0 };
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <returns>変更できたか。</returns>
    internal static bool Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (key is null) return false;
            if (enabled)
            {
                if (Environment.ProcessPath is not { Length: > 0 } path) return false;
                key.SetValue(AppIdentity.Id, $"\"{path}\"");
            }
            else
            {
                key.DeleteValue(AppIdentity.Id, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
