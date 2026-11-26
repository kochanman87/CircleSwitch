using System.Collections.Generic;
using System.Linq;
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>今動いているアプリを一覧から、またはファイルから、アプリを1つ選ぶ小窓。</summary>
internal sealed class AppPicker : Window
{
    private static readonly IconStore Icons = new();

    private readonly DesktopWindows _desktop;
    private readonly ListBox _list = new();
    private RegisteredApp? _result;

    /// <returns>選ばれたアプリ。取りやめなら null。</returns>
    internal static RegisteredApp? Pick(Window owner, DesktopWindows desktop)
    {
        var picker = new AppPicker(desktop) { Owner = owner };
        return picker.ShowDialog() == true ? picker._result : null;
    }

    private AppPicker(DesktopWindows desktop)
    {
        _desktop = desktop;
        Title = Strings.PickerTitle;
        Width = 420;
        Height = Math.Min(480, SystemParameters.WorkArea.Height - 40);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        // 設定画面と同じテーマ（SettingsUi.Use は設定窓が済ませている）
        Resources = SettingsUi.Styles();
        Background = SettingsUi.Back;
        Foreground = SettingsUi.Text;
        FontSize = 13;
        SourceInitialized += (_, _) => Native.SetDarkTitleBar(new System.Windows.Interop.WindowInteropHelper(this).Handle, SettingsUi.IsDark);

        var apps = Running();
        foreach (var app in apps)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Image
            {
                Source = Icons.For(new AppEntry(app.AppKey, app.Name, [], app)),
                Width = 24,
                Height = 24,
                Margin = new Thickness(0, 0, 8, 0),
            });
            row.Children.Add(new TextBlock { Text = app.Name, VerticalAlignment = VerticalAlignment.Center });
            var item = new ListBoxItem { Content = row, Tag = app };
            AutomationProperties.SetName(item, app.Name);
            _list.Items.Add(item);
        }
        AutomationProperties.SetAutomationId(_list, "pickerList");
        _list.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(_list, source) is ListBoxItem) Accept();
        };

        var ok = SettingsUi.Button(Strings.Ok, "pickerOk", Accept);
        ok.Width = 90;
        ok.IsDefault = true;
        ok.Margin = new Thickness(0, 0, 8, 0);
        var file = SettingsUi.Button(Strings.PickFromFile, "pickerFile", FromFile);
        file.Margin = new Thickness(0, 0, 8, 0);
        var cancel = SettingsUi.Button(Strings.CancelButton, "pickerCancel", () => DialogResult = false);
        cancel.Width = 90;
        cancel.IsCancel = true;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(file);
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        var heading = new TextBlock { Text = apps.Count > 0 ? Strings.PickerRunning : Strings.PickerNone, Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);
        root.Children.Add(_list);
        Content = root;
    }

    private void Accept()
    {
        if (_list.SelectedItem is not ListBoxItem { Tag: RegisteredApp app }) return;
        _result = app;
        DialogResult = true;
    }

    private void FromFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Strings.ExeFilter, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        var path = dialog.FileName;
        var app = AppIdentifier.RegistrationOfFile(path, _desktop);
        if (!AppSettings.CanLaunch(app)) return;
        _result = app;
        DialogResult = true;
    }

    private List<RegisteredApp> Running() => _desktop.Read()
        .GroupBy(w => w.AppKey, StringComparer.OrdinalIgnoreCase)
        .Select(g => RegisteredApp.FromRunning(g.Key, g.First().AppName))
        .OfType<RegisteredApp>()
        .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
        .ToList();
}
