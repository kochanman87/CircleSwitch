using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using CircleSwitch.Core;
using Velopack;

namespace CircleSwitch.App;

/// <summary>
/// 右下のアイコンに常駐する。保存するのは設定と枠の位置だけ（動作の記録は保存しない）。
///   --exit-after 秒     時間が来たら自動終了（試験で残留させない）
///   --data-dir フォルダ  保存先を分ける（試験用）
///   --pin exeのパス     下の枠の代わりに登録する（試験用。複数可。--data-dir が無ければ何も保存しない）
///   --status on         動作状況の窓を出し、閉じたら終了する（試験用）。常駐中なら、その動作状況を開くだけ
///   --snapshot png      入力の監視も保存もせず、今の円を画像に書いて終わる（見た目の確認用。他の指定と併用可）
///   --demo on           --snapshot と併用。この PC の窓を読まず、見本のアプリを並べた円を透明な背景で書く（README の画像用。DemoRing）
/// </summary>
internal static class Program
{
    private sealed record Options(int ExitAfter, string? Directory, IReadOnlyList<RegisteredApp> Pins, bool Status, string? Snapshot, bool Demo);

    [STAThread]
    private static int Main(string[] args)
    {
        // インストーラー・更新の係がこの exe を特別な引数で呼ぶ。その時はここで処理して終わる（Velopack の決まり。
        // 引数の読み取りより前に置く。普段の起動では何もしない）。2026-11-26
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => AutoStart.RemoveIfThis())
            .Run();

        Options options;
        try { options = Parse(args); }
        catch (Exception e) when (e is ArgumentException or FormatException or NotSupportedException)
        {
            MessageBox.Show($"{Strings.StartFailed}\n{e.Message}", Strings.ProductName);
            return 1;
        }

        var keeper = new SettingsKeeper(options.Directory, options.Pins);
        Strings.Use(keeper.Current.Language);

