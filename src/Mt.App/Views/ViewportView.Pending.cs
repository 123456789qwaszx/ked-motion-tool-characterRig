using Ked.Presentation.Core;
using Mt.Authoring.Editing;
using Mt.Authoring.Model;
using Mt.Authoring.Graph;
using Mt.Authoring.Preview;

namespace Mt.App.Views;

public sealed partial class ViewportView
{
    /// <summary>키 없는 포즈를 버린다(시각이 바뀌거나 Esc·선택 변경·재생). 버린 것도 이력에 올라 Ctrl+Z로 돌아온다.</summary>
    public void DiscardPending()
    {
        CancelInteraction();
        if (HasPending) WithPendingHistory(ClearPending);
    }

    // 실제 키를 쓴 축만 임시 포즈에서 뺀다. MMB로 든 포즈는 한 벌이다.
    internal void AcceptTween(IReadOnlyList<CurveRef> written)
    {
        if (!HasPending || written.Count == 0) return;
        WithPendingHistory(() =>
        {
            _held = null;
            _holdScrub = false;
            foreach (var curve in written) RemovePendingAxis(curve);
            PendingChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        });
    }

    private void RemovePendingAxis(CurveRef curve)
    {
        var id = (curve.Node, curve.Kind);
        if (!_pending.TryGetValue(id, out var axes)) return;
        axes.Remove(curve.Axis);
        if (axes.Count == 0) _pending.Remove(id);
        if (!_pending.Keys.Any(p => p.Node == curve.Node)) _overrides.Remove(Prefix + curve.Node);
    }

    private void ClearPending()
    {
        if (_overrides.Count == 0 && _pending.Count == 0 && _held is null)
        {
            return;
        }

        _overrides.Clear();
        _pending.Clear();
        _held = null;
        _holdScrub = false;
        PendingChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    // ── 키 없는 포즈의 이력 ────────────────────────────────────────────
    //
    // 키 없는 포즈(_overrides·_pending·_held)는 문서 밖이라 스냅샷에 없다. 그래서 조작의 경계(드래그 끝·값 확정·S·Esc·스크럽·선택 변경·재생)마다
    // 앞뒤 상태를 재어 편집기 이력에 손(RecordExternal)으로 올린다 — 문서 조작과 한 줄에서 실제 순서대로 되돌아가고, S로 키한 것을 되돌리면
    // 키 확정 직전의 포즈로 돌아온다(키 칸에 손이 붙는다). 저장 파일·산출물에는 아무것도 안 들어간다. 복원 중의 반응은 편집기가 거른다.

    private sealed record PendingSnapshot(
        IReadOnlyDictionary<string, RectNodeState> Overrides,
        IReadOnlyDictionary<(string Node, ChannelKind Kind), IReadOnlyList<Axis>> Pending,
        RectNodeTree? Held,
        bool HoldScrub);

    private PendingSnapshot CapturePending()
        => new(
            new Dictionary<string, RectNodeState>(_overrides),
            _pending.ToDictionary(p => p.Key, p => (IReadOnlyList<Axis>)p.Value.ToList()),
            _held,
            _holdScrub);

    private void ApplyPending(PendingSnapshot snapshot)
    {
        _overrides.Clear();

        foreach ((string key, RectNodeState state) in snapshot.Overrides)
        {
            _overrides[key] = state;
        }

        _pending.Clear();

        foreach (((string Node, ChannelKind Kind) key, IReadOnlyList<Axis> axes) in snapshot.Pending)
        {
            _pending[key] = new HashSet<Axis>(axes);
        }

        _held = snapshot.Held;
        _holdScrub = snapshot.HoldScrub;
        PendingChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    private static bool SamePending(PendingSnapshot a, PendingSnapshot b)
    {
        if (!ReferenceEquals(a.Held, b.Held) || a.HoldScrub != b.HoldScrub || a.Overrides.Count != b.Overrides.Count || a.Pending.Count != b.Pending.Count)
        {
            return false;
        }

        foreach ((string key, RectNodeState state) in a.Overrides)
        {
            if (!b.Overrides.TryGetValue(key, out RectNodeState other) || !state.Equals(other))
            {
                return false;
            }
        }

        foreach (((string Node, ChannelKind Kind) key, IReadOnlyList<Axis> axes) in a.Pending)
        {
            if (!b.Pending.TryGetValue(key, out IReadOnlyList<Axis>? others) || !new HashSet<Axis>(axes).SetEquals(others))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>경계 시작 때의 상태와 지금을 견줘 달라졌으면 이력에 올린다. 묶음 안이면 그 칸에 붙는다.</summary>
    private void RecordPendingChange(PendingSnapshot before)
    {
        if (_editor is null)
        {
            return;
        }

        PendingSnapshot after = CapturePending();

        if (SamePending(before, after))
        {
            return;
        }

        var owner = _editor;
        var target = (_motionName, _clipName, _contextBlock, Prefix);
        void Restore(PendingSnapshot snapshot)
        {
            if (ReferenceEquals(owner, _editor) && target == (_motionName, _clipName, _contextBlock, Prefix))
                ApplyPending(snapshot);
        }

        owner.RecordExternal(() => Restore(before), () => Restore(after));
    }

    private void WithPendingHistory(Action operation)
    {
        PendingSnapshot before = CapturePending();
        try
        {
            operation();
            RecordPendingChange(before);
        }
        catch
        {
            ApplyPending(before);
            throw;
        }
    }

    /// <summary>조작 하나 = 되돌리기 한 칸: 문서 변화와 키 없는 포즈 변화를 같은 칸에.</summary>
    private void AsOneEdit(Action operation)
    {
        if (_editor is null)
        {
            operation();
            return;
        }

        _editor.Batch(MotionChangeKind.Keys, () => WithPendingHistory(operation));
    }
}
