using Mt.Authoring.Model;

namespace Mt.Authoring.Graph;

/// <summary>
/// 선택된 키들 — 그래프와 도프시트가 **같은 객체**를 든다(한 모델, 두 뷰). 바뀌면 <see cref="Changed"/> 한 번.
/// 여러 키를 한 번에 넣을 때는 <see cref="Set"/>·<see cref="AddRange"/>를 써서 이벤트가 키마다 나가지 않게 한다.
/// </summary>
public sealed class KeySelection : IReadOnlyCollection<KeyRef>
{
    private readonly HashSet<KeyRef> _keys = new();

    public event EventHandler? Changed;

    public int Count => _keys.Count;

    public bool Contains(KeyRef key) => _keys.Contains(key);

    public IEnumerator<KeyRef> GetEnumerator() => _keys.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Add(KeyRef key)
    {
        if (!_keys.Add(key))
        {
            return false;
        }

        Raise();
        return true;
    }

    public bool Remove(KeyRef key)
    {
        if (!_keys.Remove(key))
        {
            return false;
        }

        Raise();
        return true;
    }

    /// <summary>있으면 빼고 없으면 넣는다(Shift+클릭). 넣었으면 true.</summary>
    public bool Toggle(KeyRef key)
    {
        bool added = !_keys.Remove(key) && _keys.Add(key);
        Raise();
        return added;
    }

    public void Clear()
    {
        if (_keys.Count == 0)
        {
            return;
        }

        _keys.Clear();
        Raise();
    }

    /// <summary>통째로 바꾼다. 같은 집합이면 조용하다.</summary>
    public void Set(IEnumerable<KeyRef> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var next = new HashSet<KeyRef>(keys);

        if (next.SetEquals(_keys))
        {
            return;
        }

        _keys.Clear();
        _keys.UnionWith(next);
        Raise();
    }

    /// <summary>붙여넣기와 변환 결과를 편집이 확정되기 전에 선택한다.</summary>
    public void EditAndSelect(IGraphEditor editor, string name, Func<MotionAsset?> currentMotion, Func<List<KeyRef>> edit)
        => EditWithSelection(editor, name, currentMotion, () => Set(edit()));

    /// <summary>키 편집과 결과 선택을 함께 확정한다. 인덱스는 그때의 문서 스냅샷에서만 유효하다.</summary>
    public void EditWithSelection(IGraphEditor editor, string name, Func<MotionAsset?> currentMotion, Action edit)
    {
        if (editor is not IGraphEditorWithHistory history)
        {
            edit();
            return;
        }

        editor.Batch(() =>
        {
            if (editor is IGraphValueHistory values)
            {
                _currentMotion = currentMotion;
                if (currentMotion() is not { } motion || !ReferenceEquals(motion, editor.FindMotion(name))) return;
                var before = Capture(values, motion);
                try { edit(); }
                catch
                {
                    Set(before.Keys.Select(key => key.Ref));
                    throw;
                }
                var after = Capture(values, motion);
                if (before.Keys.Length != 0 || after.Keys.Length != 0)
                    values.RecordState(_binding ??= new(Restore), before, after, selectionOnly: true);
                return;
            }

            var original = _keys.ToArray();
            edit();
            if (!_keys.SetEquals(original)) RecordLegacy(history, name, currentMotion, original, _keys.ToArray());
        });
    }

    // 현재 화면에서만 공급한다. 이력 값에 화면, 모델, 조회 함수를 담지 않는다.
    public Func<object?>? CurrentBlock { get; set; }
    public Func<CurveRef, bool>? CanRestore { get; set; }
    private Func<MotionAsset?>? _currentMotion;
    private HistoryBinding<SelectionState>? _binding;
    private readonly record struct SelectedKey(KeyRef Ref, float Time);
    private sealed record SelectionState(object Generation, object Motion, object? Block, SelectedKey[] Keys);

