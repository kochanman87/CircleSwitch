using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// 新しい版の知らせ（CursorJump の UpdateDialog と同じ3択: 更新する／後で／この版を飛ばす）。
/// 「更新する」は取得まで済ませてから閉じる（取得中は進み具合を出し、失敗したら選び直せる）。
/// 見た目は設定画面と同じ部品・配色（SettingsUi）。
/// </summary>
internal sealed class UpdateWindow : Window
{
    internal enum Choice { Later, Skip, Update }

    private readonly Func<Action<int>, Task<bool>> _download;
    private readonly TextBlock _state;
    private readonly Button _update, _later, _skip;
    private Choice _choice = Choice.Later;
    private bool _downloading;

    /// <param name="download">取得する。進み具合（0〜100）は別のスレッドから来ることがある。</param>
    internal static Choice Ask(Window? owner, UiTheme theme, string current, string next, string? notes, Func<Action<int>, Task<bool>> download)
    {
        var window = new UpdateWindow(theme, current, next, notes, download);
        if (owner is { IsVisible: true }) window.Owner = owner;
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.ShowDialog();
        return window._choice;
    }

    private UpdateWindow(UiTheme theme, string current, string next, string? notes, Func<Action<int>, Task<bool>> download)
    {
        _download = download;
        SettingsUi.Use(theme); // 設定画面と同じ配色
        Resources = SettingsUi.Styles();
        Background = SettingsUi.Back;
        Foreground = SettingsUi.Text;
        Title = Strings.UpdateTitle;
        FontSize = 13;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = true;
        SourceInitialized += (_, _) => Native.SetDarkTitleBar(new WindowInteropHelper(this).Handle, SettingsUi.IsDark);

        var body = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        var heading = SettingsUi.Heading(Strings.UpdateTitle);
        heading.FontSize = 20;
        heading.Margin = new Thickness(0, 0, 0, 10);
        body.Children.Add(heading);
        body.Children.Add(new TextBlock { Text = Strings.UpdateVersions(current, next), Foreground = SettingsUi.Text, TextWrapping = TextWrapping.Wrap });

        // 変更点（リリースノート。Markdown をそのまま出す。CursorJump と同じ）
        body.Children.Add(SettingsUi.Group(Strings.UpdateNotes));
        var text = new TextBox
        {
            Text = string.IsNullOrWhiteSpace(notes) ? "-" : notes, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 220, MinHeight = 60,
            Background = SettingsUi.Field, Foreground = SettingsUi.Text, BorderBrush = SettingsUi.Line, Padding = new Thickness(6),
        };
        body.Children.Add(text);

        _state = new TextBlock { Foreground = SettingsUi.Sub, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        body.Children.Add(_state);

        _update = SettingsUi.Button(Strings.UpdateNow, "updateNow", Update);
        _update.Background = SettingsUi.AccentBack;
        _later = SettingsUi.Button(Strings.UpdateLater, "updateLater", () => Finish(Choice.Later));
        _skip = SettingsUi.Button(Strings.UpdateSkip, "updateSkip", () => Finish(Choice.Skip));
        _later.Margin = _skip.Margin = new Thickness(8, 0, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(_update);
        buttons.Children.Add(_later);
        buttons.Children.Add(_skip);
        body.Children.Add(buttons);
        Content = body;

        // 取得中は閉じさせない（途中の物を残して終わらせない）
        Closing += (_, e) => e.Cancel = _downloading;
    }

    private void Finish(Choice choice)
    {
        if (_downloading) return;
        _choice = choice;
        Close();
    }

    private async void Update()
    {
        if (_downloading) return;
        _downloading = true;
        _update.IsEnabled = _later.IsEnabled = _skip.IsEnabled = false;
        _state.Visibility = Visibility.Visible;
        _state.Text = Strings.UpdateDownloading(0);
        bool ok = await _download(p => Dispatcher.BeginInvoke(() => { if (_downloading) _state.Text = Strings.UpdateDownloading(p); }));
        _downloading = false;
        if (ok)
        {
            _choice = Choice.Update;
            Close();
            return;
        }
        _state.Text = Strings.UpdateDownloadFailed;
        _update.IsEnabled = _later.IsEnabled = _skip.IsEnabled = true;
    }
}
