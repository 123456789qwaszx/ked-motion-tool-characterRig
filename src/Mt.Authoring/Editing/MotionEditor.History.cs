using Mt.Authoring.Model;
using Mt.Authoring.Serialization;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    // 스냅샷이 없는 칸은 키 없는 포즈만 바꾼다. 문서의 저장 상태도 그대로다.
    private sealed record ExternalEdit(Action Undo, Action Redo);
    private sealed record HistoryEntry(byte[]? Snapshot, long State, IReadOnlyList<ExternalEdit> Sides);

    private sealed class Edit(MotionChangeKind kind, byte[] before, bool gesture)
    {
        public MotionChangeKind Kind { get; } = kind;
        public byte[] Before { get; } = before;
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
    private byte[]? _committed;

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
        MotionDocument previous = Document;
        byte[]? inverse = entry.Snapshot is null ? null : _committed ?? MotionDocumentJson.Snapshot(previous);
        IsRestoring = true;
        try
        {
            if (entry.Snapshot is not null) Document = MotionDocumentJson.Restore(entry.Snapshot);

            // 문서와 포즈가 모두 복원된 뒤에만 이력의 위치를 바꾼다.
            int applied = 0;
            try
            {
                for (; applied < entry.Sides.Count; applied++)
                {
                    if (undo) entry.Sides[^(applied + 1)].Undo();
                    else entry.Sides[applied].Redo();
                }
            }
            catch
            {
                Document = previous;
                while (applied > 0)
                {
                    if (undo) entry.Sides[^applied].Redo();
                    else entry.Sides[applied - 1].Undo();
                    applied--;
                }
                throw;
            }

            source.RemoveAt(source.Count - 1);
            destination.Add(entry with { Snapshot = inverse, State = StateId });
            if (entry.Snapshot is not null)
            {
                _committed = entry.Snapshot;
                StateId = entry.State;
                Revision++;
                Notify(MotionChangeKind.Structure);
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

        var side = new ExternalEdit(undo, redo);
        if (_edit is not null) _edit.Sides.Add(side);
        else Push(new HistoryEntry(null, StateId, new[] { side }));
    }

    private void Mutate(MotionChangeKind kind, Action change) => Batch(kind, change);

    /// <summary>중첩된 명령은 바깥 조작의 스냅샷과 이력을 공유한다.</summary>
    public void Batch(MotionChangeKind kind, Action change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (_edit is not null)
        {
            change();
            return;
        }

        Begin(kind, gesture: false);
        try { change(); }
        catch
        {
            Rollback();
            throw;
        }
        Commit();
    }

    private void Begin(MotionChangeKind kind, bool gesture)
    {
        if (_edit is not null || IsRestoring)
            throw new InvalidOperationException("편집 중에 다른 조작을 시작할 수 없습니다.");

        _edit = new Edit(kind, MotionDocumentJson.Snapshot(Document), gesture);
    }

    public void BeginGesture(MotionChangeKind kind) => Begin(kind, gesture: true);

    /// <summary>드래그 중의 화면만 갱신한다. 이력과 Revision은 놓을 때 한 번 바뀐다.</summary>
    public void GestureChanged()
    {
        if (_edit is not { Gesture: true } edit) return;
        StepAlwaysSteppedChannels();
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
            Document = MotionDocumentJson.Restore(edit.Before);
            _committed = null;
            for (int i = edit.Sides.Count - 1; i >= 0; i--) edit.Sides[i].Undo();
            Notify(MotionChangeKind.Structure);
        }
        finally { IsRestoring = false; }
    }

    private void Commit()
    {
        Edit edit = _edit!;
        byte[] after;
        try
        {
            StepAlwaysSteppedChannels();
            after = MotionDocumentJson.Snapshot(Document);
        }
        catch
        {
            Rollback();
            throw;
        }

        _edit = null;
        bool changed = !after.AsSpan().SequenceEqual(edit.Before);
        _committed = after;
        if (changed || edit.Sides.Count > 0)
            Push(new HistoryEntry(changed ? edit.Before : null, StateId, edit.Sides));

        if (changed)
        {
            StateId = ++_nextState;
            Revision++;
        }
        if (changed || edit.Previewed) Notify(edit.Kind);
    }

    private void Push(HistoryEntry entry)
    {
        _undo.Add(entry);
        if (_undo.Count > MaxHistory) _undo.RemoveAt(0);
        _redo.Clear();
    }

    private void Notify(MotionChangeKind kind)
    {
        Changed?.Invoke(this, new MotionChangedEventArgs(kind));
        _graphChanged?.Invoke(this, EventArgs.Empty);
    }
}
