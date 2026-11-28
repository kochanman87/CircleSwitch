using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using CircleSwitch.Core;
using Velopack;
using Velopack.Sources;

namespace CircleSwitch.App;

/// <summary>
/// 自動更新（2026-11-26 ユーザー指示。CursorJump の UpdateService を流用、Velopack + GitHub Releases）。
/// - 起動時: 設定が「確認する」で、インストール版の時だけ確認する。新しい版があれば知らせる（飛ばした版は知らせない）。
/// - 手動: 設定画面「全般」の「今すぐ確認」。結果を必ず言う（最新・失敗・インストール版でない、を区別する。
///   CursorJump では全部「最新です」と出て原因が分からなかった）。
/// - 更新する: 取得してから、このアプリを普通に終了し、終わるのを待って入れ替え・再起動する（WaitExitThenApplyUpdates）。
///   強制終了しない（入力の監視を外し、設定を書き終えてから終わる）。
/// 呼ぶのは画面スレッドだけ。確認の失敗で起動・常駐を止めない。
/// </summary>
internal static class Updates
{
    /// <summary>
    /// リリースを置く所。2026-11-26 時点で非公開（ユーザーが後で公開する予定）。
    /// 非公開の間は、合言葉なしの確認は失敗する見込み（未確認）。
    /// </summary>
    /// <summary>このアプリのリポジトリ。更新の確認先で、設定「全般」の GitHub の行も開く（2026-11-29 ユーザー指示）。</summary>
    internal const string Repository = "https://github.com/kochanman87/CircleSwitch";

    private static UpdateManager? _manager;
    private static Func<AppSettings> _current = () => new AppSettings();
    private static Func<AppSettings, bool> _save = _ => false;
    private static Action<string> _log = _ => { };
    private static Action _exit = () => { };
    private static bool _busy;

    /// <summary>今の版（0.1.1 の形）。</summary>
    internal static string Version =>
        UpdateRules.Display(typeof(Updates).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>インストーラーで入れた物か（publish の試用 exe・--data-dir の試験では false）。</summary>
    internal static bool IsInstalled => _manager?.IsInstalled == true;

    /// <param name="exit">アプリを普通に終了する（Program の Stop）。</param>
    internal static void Start(Func<AppSettings> current, Func<AppSettings, bool> save, Action<string> log, Action exit)
    {
        (_current, _save, _log, _exit) = (current, save, log, exit);
        try { _manager = new UpdateManager(new GithubSource(Repository, null, false, null), null, null); }
        catch (Exception e) { log(Strings.UpdateFailedLog(e.GetType().Name)); }
    }

    internal static async void CheckAtStartup()
    {
        if (!UpdateRules.CheckAtStartup(_current(), IsInstalled)) return;
        await Check(manual: false, owner: null);
    }

    internal static async void CheckNow(Window? owner) => await Check(manual: true, owner);

    private static async Task Check(bool manual, Window? owner)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (!IsInstalled || _manager is not { } manager)
            {
                if (manual) Say(owner, Strings.UpdateNotInstalled);
                return;
            }

            UpdateInfo? info;
            try { info = await manager.CheckForUpdatesAsync(); }
            catch (Exception e)
            {
                _log(Strings.UpdateFailedLog(e.GetType().Name));
                if (manual) Say(owner, Strings.UpdateCheckFailed);
                return;
            }

            if (info is null)
            {
                _log(Strings.UpdateLatest(Version));
                if (manual) Say(owner, Strings.UpdateLatest(Version));
                return;
            }

            var target = info.TargetFullRelease;
            string version = target.Version.ToString();
            _log(Strings.UpdateFound(version));
            if (!UpdateRules.Notify(version, _current(), manual)) return;

            var choice = UpdateWindow.Ask(owner, _current().Theme, Version, version, target.NotesMarkdown, async progress =>
            {
                try
                {
                    await manager.DownloadUpdatesAsync(info, progress, default);
                    return true;
                }
                catch (Exception e)
                {
                    _log(Strings.UpdateFailedLog(e.GetType().Name));
                    return false;
                }
            });

            if (choice == UpdateWindow.Choice.Skip)
            {
                if (!_save(_current() with { SkippedVersion = version })) _log(Strings.SaveFailed);
                return;
            }
            if (choice != UpdateWindow.Choice.Update) return;

            try
            {
                // 入れ替えの係（Update.exe）が、このアプリの終了を待ってから入れ替えて起動し直す
                manager.WaitExitThenApplyUpdates(target, false, true, null);
            }
            catch (Exception e)
            {
                _log(Strings.UpdateFailedLog(e.GetType().Name));
                Say(owner, Strings.UpdateApplyFailed);
                return;
            }
            _exit();
        }
        finally { _busy = false; }
    }

    private static void Say(Window? owner, string text)
    {
        if (owner is not null) MessageBox.Show(owner, text, Strings.ProductName);
        else MessageBox.Show(text, Strings.ProductName);
    }
}
