using System;
using System.Collections.Generic;
using System.Windows;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>手を止めてから保存する欄。窓を離れる・閉じる前に、未保存の分を保存させる。</summary>
internal interface IPendingField
{
    void Commit();
}

/// <summary>
/// 設定の各ページに渡す物。
/// 保存は Apply だけ。「最新の設定に、変えた項目だけを重ねる」関数を渡す（開いた時点の設定を書き戻さない）。
/// </summary>
internal sealed class SettingsContext
{
    internal required Func<AppSettings> Current { get; init; }
    internal required DesktopWindows Desktop { get; init; }
    internal required ActivityLog Log { get; init; }

    /// <summary>
    /// 本体（SwitcherController.PeekRing）が計算した、今の仮想デスクトップの円の中身の写し（読むだけ）。
    /// 引数は上の最大数と、設定画面が読んだ窓の一覧。上の長さは本物の今の上の枠数。窓が無ければ null。位置の記憶は変えない。
    /// </summary>
    internal required Func<int, IReadOnlyList<AppWindowInfo>, RingContent?> PeekRing { get; init; }

    /// <summary>
    /// 円の絵で上の枠が絡むドラッグを本体に頼む（SwitcherController.MoveFromSettings）。引数は元・先・掴んだアプリの鍵。
    /// 上の位置の記憶は本体の物なので、設定画面は直接書かない。変えたら true。
    /// </summary>
    internal required Func<RingHit, RingHit, string, bool> MoveInRing { get; init; }

    /// <summary>成功しても失敗しても、全ページが今の設定で読み直される。</summary>
    internal required Func<Func<AppSettings, AppSettings>, bool> Apply { get; init; }

    internal required Action<string> ShowMessage { get; init; }

    /// <summary>true の間は、値の変化を保存しない（読み込み中）。</summary>
    internal required Func<bool> IsLoading { get; init; }

    /// <summary>起動中のアプリから1つ選ぶ小窓。取りやめなら null。</summary>
    internal required Func<RegisteredApp?> PickApp { get; init; }

    /// <summary>この範囲のホイールボタンは預からない（試す欄が生の押下を受け取る）。</summary>
    internal required Action<ScreenRect?> SetTestArea { get; init; }

    /// <summary>ページの中のドラッグが終わった。その間に後回しにした描き直しを、ここで行わせる。</summary>
    internal required Action DragEnded { get; init; }

    internal IconStore Icons { get; } = new();
    internal List<IPendingField> Numbers { get; } = [];

    internal void Flush()
    {
        foreach (var field in Numbers.ToArray()) field.Commit();
    }
}

/// <summary>設定の1ページ。言語を変えると作り直される。</summary>
internal abstract class SettingsPage(SettingsContext context)
{
    protected SettingsContext Context { get; } = context;

    internal abstract string Title { get; }

    /// <summary>1回だけ呼ばれる。</summary>
    internal abstract FrameworkElement Build();

    /// <summary>設定を画面へ入れる。保存しない。何度も呼ばれる。</summary>
    internal abstract void Load(AppSettings settings);

    internal virtual void Shown() { }

    internal virtual void Hidden() { }

    /// <summary>窓が前面に戻った（表示中のページだけ）。起動中のアプリなど、外で変わる物を読み直す。保存しない。</summary>
    internal virtual void Returned() { }

    /// <summary>ドラッグの途中（描き直すとやめてしまう）。true の間は外からの描き直しを後回しにする。</summary>
    internal virtual bool Busy => false;

    /// <summary>窓を閉じる・作り直す時。購読はここで外す。</summary>
    internal virtual void Closed() { }

    /// <summary>既定のブラウザで開く。開けなければ画面の上の知らせに出す。</summary>
    protected void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Context.ShowMessage(Strings.LinkFailed);
        }
    }
}
