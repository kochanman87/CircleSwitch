using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// README 用の見本の円（2026-11-28 ユーザー指示「本物の円の画像を、見本のアプリで」）。
/// 円は本物と同じ描き方（SwitcherPopup.SaveSnapshot）で、並べるアプリだけを架空の物にする。
/// 他社のアイコン・この PC の窓の名前を画像に写さないため（公開・販売の可能性。CLAUDE.md）。
/// アイコンは自前の簡単な絵（色の板に白の線画）。鍵は "demo:" で始め、本物のアプリと混ざらない。
/// 使うのは `--snapshot <png> --demo on` の時だけ。保存も入力の監視もしない。
/// </summary>
internal static class DemoRing
{
    private const string Prefix = "demo:";

    /// <summary>見本のアプリ（名前・板の色・絵・窓の題名）。題名が2つ以上なら外周に窓が並ぶ。</summary>
    private sealed record Sample(string Name, Color Colour, string Picture, params string[] Titles)
    {
        public string Key => Prefix + Name.ToLowerInvariant();
    }

    // 絵は 64×64 の座標。白の線で描く（Fill の要る物は "F" 付きの別の図形）
    private static readonly Sample Browser = new("Browser", Rgb(0x0E, 0x9F, 0xB5),
        "M32,16 A16,16 0 1,1 31.99,16 Z M32,16 C22,24 22,40 32,48 M32,16 C42,24 42,40 32,48 M16,32 L48,32",
        "Recipes", "Travel plans", "News");
    private static readonly Sample Mail = new("Mail", Rgb(0x25, 0x63, 0xEB), "M16,22 L48,22 L48,44 L16,44 Z M16,22 L32,35 L48,22", "Inbox");
    private static readonly Sample Files = new("Files", Rgb(0xD9, 0x9A, 0x06), "M14,22 L26,22 L30,26 L50,26 L50,46 L14,46 Z", "Documents", "Pictures");
    private static readonly Sample Chat = new("Chat", Rgb(0x7C, 0x3A, 0xED), "M18,16 L46,16 Q50,16 50,20 L50,36 Q50,40 46,40 L32,40 L22,48 L24,40 L18,40 Q14,40 14,36 L14,20 Q14,16 18,16 Z", "Team");
    private static readonly Sample Terminal = new("Terminal", Rgb(0x37, 0x41, 0x51), "M14,18 L50,18 L50,46 L14,46 Z M21,27 L28,32 L21,37 M31,39 L42,39", "Console");
    private static readonly Sample Video = new("Video", Rgb(0xDC, 0x26, 0x26), "M15,20 L49,20 L49,44 L15,44 Z M28,26 L38,32 L28,38 Z", "Player");
    private static readonly Sample Photos = new("Photos", Rgb(0xDB, 0x27, 0x77), "M14,18 L50,18 L50,46 L14,46 Z M17,43 L27,31 L34,38 L39,33 L47,43 M43,25 A3,3 0 1,1 42.99,25 Z", "Album");
    private static readonly Sample Music = new("Music", Rgb(0xEA, 0x58, 0x0C), "M28,44 L28,19 L47,15 L47,40 M28,44 A5,4 0 1,1 27.99,44 Z M47,40 A5,4 0 1,1 46.99,40 Z");
    private static readonly Sample Calendar = new("Calendar", Rgb(0x05, 0x96, 0x69), "M16,19 L48,19 L48,48 L16,48 Z M16,27 L48,27 M24,14 L24,22 M40,14 L40,22 M23,35 L27,35 M30,35 L34,35 M37,35 L41,35 M23,41 L27,41 M30,41 L34,41");
    private static readonly Sample Notes = new("Notes", Rgb(0xCA, 0x8A, 0x04), "M20,14 L44,14 L44,50 L20,50 Z M25,23 L39,23 M25,30 L39,30 M25,37 L34,37", "Ideas");
    private static readonly Sample Maps = new("Maps", Rgb(0x16, 0xA3, 0x4A), "M32,48 C24,38 20,32 20,26 A12,12 0 1,1 44,26 C44,32 40,38 32,48 Z M32,26 A3,3 0 1,1 31.99,26 Z");

    private static readonly Sample[] All = [Browser, Mail, Files, Chat, Terminal, Video, Photos, Music, Calendar, Notes, Maps];

    /// <summary>上（起動中）と下（登録）。下は1枠を空けて「+」も見せる。</summary>
    private static readonly Sample[] Top = [Browser, Mail, Files, Chat, Terminal, Video];
    private static readonly Sample[] Bottom = [Photos, Music, Calendar, Notes, Maps];

    private static readonly Dictionary<string, ImageSource> Icons = new(StringComparer.OrdinalIgnoreCase);

    internal static RingContent Content(AppSettings settings)
    {
        long handle = 1000;
        AppEntry Entry(Sample s, bool registered) => new(
            s.Key, s.Name,
            s.Titles.Select((title, i) => new AppWindowInfo(handle++, s.Key, s.Name, title, (int)handle)).ToArray(),
            registered ? new RegisteredApp(s.Key, s.Name, $@"C:\Demo\{s.Name}.exe") : null);

        var top = new AppEntry?[settings.TopMaxSlots];
        var running = new List<AppEntry>();
        for (int i = 0; i < Math.Min(top.Length, Top.Length); i++)
        {
            var entry = Entry(Top[i], registered: false);
            top[i] = entry;
            running.Add(entry);
        }
        var bottom = new AppEntry?[settings.ShownSlots];
        for (int i = 0; i < Math.Min(bottom.Length, Bottom.Length); i++) bottom[i] = Entry(Bottom[i], registered: true);
        return new RingContent(top, bottom, BottomLayout.For(settings), running);
    }

    /// <summary>見本のアプリのアイコン。見本でなければ null（本物のアイコンを借りる）。</summary>
    internal static ImageSource? IconFor(string key)
    {
        if (!key.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        if (Icons.TryGetValue(key, out var cached)) return cached;
        var sample = All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
        if (sample is null) return null;

        // 本物と同じくビットマップにする（未起動の灰色は RingArt.Grey がビットマップにだけ掛ける）
        int pixels = Tuning.IconPixels;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(pixels / 64.0, pixels / 64.0));
            dc.DrawRoundedRectangle(new SolidColorBrush(sample.Colour), null, new Rect(4, 4, 56, 56), 13, 13);
            var pen = new Pen(Brushes.White, 3.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, pen, Geometry.Parse(sample.Picture));
        }
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        image.Freeze();
        return Icons[key] = image;
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
}
