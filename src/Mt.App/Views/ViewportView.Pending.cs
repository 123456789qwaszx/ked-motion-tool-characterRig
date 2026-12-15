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

    internal ClipBlock? ActiveBlock => ContextEntry?.Block;
    private HistoryBinding<PendingSnapshot>? _pendingBinding;
    private PoseTarget? _pendingTarget;

    private readonly record struct PoseTarget(object Generation, object? Motion, object? Clip, object? Block, object? Actor, string Prefix);
    private PoseTarget? CurrentTarget()
    {
        if (_editor is not IGraphValueHistory editor) return null;
        object? Id(object? value) => value is null ? null : editor.Identity(value);
        var motion = ActiveBlock is { } block ? editor.FindMotion(block.Motion) : Motion;
        return new(editor.DocumentGeneration, Id(motion), Id(ShownClip), Id(ActiveBlock), Id(ContextActor ?? SelectedObject), Prefix);
    }

    // MMB로 든 트리는 화면에서 계속 바뀔 수 있으므로 노드 값만 남기고 매번 새로 조립한다.
    private readonly record struct HeldNode(string Key, string? Parent, RectNodeState State);
    private sealed record HeldPose(RectSpace Space, HeldNode[] Nodes)
    {
        public static HeldPose? Read(RectNodeTree? tree) => tree is null ? null :
            new(tree.RootSpace, tree.Keys.Select(k => new HeldNode(k, tree.GetParentKey(k), tree.GetState(k))).ToArray());

        public RectNodeTree Create()
        {
            var tree = new RectNodeTree(Space);
            foreach (var node in Nodes) tree.Add(node.Key, node.Parent, node.State);
            return tree;
        }
    }

    private sealed record PendingSnapshot(
        PoseTarget? Target,
        IReadOnlyDictionary<string, RectNodeState> Overrides,
        IReadOnlyDictionary<(string Node, ChannelKind Kind), IReadOnlyList<Axis>> Pending,
        HeldPose? Held,
        bool HoldScrub);

    private PendingSnapshot CapturePending()
        => new(
            CurrentTarget(),
            new Dictionary<string, RectNodeState>(_overrides),
            _pending.ToDictionary(p => p.Key, p => (IReadOnlyList<Axis>)p.Value.ToList()),
            HeldPose.Read(_held),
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

        _held = snapshot.Held?.Create();
        _pendingTarget = snapshot.Target;
        _holdScrub = snapshot.HoldScrub;
        PendingChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    private static bool SamePending(PendingSnapshot a, PendingSnapshot b)
    {
        if ((a.Held is null) != (b.Held is null)
            || (a.Held is not null && (!a.Held.Space.Equals(b.Held!.Space) || !a.Held.Nodes.AsSpan().SequenceEqual(b.Held.Nodes))) || a.HoldScrub != b.HoldScrub || a.Overrides.Count != b.Overrides.Count || a.Pending.Count != b.Pending.Count)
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

        if (before.Target != after.Target) return;
        _pendingTarget = after.Target;
        ((IGraphValueHistory)_editor).RecordState(_pendingBinding ??= new(RestorePending), before, after);
    }

    private void RestorePending(IGraphValueHistory editor, PendingSnapshot value)
    {
        if (ReferenceEquals(editor, _editor) && CurrentTarget() == value.Target) ApplyPending(value);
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

        _editor.KeyBatch(() => WithPendingHistory(operation));
    }
}
