using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// 行の右に置く数の欄「− 値 ＋」。保存する値は整数のまま、表示は divisor で割って format で書く（ミリ秒を秒で見せる等）。
/// 単位は欄の右か、欄の中（「100%」）。左に小さな絵を付けて、名前の代わりにできる（SetIcon）。
/// ＋－は刻みずつ動かし、手を止めたら保存する。直接入力は入力途中を保存せず、Enter か欄を離れた時に保存する。
/// 刻みに合わない保存値（0.38 など）もそのまま表示する。
/// </summary>
internal sealed class StepField : StackPanel, IPendingField
{
    private readonly SettingsContext _context;
    private readonly int _min, _max, _step;
    private readonly double _divisor;
    private readonly string _format, _unitInBox;
    private readonly Func<AppSettings, int> _get;
    private readonly Func<AppSettings, int, AppSettings> _with;
    private readonly Button _less, _more;
    private readonly TextBox _box;
    private readonly DispatcherTimer _timer;
    private int _value;
    private bool _dirty, _syncing;

    /// <summary>まだ保存していない値も含めて、表示している値が変わった（見本の描き直し用）。</summary>
    internal event Action<int>? Preview;

    /// <summary>表示している値（保存前を含む）。見本の描き直しはこれを読む。</summary>
    internal int Value => _value;

    /// <param name="divisor">表示する時に割る数（ミリ秒を秒で見せるなら 1000）。保存する値は変わらない。</param>
    /// <param name="unit">値の右に出す単位（無ければ空）。</param>
    /// <param name="unitInBox">単位を欄の外でなく、数の後ろに付けて欄の中に出す（「100%」）。</param>
    internal StepField(SettingsContext context, string id, int min, int max, int step, double divisor, string unit,
        Func<AppSettings, int> get, Func<AppSettings, int, AppSettings> with, bool unitInBox = false)
    {
        (_context, _min, _max, _step, _divisor, _get, _with) = (context, min, max, step, divisor, get, with);
        _format = divisor == 1 ? "0" : "0.00";
        _unitInBox = unitInBox ? unit : "";
        _value = min;
        context.Numbers.Add(this);
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;

        _less = Small("−", id + "Less", Strings.HoldLess, () => Nudge(-_step));
        _more = Small("+", id + "More", Strings.HoldMore, () => Nudge(_step));
        _box = new TextBox
        {
            Width = divisor == 1 && !unitInBox ? 40 : 52, MinHeight = 28, Margin = new Thickness(4, 0, 4, 0), BorderBrush = SettingsUi.Line,
            TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(_box, id + "Box");
        Children.Add(_less);
        Children.Add(_box);
        Children.Add(_more);
        if (unit.Length > 0 && !unitInBox)
            Children.Add(new TextBlock { Text = unit, Foreground = SettingsUi.Sub, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Tuning.SettingsApplyDelayMilliseconds) };
        _timer.Tick += (_, _) => Commit();
        _box.TextChanged += (_, _) =>
        {
            if (_syncing || context.IsLoading()) return;
            _dirty = true;
            _timer.Stop(); // 入力の途中（「0.」など）は保存しない
        };
        _box.LostFocus += (_, _) => Commit();
        _box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            Commit();
            e.Handled = true;
        };
    }

    /// <summary>行の名前を、数の欄の読み上げ名にもする。</summary>
    internal void SetSpokenName(string name) => AutomationProperties.SetName(_box, name);

    /// <summary>左に小さな絵を付ける。名前は吹き出しと読み上げ名にする（絵だけでは何の数か分からないため）。</summary>
    internal void SetIcon(FrameworkElement icon, string name)
    {
        icon.Margin = new Thickness(0, 0, 4, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        Children.Insert(0, icon);
        ToolTip = name;
        SetSpokenName(name);
    }

    /// <summary>詰めた行用に、ボタンと欄を細くする。</summary>
    internal void Compact(double boxWidth)
    {
        _less.Width = _more.Width = 24;
        _less.MinHeight = _more.MinHeight = _box.MinHeight = 26;
        _box.Width = boxWidth;
        _box.Margin = new Thickness(2, 0, 2, 0);
    }

    private static Button Small(string text, string id, string name, Action click)
    {
        var button = SettingsUi.Button(text, id, click);
        button.MinHeight = 28;
        button.Width = 28;
        button.Padding = new Thickness(0);
        AutomationProperties.SetName(button, name);
        return button;
    }

    internal void Load(AppSettings settings)
    {
        if (_dirty) return;
        Show(Math.Clamp(_get(settings), _min, _max));
    }

    public void Commit()
    {
        _timer.Stop();
        if (!_dirty) return;
        _dirty = false;
        int value = Parse() is { } typed ? Math.Clamp(typed, _min, _max) : _value;
        Show(value);
        if (_get(_context.Current()) != value) _context.Apply(s => _with(s, value));
    }

    private void Nudge(int delta)
    {
        if (_context.IsLoading()) return;
        int value = Math.Clamp((Parse() ?? _value) + delta, _min, _max);
        Show(value);
        _dirty = true;
        _timer.Stop();
        _timer.Start();
    }

    private void Show(int value)
    {
        bool changed = value != _value;
        _value = value;
        bool before = _syncing;
        _syncing = true;
        try { _box.Text = (value / _divisor).ToString(_format, CultureInfo.InvariantCulture) + _unitInBox; }
        finally { _syncing = before; }
        _less.IsEnabled = value > _min;
        _more.IsEnabled = value < _max;
        if (changed) Preview?.Invoke(value);
    }

    private int? Parse() =>
        double.TryParse(Typed().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var shown)
        && double.IsFinite(shown) && Math.Abs(shown * _divisor) < 1e7
            ? (int)Math.Round(shown * _divisor)
            : null;

    /// <summary>欄の文字から、欄の中の単位（全角も）を除いた物。</summary>
    private string Typed()
    {
        string text = _box.Text.Trim();
        if (_unitInBox.Length == 0) return text;
        return text.Replace(_unitInBox, "", StringComparison.Ordinal).Replace("％", "", StringComparison.Ordinal).Trim();
    }
}
