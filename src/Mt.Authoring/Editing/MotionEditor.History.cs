using System.Runtime.CompilerServices;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    // 문서 변경이 없는 칸은 미확정 포즈만 바꾼다. 저장 상태는 그대로다.
    private abstract record ExternalEdit(bool SelectionOnly)
    {
        public abstract void Apply(MotionEditor editor, bool undo);
    }

    private sealed record CallbackEdit(Action Undo, Action Redo, bool Selection = false) : ExternalEdit(Selection)
    {
        public override void Apply(MotionEditor editor, bool undo) => (undo ? Undo : Redo)();
    }

    private sealed record ValueEdit<T>(object Address, T Before, T After, bool Selection) : ExternalEdit(Selection)
    {
        public override void Apply(MotionEditor editor, bool undo)
        {
            if (editor._bindings.TryGetValue(Address, out var weak) && weak.TryGetTarget(out var target))
                ((HistoryBinding<T>)target).Restore(editor, undo ? Before : After);
        }
    }

    // 주소의 수명은 뷰 또는 해당 이력 칸까지다. 닫힌 뷰를 편집기가 붙들지 않는다.
    private readonly ConditionalWeakTable<object, WeakReference<object>> _bindings = new();
    public object DocumentGeneration { get; private set; } = new();
    object IGraphValueHistory.Identity(object asset) => TokenOf(asset);

    void IGraphValueHistory.RecordState<T>(HistoryBinding<T> binding, T before, T after, bool selectionOnly)
    {
        if (IsRestoring) return;
        _bindings.GetValue(binding.Address, _ => new WeakReference<object>(binding));
        var side = new ValueEdit<T>(binding.Address, before, after, selectionOnly);
        if (_edit is not null) _edit.Sides.Add(side);
        else if (!selectionOnly) RecordCommit(null, [side]);
    }

    private sealed record HistoryEntry(HistoryChange? Change, long Expected, long State, IReadOnlyList<ExternalEdit> Sides);

    // 가장 바깥 작업이 복원 범위를 결정한다. 첫 쓰기 이후에 범위를 넓힐 수 없다.
    private enum EditScope { Keys, Assets, Document }

    private sealed class Edit(MotionEditor editor, MotionChangeKind kind, EditScope scope, bool gesture)
    {
        public MotionChangeKind Kind { get; } = kind;
        public EditScope Scope { get; } = scope;
        public Snapshot? Before { get; } = scope == EditScope.Document ? editor.Capture() : null;
        public KeyEdit? Keys { get; } = scope == EditScope.Keys ? new KeyEdit() : null;
        public AssetEdit? Assets { get; } = scope == EditScope.Assets ? new AssetEdit(editor) : null;
        public bool Failed { get; set; }
        public bool Gesture { get; } = gesture;
        public bool Previewed { get; set; }
        public List<ExternalEdit> Sides { get; } = new();
    }

    private readonly List<HistoryEntry> _undo = new();
    private readonly List<HistoryEntry> _redo = new();
    private Edit? _edit;
    private long _nextState;
    // 현재 이력 위치의 확정본. Undo/Redo가 반대쪽 스택에 넣을 때 같은 문서를 다시 직렬화하지 않는다.
    // 새 편집은 항상 실제 문서에서 시작한다. 파일을 읽으며 정규화한 내용도 그대로 보존한다.
    private Snapshot? _committed;

    /// <summary>저장 위치를 비교하는 문서 상태 번호. Revision과 달리 Undo/Redo로 돌아오며 분기하면 새 번호를 받는다.</summary>
    public long StateId { get; private set; }
    public bool IsRestoring { get; private set; }
    internal bool IsEditing => _edit is not null;
    public bool InGesture => _edit is { Gesture: true };
    public bool HasGestureChanges => _edit is { Gesture: true, Previewed: true };

    public void Undo() => Replay(_undo, _redo, undo: true);
    public void Redo() => Replay(_redo, _undo, undo: false);

    private void Replay(List<HistoryEntry> source, List<HistoryEntry> destination, bool undo)
    {
        EnsureBoundary();
        EndGesture();
        if (source.Count == 0) return;

        HistoryEntry entry = source[^1];
        if (StateId != entry.Expected) throw new InvalidOperationException("현재 문서와 이력 위치가 다릅니다.");
        MotionDocument previous = Document;
        IsRestoring = true;
        try
        {
            HistoryChange? inverse = entry.Change?.Apply(this);

            // 문서와 포즈가 모두 복원된 뒤에만 이력의 위치를 바꾼다.
            int applied = 0;
            try
            {
                for (; applied < entry.Sides.Count; applied++)
                {
                    entry.Sides[undo ? entry.Sides.Count - 1 - applied : applied].Apply(this, undo);
                }
            }
            catch
            {
                if (entry.Change is Snapshot) Document = previous;
                else inverse?.Apply(this);
                while (applied > 0)
                {
                    entry.Sides[undo ? entry.Sides.Count - applied : applied - 1].Apply(this, !undo);
                    applied--;
                }
                throw;
            }

            source.RemoveAt(source.Count - 1);
            destination.Add(entry with { Change = inverse, Expected = entry.State, State = StateId });
            if (entry.Change is not null)
            {
                _committed = entry.Change as Snapshot;
                StateId = entry.State;
                Revision++;
                Notify(MotionChangeKind.Structure, inverse);
            }
        }
        finally { IsRestoring = false; }
    }

    private void EnsureBoundary()
    {
        if (IsRestoring || _edit is { Gesture: false })
            throw new InvalidOperationException("묶음 편집이나 복원 도중에는 이력을 이동하거나 문서를 바꿀 수 없습니다.");
    }

    public void Replace(MotionDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        EnsureBoundary();
        CancelGesture();
        document.EnsureDefaultScene();
        Document = document;
        _committed = null;
        DocumentGeneration = new();
        _bindings.Clear();
        _tokens.Clear();
        _undo.Clear();
        _redo.Clear();
        StateId = ++_nextState;
        Revision++;
        Notify(MotionChangeKind.Structure);
    }

    /// <summary>문서 밖의 포즈도 현재 편집 한 칸에 묶는다. 복원 중 발생한 반응은 기록하지 않는다.</summary>
    public void RecordExternal(Action undo, Action redo)
    {
        ArgumentNullException.ThrowIfNull(undo);
        ArgumentNullException.ThrowIfNull(redo);
        if (IsRestoring) return;

        var side = new CallbackEdit(undo, redo);
        if (_edit is not null) _edit.Sides.Add(side);
        else RecordCommit(null, new[] { side });
    }

    void IGraphEditorWithHistory.RecordSelection(Action undo, Action redo)
    {
        // 같은 값을 제자리에 붙여넣고 선택만 바뀌었다면 다시 실행 분기를 보존한다.
        if (!IsRestoring && _edit is { } edit)
            edit.Sides.Add(new CallbackEdit(undo, redo, Selection: true));
    }

    // 이전 문서 복원과 비교하는 검사 전용. 앱과 CLI는 이 경로를 호출할 수 없다.
    internal void SnapshotBatch(MotionChangeKind kind, Action change) => RunBatch(kind, change, EditScope.Document);

    /// <summary>편집기 명령으로만 이루어진 자산·설정·키 변경을 한 조작으로 묶는다.</summary>
    public void AssetBatch(MotionChangeKind kind, Action change) => RunBatch(kind, change, EditScope.Assets);

    /// <summary>키 명령과 첫 키의 재생 기준, 선택·포즈만 묶는다. 구조 변경도 필요하면 AssetBatch를 쓴다.</summary>
    public void KeyBatch(Action change, MotionChangeKind kind = MotionChangeKind.Keys)
        => RunBatch(kind, change, EditScope.Keys);

    private void RunBatch(MotionChangeKind kind, Action change, EditScope scope)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (_edit is { } edit)
        {
            try
            {
                if (scope > edit.Scope)
                    throw new InvalidOperationException("조작 도중에는 복원 범위를 넓힐 수 없습니다.");
                change();
            }
            catch
            {
                // 화면에서 안쪽 오류를 처리해도 앞서 바꾼 채널만 확정하지 않는다.
                if (edit.Scope != EditScope.Document) edit.Failed = true;
                throw;
            }
            return;
        }

        Begin(kind, gesture: false, scope);
        try { change(); }
        catch
        {
            Rollback();
            throw;
        }
        Commit();
    }

    private void Begin(MotionChangeKind kind, bool gesture, EditScope scope)
    {
        if (_edit is not null || IsRestoring)
            throw new InvalidOperationException("편집 중에 다른 조작을 시작할 수 없습니다.");

        _edit = new Edit(this, kind, scope, gesture);
    }

    public void BeginKeyGesture() => Begin(MotionChangeKind.Keys, gesture: true, EditScope.Keys);

    public void BeginGesture(MotionChangeKind kind) => Begin(kind, gesture: true, EditScope.Assets);

    internal void BeginSnapshotGesture(MotionChangeKind kind) => Begin(kind, gesture: true, EditScope.Document);

    /// <summary>드래그 중의 화면만 갱신한다. 이력과 Revision은 놓을 때 한 번 바뀐다.</summary>
    public void GestureChanged()
    {
        if (_edit is not { Gesture: true } edit) return;
        if (edit.Keys is { } keys) keys.Normalize();
        else if (edit.Before is not null) StepAlwaysSteppedChannels();
        edit.Previewed = true;
        Notify(edit.Kind);
    }

    public void EndGesture()
    {
        if (InGesture) Commit();
    }

    public void CancelGesture()
    {
        if (InGesture) Rollback();
    }

    private void Rollback()
    {
        Edit edit = _edit!;
        _edit = null;
        IsRestoring = true;
        try
        {
            if (edit.Keys is { } keys) keys.Rollback();
            else if (edit.Assets is { } assets) assets.Rollback();
            else Restore(edit.Before!);
            _committed = null;
            for (int i = edit.Sides.Count - 1; i >= 0; i--) edit.Sides[i].Apply(this, true);
            Notify(MotionChangeKind.Structure);
        }
        finally { IsRestoring = false; }
    }

    private void Commit()
    {
        Edit edit = _edit!;
        HistoryChange? inverse;
        try
        {
            if (edit.Failed) throw new InvalidOperationException("실패한 편집은 확정할 수 없습니다.");
            if (edit.Before is { } snapshot) inverse = FinishSnapshot(snapshot);
            else
            {
                inverse = edit.Keys is { } keys ? keys.Finish(this) : edit.Assets!.Finish();
                if (inverse is not null) _committed = null;
            }
        }
        catch
        {
            Rollback();
            throw;
        }

        _edit = null;
        if (inverse is not null || edit.Sides.Exists(s => !s.SelectionOnly))
            RecordCommit(inverse, edit.Sides);
        if (inverse is not null || edit.Previewed) Notify(edit.Kind, inverse);
    }

    private Snapshot? FinishSnapshot(Snapshot before)
    {
        StepAlwaysSteppedChannels();
        var after = Capture();
        bool changed = !after.Bytes.AsSpan().SequenceEqual(before.Bytes);
        // 내용이 같은 사본으로 교체한 경우에도 이전 이력에서 참조하는 자산 번호를 유지한다.
        if (!changed && !after.Tokens.AsSpan().SequenceEqual(before.Tokens))
            BindTokens(Document, before.Tokens);
        _committed = changed ? after : before;
        return changed ? before : null;
    }

    private void RecordCommit(HistoryChange? inverse, IReadOnlyList<ExternalEdit> sides)
    {
        long previous = StateId;
        if (inverse is not null)
        {
            StateId = ++_nextState;
            Revision++;
        }
        _undo.Add(new HistoryEntry(inverse, StateId, previous, sides));
        if (_undo.Count > MaxHistory) _undo.RemoveAt(0);
        _redo.Clear();
    }

    private void Notify(MotionChangeKind kind, HistoryChange? change = null)
    {
        var args = Invalidate(kind, change);
        Changed?.Invoke(this, args);
        _graphChanged?.Invoke(this, args);
    }
}
