using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// 全般: 1枚のカードに「自動起動」「全画面では出さない」「テーマ」「言語」、その下に「除外するアプリ」のカード。
/// 2026-11-25 ユーザー承認で旧「一般」と旧「除外」を1ページにした。
/// </summary>
internal sealed class GeneralPage(SettingsContext context) : SettingsPage(context)
{
    private static readonly UiLanguage[] Languages = [UiLanguage.Auto, UiLanguage.Japanese, UiLanguage.English];
    private static readonly UiTheme[] Themes = [UiTheme.Dark, UiTheme.Light, UiTheme.System];

    private CheckBox _autoStart = null!, _fullscreen = null!, _checkUpdates = null!;
    private ComboBox _language = null!;
    private SettingsUi.Segments _theme = null!;
    private StackPanel _list = null!;
    private IReadOnlyList<RegisteredApp>? _items;

    internal override string Title => Strings.PageGeneral;

    internal override FrameworkElement Build()
    {
        var page = new StackPanel();

        // 自動起動は設定ファイルでなく Windows 側（レジストリ）の値。利用者のクリック（Click）の時だけ書く
        _autoStart = SettingsUi.Toggle("autostart", on =>
        {
            if (Context.IsLoading()) return;
            if (AutoStart.Set(on))
            {
                Context.ShowMessage("");
                return;
            }
            _autoStart.IsChecked = AutoStart.IsEnabled();
            Context.ShowMessage(Strings.AutoStartFailed);
        });

        _fullscreen = SettingsUi.Toggle("fullscreen", on =>
        {
            if (Context.IsLoading() || on == Context.Current().DisableInFullscreen) return;
            Context.Apply(s => s with { DisableInFullscreen = on });
        });

        // 変えると窓がその場で塗り直される（SettingsWindow.Apply が作り直す）
        _theme = new SettingsUi.Segments("theme", index =>
        {
            var theme = Themes[index];
            if (Context.IsLoading() || theme == Context.Current().Theme) return;
            Context.Apply(s => s with { Theme = theme });
        }, Strings.ThemeDark, Strings.ThemeLight, Strings.ThemeSystem);

        _language = SettingsUi.Combo("language", 160, index =>
        {
            if (Context.IsLoading()) return;
            var language = Languages[index];
            if (language == Context.Current().Language) return;
            Context.Apply(s => s with { Language = language });
        }, Strings.LanguageAuto, Strings.LanguageJapanese, Strings.LanguageEnglish);

        // 更新（2026-11-26）: 起動時に確認するか、と、今の版＋「今すぐ確認」
        _checkUpdates = SettingsUi.Toggle("checkUpdates", on =>
        {
            if (Context.IsLoading() || on == Context.Current().CheckUpdates) return;
            Context.Apply(s => s with { CheckUpdates = on });
        });
        var checkNow = SettingsUi.Button(Strings.UpdateCheckNow, "checkNow", () => Updates.CheckNow(Window.GetWindow(_checkUpdates)));
        // このアプリの GitHub（2026-11-29 ユーザー指示）。版の行の下
        var github = SettingsUi.Button(Strings.OpenLink, "openGitHub", () => OpenUrl(Updates.Repository));

        page.Children.Add(SettingsUi.CardRows(
            (Strings.AutoStartLabel, _autoStart),
            (Strings.NoFullscreen, _fullscreen),
            (Strings.ThemeLabel, _theme),
            (Strings.LanguageLabel, _language),
            (Strings.UpdateAutoLabel, _checkUpdates),
            (Strings.UpdateVersionLabel(Updates.Version), checkNow),
            ("GitHub", github)));

        // 除外するアプリ（前面にある間は円を出さない）。各行に ×、最後に「＋ 追加」
        page.Children.Add(SettingsUi.Group(Strings.ExcludedLabel));
        _list = new StackPanel();
        AutomationProperties.SetAutomationId(_list, "excluded");
        var add = SettingsUi.IconTextButton(SettingsUi.GlyphAdd, Strings.Add, "excludedAdd", Add);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Background = Brushes.Transparent;
        add.BorderBrush = Brushes.Transparent;
        add.Foreground = SettingsUi.Accent;
        add.Margin = new Thickness(-8, 8, 0, 8);
        var excluded = new StackPanel();
        excluded.Children.Add(_list);
        excluded.Children.Add(add);
        var card = SettingsUi.Panel(excluded);
        card.Padding = new Thickness(16, 0, 14, 0);
        page.Children.Add(card);
        return page;
    }

    internal override void Load(AppSettings settings)
    {
        _autoStart.IsChecked = AutoStart.IsEnabled(); // 読むだけ
        _fullscreen.IsChecked = settings.DisableInFullscreen;
        _checkUpdates.IsChecked = settings.CheckUpdates;
        _language.SelectedIndex = Array.IndexOf(Languages, settings.Language);
        _theme.Choose(Array.IndexOf(Themes, settings.Theme));
        if (ReferenceEquals(_items, settings.Excluded)) return; // 変わっていなければ作り直さない（フォーカスを失わない）
        _items = settings.Excluded;
        _list.Children.Clear();
        for (int i = 0; i < _items.Count; i++)
        {
            var app = _items[i];
            var icon = new Image { Source = Context.Icons.For(new AppEntry(app.AppKey, app.Name, [], app)), Width = 20, Height = 20, Margin = new Thickness(0, 0, 12, 0) };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            var name = new StackPanel { Orientation = Orientation.Horizontal };
            name.Children.Add(icon);
            name.Children.Add(new TextBlock { Text = app.Name, Foreground = SettingsUi.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            string key = app.AppKey;
            var remove = SettingsUi.IconButton(SettingsUi.GlyphClose, Strings.RemoveApp(app.Name), "excludedRemove:" + i, () => Remove(key), 28);
            _list.Children.Add(SettingsUi.CardRow(name, remove, app.Name));
            _list.Children.Add(SettingsUi.Separator()); // 最後の行と「＋ 追加」の間も区切る
        }
    }

    private void Add()
    {
        if (Context.IsLoading() || Context.PickApp() is not { } app) return;
        if (IndexOf(Context.Current().Excluded, app.AppKey) >= 0)
        {
            Context.ShowMessage(Strings.AlreadyListed(app.Name));
            return;
        }
        Context.Apply(s => IndexOf(s.Excluded, app.AppKey) >= 0 ? s : s with { Excluded = [.. s.Excluded, app] });
    }

    private void Remove(string key)
    {
        if (Context.IsLoading()) return;
        Context.Apply(s => s with { Excluded = s.Excluded.Where(a => !string.Equals(a.AppKey, key, StringComparison.OrdinalIgnoreCase)).ToArray() });
    }

    private static int IndexOf(IReadOnlyList<RegisteredApp> apps, string key)
    {
        for (int i = 0; i < apps.Count; i++)
            if (string.Equals(apps[i].AppKey, key, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}