        if (options.Snapshot is { } file)
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            using var viewer = new SwitcherController(keeper, _ => { }, _ => { }, readOnly: true);
            if (options.Demo) viewer.SaveDemoSnapshot(Path.GetFullPath(file));
            else viewer.SaveSnapshot(Path.GetFullPath(file));
            return 0;
        }

        // 保存先を分けた起動は、本物の常駐と合図を交わさない（本物の設定画面を開いて書き込まないため）
        string name = AppIdentity.InstanceName(options.Directory);
        if (name != AppIdentity.Id && Mutex.TryOpenExisting($@"Local\{AppIdentity.Id}", out var real))
        {
            // 本物が常駐中。入力の監視を二重にしないよう、試験の起動は何もせず終わる
            real.Dispose();
            return 2;
        }
        using var single = new Mutex(initiallyOwned: true, $@"Local\{name}", out bool first);
        using var showStatus = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Status");
        using var showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Settings");
        if (!first)
        {
            // 常駐中の方に設定画面を出してもらう（アイコンが隠れていても辿り着けるように）
            (options.Status ? showStatus : showSettings).Set();
            return 0;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SwitcherController? controller = null;
        TrayIcon? tray = null;
        RegisteredWaitHandle? waiting = null, waitingStatus = null;
        bool stopping = false;

        void Release()
        {
            controller?.Dispose(); // メッセージを出す前に、入力の監視を外す
            tray?.Dispose();
            waiting?.Unregister(null);
            waitingStatus?.Unregister(null);
        }

        void Stop(Exception? error)
        {
            if (stopping) return;
            stopping = true;
            Release();
            if (error is not null)
                MessageBox.Show($"{Strings.StoppedByError}\n{error.GetType().Name}: {error.Message}", Strings.ProductName);
            app.Shutdown(error is null ? 0 : 1);
        }

        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            Stop(e.Exception);
        };
        app.SessionEnding += (_, _) => Stop(null);

        try
        {
            // 読めなかったのに初回扱いで設定画面を出さない
            bool firstRun = keeper.State == LoadState.Missing && options.Pins.Count == 0;
            var activity = new ActivityLog();
            var status = new StatusWindow(closeExits: options.Status, exit: () => Stop(null), activity);
            if (!keeper.SaveUpgrade()) activity.Add(Strings.SaveFailed);
            controller = new SwitcherController(keeper, activity.Add, Stop);
            controller.Start();

            SettingsWindow? window = null;
            var settingsSource = new DesktopWindows();

            void OpenSettings()
            {
                if (stopping) return;
                if (window is null)
                {
                    var opened = new SettingsWindow(() => keeper.Current, settingsSource, controller.PeekRing, controller.MoveFromSettings, Save, activity, controller.SetTestArea);
                    // 円で並びを変えたら設定画面にすぐ出す。閉じたら購読を外す
                    controller.ArrangementChanged += opened.Rearranged;
                    opened.Closed += (_, _) =>
                    {
                        controller.ArrangementChanged -= opened.Rearranged;
                        window = null;
                    };
                    window = opened;
                    window.Show();
                }
                if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                window.Activate();
            }

            bool Save(AppSettings next)
            {
                if (stopping) return keeper.Save(next); // 閉じる間際の入力。片付けた物には触らない
                if (!controller.Change(next)) return false;
                Strings.Use(keeper.Current.Language);
                status.RefreshText();
                tray?.RefreshText();
                return true;
            }

            tray = new TrayIcon(OpenSettings, status.Open, () => Stop(null));

            // 自動更新。保存先を分けた試験の起動では確認しない（インストール版でもない）
            Updates.Start(() => keeper.Current, Save, activity.Add, () => Stop(null));
            // 待ちの続きを画面スレッドで受けるため、画面の処理が回り始めてから呼ぶ
            if (options.Directory == SettingsKeeper.DefaultDirectory)
                app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, Updates.CheckAtStartup);
            waiting = ThreadPool.RegisterWaitForSingleObject(
                showSettings, (_, _) => app.Dispatcher.BeginInvoke(OpenSettings), null, Timeout.Infinite, executeOnlyOnce: false);

            waitingStatus = ThreadPool.RegisterWaitForSingleObject(
                showStatus, (_, _) => app.Dispatcher.BeginInvoke(status.Open), null, Timeout.Infinite, executeOnlyOnce: false);

            if (options.ExitAfter > 0)
            {
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(options.ExitAfter) };
                timer.Tick += (_, _) => Stop(null);
                timer.Start();
            }

            if (keeper.State is LoadState.Broken or LoadState.TooNew)
            {
                activity.Add(keeper.State == LoadState.Broken ? Strings.SettingsBroken : Strings.SettingsTooNew);
                status.Open();
            }
            else if (options.Status) status.Open();
            else if (firstRun) OpenSettings();

            return app.Run();
        }
        catch (Exception e)
        {
            Release();
            MessageBox.Show($"{Strings.StartFailed}\n{e.GetType().Name}: {e.Message}", Strings.ProductName);
            return 1;
        }
    }

    private static Options Parse(string[] args)
    {
        int seconds = 0;
        bool status = false, demo = false;
        string? directory = null, snapshot = null;
        var pins = new List<RegisteredApp>();
        // 値の付け忘れを黙って捨てない（自動終了しないまま残るため）
        if (args.Length % 2 != 0) throw new ArgumentException("指定に値が無い");
        for (int i = 0; i < args.Length; i += 2)
        {
            string value = args[i + 1];
            switch (args[i])
            {
                case "--exit-after": seconds = int.Parse(value, CultureInfo.InvariantCulture); break;
                case "--data-dir": directory = Path.GetFullPath(value); break;
                case "--status": status = value == "on"; break;
                case "--snapshot": snapshot = value; break;
                case "--demo": demo = value == "on"; break;
                case "--pin":
                    var path = Path.GetFullPath(value);
                    var key = AppIdentifier.OfFile(path);
                    pins.Add(new RegisteredApp(key, Path.GetFileNameWithoutExtension(path), AppKeys.LaunchPathOf(key)));
                    break;
                default: throw new ArgumentException($"不明な指定: {args[i]}");
            }
        }
        // 試験用の登録を、本物の設定へ書き込まない
        if (pins.Count == 0) directory ??= SettingsKeeper.DefaultDirectory;
        // 見本は画像にする時だけ（常駐の起動で見本を出さない）
        if (demo && snapshot is null) throw new ArgumentException("--demo は --snapshot と一緒に使う");
        return new Options(seconds, directory, pins, status, snapshot, demo);
    }
}
