using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace CircleSwitch.App;

/// <summary>通知領域のアイコン。System.Windows.Forms は WPF と型名が重なるため、ここでは完全修飾で書く。</summary>
internal sealed class TrayIcon : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    private readonly System.Windows.Forms.NotifyIcon _notify;
    private readonly System.Windows.Forms.ContextMenuStrip _menu = new();
    private readonly System.Windows.Forms.ToolStripMenuItem _settings = new();
    private readonly System.Windows.Forms.ToolStripMenuItem _status = new();
    private readonly System.Windows.Forms.ToolStripMenuItem _exit = new();
    private IntPtr _iconHandle;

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
        _notify.Icon = Draw();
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

    /// <summary>濃い円盤に、上が青緑・下が橙の輪。画像ファイルは持たない。</summary>
    private Icon Draw()
    {
        int size = System.Windows.Forms.SystemInformation.SmallIconSize.Width;
        using (var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float margin = size * 0.04f;
                var disc = new RectangleF(margin, margin, size - margin * 2, size - margin * 2);
                using (var fill = new SolidBrush(Color.FromArgb(0x1E, 0x22, 0x2B))) g.FillEllipse(fill, disc);

                float width = Math.Max(2f, size * 0.14f);
                float inset = margin + width / 2 + size * 0.06f;
                var ring = new RectangleF(inset, inset, size - inset * 2, size - inset * 2);
                using (var top = new Pen(Color.FromArgb(0x43, 0xE0, 0xD0), width))
                using (var bottom = new Pen(Color.FromArgb(0xFF, 0xB5, 0x47), width))
                {
                    g.DrawArc(top, ring, 190, 160);
                    g.DrawArc(bottom, ring, 10, 160);
                }
            }
            _iconHandle = bitmap.GetHicon();
        }
        return Icon.FromHandle(_iconHandle);
    }

    public void Dispose()
    {
        _notify.Visible = false;
        _notify.Dispose();
        _menu.Dispose();
        if (_iconHandle != IntPtr.Zero)
        {
            DestroyIcon(_iconHandle);
            _iconHandle = IntPtr.Zero;
        }
    }
}
