using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// 設定窓の骨組み（左に3項目、右に中身）。各ページは Settings/ に1つずつ。
/// 保存ボタンは無く、変えた項目だけを最新の設定に重ねて、その場で save する。閉じるのは窓の × か Esc。
/// </summary>
internal sealed class SettingsWindow : Window
{
    private const double NavWidth = 188, ContentMaxWidth = 860;

    private readonly SettingsContext _context;
    private readonly Func<AppSettings, bool> _save;
    private SettingsPage[] _pages = [];
    private FrameworkElement[] _bodies = [];
    private SettingsUi.NavButton[] _nav = [];
    private TextBlock _message = null!;
    private Border _messageBar = null!;
    private int _page;
    private bool _loading, _pickerOpen, _closed;
    private bool _moving, _scheduled, _reload, _reread;

    /// <param name="peekRing">本体が計算した円の中身の写し（読むだけ。SettingsContext.PeekRing）。</param>
    /// <param name="moveInRing">円の絵で上の枠が絡むドラッグを本体に頼む（SettingsContext.MoveInRing）。</param>
    internal SettingsWindow(Func<AppSettings> current, DesktopWindows desktop, Func<int, IReadOnlyList<AppWindowInfo>, RingContent?> peekRing,
        Func<RingHit, RingHit, string, bool> moveInRing, Func<AppSettings, bool> save, ActivityLog log, Action<ScreenRect?> setTestArea)
    {
        _save = save;
        _context = new SettingsContext
        {
            Current = current,
            Desktop = desktop,
            PeekRing = peekRing,
            MoveInRing = (from, to, key) => MoveInRing(moveInRing, from, to, key),
            DragEnded = () => Later(reload: false, reread: false),
            Log = log,
            Apply = Apply,
            ShowMessage = ShowMessage,
            IsLoading = () => _loading,
            PickApp = PickApp,
            SetTestArea = setTestArea,
        };

        // 2026-12-09: 820 → 940。キーボードの行の最後に開き方のプルダウン（「秒長押しか2回押し」まで）が入り、820 では切れた（ユーザー指摘）
        Width = Math.Min(940, SystemParameters.WorkArea.Width - 20);
        // 2026-11-25: アプリ設定ページ（大きさ100%）がスクロールせずに収まる高さ（680 では少し足りなかった）
        Height = Math.Min(790, SystemParameters.WorkArea.Height - 20);
        MinWidth = 640;
        MinHeight = 420;
        FontSize = 13;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        StateChanged += (_, _) =>
        {
            if (_pages.Length == 0) return;
            if (WindowState == WindowState.Minimized) _pages[_page].Hidden();
            else _pages[_page].Shown();
        };
        Loaded += (_, _) => _pages[_page].Shown();
        // 前面に戻った時に、起動中のアプリを読み直す（他のアプリの起動・終了の後に戻った時も最新に）。
        // 初めて出る時は Loaded の Shown が読むので、読み込み後だけ
        Activated += (_, _) =>
        {
            if (IsLoaded) Later(reload: false, reread: true);
        };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            Native.HideCaption(handle);
            Native.SetDarkTitleBar(handle, SettingsUi.IsDark);
        };
        // Esc で閉じる。開いた一覧・絵の中のドラッグなど、部品が先に使った Esc では閉じない
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || e.Handled) return;
            e.Handled = true;
            Close();
        };

        Build();
    }

    /// <summary>
    /// 本体（円）で並び・登録が変わった（SwitcherController.ArrangementChanged）。表示を更新する（保存はしない）。
    /// 円の表示処理の中から呼ばれうるので、ここでは描かずに手が空いてから（Later）。
    /// 設定画面自身の絵のドラッグ（MoveInRing）から出た合図は、その場で読み直すので受け流す。
    /// </summary>
    internal void Rearranged()
    {
        if (_moving) return;
        Later(reload: true, reread: false);
    }

    /// <summary>
    /// 描き直しを手が空いてからに回す（何度来ても1回にまとめる）。
    /// reload: 設定を全ページへ読み直す（Load。数の欄の入力途中の値は各欄が残す）。reread: 表示中のページが外の物（窓の一覧）を読み直す。
    /// ページがドラッグの途中なら、終わった合図（SettingsContext.DragEnded）まで待つ。
    /// </summary>
    private void Later(bool reload, bool reread)
    {
        _reload |= reload;
        _reread |= reread;
        if (_scheduled || _closed || !(_reload || _reread)) return;
        _scheduled = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, RunLater);
    }

    private void RunLater()
    {
        _scheduled = false;
        if (_closed || _pages.Length == 0 || _pages.Any(p => p.Busy)) return; // 印は残す（ドラッグの終わりにもう一度）
        var (reload, reread) = (_reload, _reread);
        _reload = _reread = false;
        if (reload) LoadAll();
        if (reread && WindowState != WindowState.Minimized) _pages[_page].Returned();
    }

    /// <summary>
    /// 円の絵でのドラッグを本体に頼む。その間に本体から来る合図は受け流し、設定が変わっていればここで全ページを読み直す
    /// （頼んだページが続けて窓を読み直して描くので、後回しの描き直しを重ねない）。
    /// </summary>
    private bool MoveInRing(Func<RingHit, RingHit, string, bool> move, RingHit from, RingHit to, string key)
    {
        var before = _context.Current();
        bool moved;
        _moving = true;
        try { moved = move(from, to, key); }
        finally { _moving = false; }
        if (!ReferenceEquals(before, _context.Current())) LoadAll();
        return moved;
    }

    internal void GoTo(int index)
    {
        if (index < 0 || index >= _pages.Length) return;
        bool changed = index != _page;
        if (changed)
        {
            _context.Flush();
            _pages[_page].Hidden();
            _bodies[_page].Visibility = Visibility.Collapsed;
            _page = index;
        }
        _bodies[_page].Visibility = Visibility.Visible;
        for (int i = 0; i < _nav.Length; i++) _nav[i].Chosen = i == _page;
        if (changed && IsLoaded) _pages[_page].Shown();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _context.Flush();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        foreach (var page in _pages)
        {
            page.Hidden();
            page.Closed();
        }
        _context.SetTestArea(null);
        base.OnClosed(e);
    }

    /// <summary>部品を作り直して文言・色を今の言語・テーマにする。開いているページ・窓の位置と大きさは残す。</summary>
    private void Rebuild()
    {
        if (_closed) return;
        _context.Flush();
        foreach (var page in _pages)
        {
            page.Hidden();
            page.Closed();
        }
        Build();
        Native.SetDarkTitleBar(new WindowInteropHelper(this).Handle, SettingsUi.IsDark);
        _pages[_page].Shown();
    }

    private void Build()
    {
        Title = Strings.SettingsTitle;
        // 色はテーマから。部品を作る前に決め、標準部品（ドロップダウン等）の見た目も窓の資源として差し替える
        SettingsUi.Use(_context.Current().Theme);
        Resources = SettingsUi.Styles();
        Background = SettingsUi.Back;
        Foreground = SettingsUi.Text;
        _context.Numbers.Clear();
        // 2026-11-25 ユーザー承認: アプリ設定／全般／ヘルプの3つ
        _pages = [new AppPage(_context), new GeneralPage(_context), new HelpPage(_context)];
        string[] ids = ["app", "general", "help"];
        string[] glyphs = [SettingsUi.GlyphApps, SettingsUi.GlyphSetting, SettingsUi.GlyphHelp];

        var side = new StackPanel { Margin = new Thickness(10, 16, 10, 10) };
        side.Children.Add(SettingsUi.Brand(Strings.ProductName, Strings.BrandVersion(Updates.Version)));
        _nav = _pages.Select((page, i) =>
        {
            var button = new SettingsUi.NavButton(glyphs[i], page.Title, "nav-" + ids[i], () => GoTo(i));
            side.Children.Add(button);
            return button;
        }).ToArray();

        _message = new TextBlock { Foreground = SettingsUi.Error, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(_message, "message");
        AutomationProperties.SetLiveSetting(_message, AutomationLiveSetting.Polite);
        _messageBar = new Border
        {
            Child = _message, Background = SettingsUi.ErrorBack, CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(28, 14, 28, 0),
            MaxWidth = ContentMaxWidth - 56, HorizontalAlignment = HorizontalAlignment.Stretch,
            Visibility = Visibility.Collapsed,
        };

        var stack = new Grid();
        _bodies = _pages.Select((page, i) =>
        {
            var inner = new StackPanel { Margin = new Thickness(28, 20, 28, 24), MaxWidth = ContentMaxWidth };
            inner.Children.Add(SettingsUi.Heading(page.Title));
            _loading = true;
            try { inner.Children.Add(page.Build()); }
            finally { _loading = false; }
            // スクロールバーの幅はいつも取っておく（出る・消えるで中身の幅が変わると、アプリ設定の表が横に動き、
            // 円の大きさとスクロールの有無が互いを変え合う。2026-11-26 ユーザー報告）。要らない時はつまみを描かない（SettingsUi の ScrollBar）
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Visible, Content = inner, Visibility = Visibility.Collapsed,
            };
            AutomationProperties.SetAutomationId(scroll, "page-" + ids[i]);
            stack.Children.Add(scroll);
            return (FrameworkElement)scroll;
        }).ToArray();

        var right = new DockPanel();
        DockPanel.SetDock(_messageBar, Dock.Top);
        right.Children.Add(_messageBar);
        right.Children.Add(stack);

        var left = new Border { Child = side, Width = NavWidth };
        var root = new DockPanel { Background = SettingsUi.Back };
        DockPanel.SetDock(left, Dock.Left);
        root.Children.Add(left);
        root.Children.Add(right);
        Content = root;

        LoadAll();
        GoTo(_page);
    }

    /// <summary>操作の結果の知らせ（保存の失敗・満杯など）。空なら隠す。</summary>
    private void ShowMessage(string text)
    {
        _message.Text = text;
        _messageBar.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LoadAll()
    {
        if (_closed) return;
        bool before = _loading;
        _loading = true;
        try
        {
            var now = _context.Current();
            foreach (var page in _pages) page.Load(now);
        }
        finally { _loading = before; }
    }

    /// <summary>最新の設定に、変えた項目だけを重ねて保存する。</summary>
    private bool Apply(Func<AppSettings, AppSettings> change)
    {
        if (_loading) return false;
        var (language, theme) = (_context.Current().Language, _context.Current().Theme);
        bool saved = _save(change(_context.Current()));
        ShowMessage(saved ? "" : Strings.SaveFailed);
        LoadAll();
        // 選択の知らせの中で、自分の部品を差し替えない
        if (saved && (language != _context.Current().Language || theme != _context.Current().Theme)) Dispatcher.BeginInvoke(Rebuild);
        return saved;
    }

    private RegisteredApp? PickApp()
    {
        if (_pickerOpen) return null;
        _pickerOpen = true;
        try { return AppPicker.Pick(this, _context.Desktop); }
        finally { _pickerOpen = false; }
    }
}