    private object? BlockId(IGraphValueHistory editor) => CurrentBlock?.Invoke() is { } block ? editor.Identity(block) : null;

    private SelectionState Capture(IGraphValueHistory editor, MotionAsset motion)
    {
        var keys = new List<SelectedKey>(Count);
        foreach (var key in _keys)
            if (key.Resolve(motion) is { } asset) keys.Add(new(key, asset.T));
        return new(editor.DocumentGeneration, editor.Identity(motion), BlockId(editor), keys.ToArray());
    }

    private void Restore(IGraphValueHistory editor, SelectionState state)
    {
        if (editor.DocumentGeneration != state.Generation || _currentMotion?.Invoke() is not { } motion ||
            editor.Identity(motion) != state.Motion || BlockId(editor) != state.Block) return;

        var seen = new HashSet<(string, ChannelKind)>();
        var ambiguous = new HashSet<(string, ChannelKind)>();
        foreach (var channel in motion.Channels)
            if (!seen.Add((channel.Node, channel.Kind))) ambiguous.Add((channel.Node, channel.Kind));

        Set(state.Keys.Where(k => !ambiguous.Contains((k.Ref.Curve.Node, k.Ref.Curve.Kind)) && CanRestore?.Invoke(k.Ref.Curve) != false &&
            k.Ref.Resolve(motion)?.T == k.Time).Select(k => k.Ref));
    }

    /// <summary>삭제한 키는 선택에서 빼고 나머지는 삭제 전 시각으로 다시 찾는다.</summary>
    public void Delete(IGraphEditor editor, string name, Func<MotionAsset?> currentMotion, IReadOnlyList<KeyRef> keys)
    {
        if (keys.Count == 0 || currentMotion() is not { } motion) return;
        var remaining = _keys.Except(keys).Where(k => k.Resolve(motion) is not null)
            .Select(k => (k.Curve, k.Resolve(motion)!.T)).ToArray();
        EditWithSelection(editor, name, currentMotion, () =>
        {
            editor.RemoveKeys(name, keys);
            SetByTime(currentMotion(), remaining);
        });
    }

    private void RecordLegacy(IGraphEditorWithHistory history, string name,
        Func<MotionAsset?> currentMotion, KeyRef[] before, KeyRef[] after)
    {
        void Apply(KeyRef[] keys)
        {
            if (currentMotion() is not { } motion || !ReferenceEquals(motion, history.FindMotion(name))) return;
            Set(keys.Where(k => k.Resolve(motion) is not null));
        }

        history.RecordSelection(() => Apply(before), () => Apply(after));
    }

    /// <summary>편집으로 인덱스가 바뀐 키를 새 시각으로 한 번에 다시 선택한다.</summary>
    public void SetByTime(MotionAsset? motion, IEnumerable<(CurveRef Curve, float T)> targets)
    {
        if (motion is null)
        {
            Clear();
            return;
        }

        IEnumerable<KeyRef> Resolve()
        {
            foreach (var (curve, time) in targets)
            {
                if (curve.Resolve(motion) is not { } component) continue;
                int index = KeyOps.IndexAt(component.Keys, time);
                if (index >= 0) yield return new KeyRef(curve, index);
            }
        }

        Set(Resolve());
    }

    public void AddRange(IEnumerable<KeyRef> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        int before = _keys.Count;
        _keys.UnionWith(keys);

        if (_keys.Count != before)
        {
            Raise();
        }
    }

    public int RemoveWhere(Predicate<KeyRef> predicate)
    {
        int removed = _keys.RemoveWhere(predicate);

        if (removed > 0)
        {
            Raise();
        }

        return removed;
    }

    /// <summary>문서가 바뀐 뒤 더는 없는 키를 턴다(자리가 밀렸거나 지워졌다).</summary>
    public int Prune(MotionAsset? motion)
        => RemoveWhere(k => motion is null || k.Resolve(motion) is null);

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);
}
