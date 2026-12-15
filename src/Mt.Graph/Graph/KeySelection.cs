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
            var before = _keys.ToArray();
            edit();
            if (_keys.SetEquals(before)) return;
            RecordSelection(history, name, currentMotion, before, _keys.ToArray());
        });
    }

    // 이력에 드래그 미리보기나 편집 명령을 붙잡아 두지 않는다.
    private void RecordSelection(IGraphEditorWithHistory history, string name,
        Func<MotionAsset?> currentMotion, KeyRef[] before, KeyRef[] after)
    {
        void Restore(KeyRef[] keys)
        {
            // 이미 다른 문서나 모션을 보고 있다면 그쪽 선택은 건드리지 않는다.
            if (currentMotion() is not { } motion || !ReferenceEquals(motion, history.FindMotion(name))) return;
            Set(keys.Where(k => k.Resolve(motion) is not null));
        }

        history.RecordSelection(() => Restore(before), () => Restore(after));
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
