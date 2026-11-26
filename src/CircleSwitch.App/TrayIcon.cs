using System;
using System.Drawing;

namespace CircleSwitch.App;

/// <summary>通知領域のアイコン。System.Windows.Forms は WPF と型名が重なるため、ここでは完全修飾で書く。</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _notify;
    private readonly System.Windows.Forms.ContextMenuStrip _menu = new();
    private readonly System.Windows.Forms.ToolStripMenuItem _settings = new();
    private readonly System.Windows.Forms.ToolStripMenuItem _status = new();
    private readonly System.Windows.Forms.ToolStripMenuItem _exit = new();
    private readonly Icon _icon = Load();

    internal TrayIcon(Action openSettings, Action openStatus, Action exit)
    {
        _settings.Click += (_, _) => openSettings();
        _status.Click += (_, _) => openStatus();
        _exit.Click += (_, _) => exit();
        _menu.Items.Add(_settings);
        _menu.Items.Add(_status);
        _menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        _menu.Items.Add(_exit);

        _notify = new System.Windows.Forms.NotifyIcon { ContextMenuStrip = _menu };
        _notify.DoubleClick += (_, _) => openSettings();
        _notify.Icon = _icon;
        RefreshText();
        _notify.Visible = true;
    }

    /// <summary>言語を切り替えた時に呼ぶ。</summary>
    internal void RefreshText()
    {
        _settings.Text = Strings.TraySettings;
        _status.Text = Strings.TrayStatus;
        _exit.Text = Strings.TrayExit;
        _notify.Text = Strings.ProductName;
    }

    /// <summary>
    /// exe と同じアプリのアイコン（埋め込み資源。絵の正は scripts/make-icon.ps1）から、通知領域の大きさの物を選ぶ。
    /// 大きさは起動時の主画面の拡大率で決まる（SmallIconSize）。
    /// </summary>
    private static Icon Load()
    {
        using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("CircleSwitch.ico")
            ?? throw new InvalidOperationException("CircleSwitch.ico is not embedded");
        return new Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        _notify.Visible = false;
        _notify.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
