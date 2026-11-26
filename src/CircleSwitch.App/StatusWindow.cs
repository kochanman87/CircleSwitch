using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace CircleSwitch.App;

/// <summary>使い方と直近の動き。常駐中は閉じても終了しない。</summary>
internal sealed class StatusWindow : Window
{
    private readonly ActivityLog _activity;
    private readonly TextBox _log = new()
    {
        IsReadOnly = true,
        Height = 200,
        TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    private readonly TextBlock _running = new() { FontSize = 18, FontWeight = FontWeights.Bold };
    private readonly TextBlock _howTo = new() { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _hint = new() { Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _logLabel = new() { FontSize = 11 };
    private readonly Button _exit = new() { Height = 36, Margin = new Thickness(0, 12, 0, 0) };

    /// <param name="closeExits">閉じたら終了する（試験用）。</param>
    internal StatusWindow(bool closeExits, Action exit, ActivityLog activity)
    {
        _activity = activity;
        _activity.Changed += ShowLog;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _exit.Click += (_, _) => exit();
        Closing += (_, e) =>
        {
            if (Application.Current.Dispatcher.HasShutdownStarted) return;
            e.Cancel = true;
            Hide();
            // 閉じている最中に終了処理を始めない
            if (closeExits) Dispatcher.BeginInvoke(exit);
        };
        AutomationProperties.SetAutomationId(_log, "log");

        var panel = new StackPanel { Margin = new Thickness(14) };
        foreach (var part in new UIElement[] { _running, _howTo, _hint, _logLabel, _log, _exit }) panel.Children.Add(part);
        Content = panel;
        RefreshText();
    }

    internal void RefreshText()
    {
        Title = Strings.StatusTitle;
        _running.Text = Strings.Running;
        _howTo.Text = Strings.HowTo;
        _hint.Text = Strings.ExitHint;
        _logLabel.Text = Strings.LogLabel;
        _exit.Content = Strings.Exit;
    }

    internal void Open()
    {
        Show();
        ShowLog();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void ShowLog()
    {
        _log.Text = _activity.Text;
        _log.ScrollToEnd();
    }
}
