using System;
using System.Collections.Generic;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>直近の動き。メモリーの中だけ（ファイルには書かない）。動作状況の窓と設定画面が同じ物を見る。</summary>
internal sealed class ActivityLog
{
    private readonly Queue<string> _lines = new();

    internal event Action? Changed;

    internal string Text => string.Join(Environment.NewLine, _lines);

    internal void Add(string line)
    {
        _lines.Enqueue($"{DateTime.Now:HH:mm:ss} {line}");
        while (_lines.Count > Tuning.KeptLogLines) _lines.Dequeue();
        Changed?.Invoke();
    }
}
