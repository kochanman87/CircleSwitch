using System;
using System.IO;
using System.Security;
using CircleSwitch.Core;
using Microsoft.Win32;

namespace CircleSwitch.App;

/// <summary>Windows 起動時の自動開始（現在のユーザーの Run）。書くのは設定の保存と、アンインストール時の削除だけ。起動時の同期やログはしない。</summary>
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

    /// <summary>
    /// アンインストールの時（Velopack が呼ぶ）。登録がこの exe を指していれば消す（消えた exe を Windows に起動させない）。
    /// 別の場所の exe（試用版など）を指す登録は残す。2026-11-26
    /// </summary>
    internal static void RemoveIfThis()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue(AppIdentity.Id) is not string value || Environment.ProcessPath is not { Length: > 0 } path) return;
            if (string.Equals(value.Trim('"'), path, StringComparison.OrdinalIgnoreCase)) key.DeleteValue(AppIdentity.Id, throwOnMissingValue: false);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { }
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
