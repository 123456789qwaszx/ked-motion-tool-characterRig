using Mt.Authoring.Model;

namespace Mt.Authoring.Graph;

/// <summary>
/// 그래프 에디터가 편집기에 바라는 것 전부 — 모션을 읽고, 키를 고치고, 바뀌면 알림을 받는다.
/// 화면(<c>GraphEditorView</c>)은 이것만 안다: 저작본의 편집기(<c>MotionEditor</c>)도, 다른 툴의 편집기도 이것을 내놓으면 같은 그래프를 쓴다.
/// 고치는 메서드 하나가 되돌리기 한 칸이다 — 여럿을 한 칸으로 묶으려면 <see cref="Batch"/>.
/// </summary>
public interface IGraphEditor
{
    /// <summary>그 이름의 모션. 없으면 null.</summary>
    MotionAsset? FindMotion(string name);

    /// <summary>모션이 바뀌었다 — 그래프가 커브를 다시 읽는다.</summary>
    event EventHandler? GraphChanged;

    /// <summary>여러 커브의 키를 한 번에 갈아 끼운다.</summary>
    void SetKeysMany(string name, IEnumerable<(CurveRef Curve, IEnumerable<KeyAsset> Keys)> edits);

    void SetTangentMode(string name, IEnumerable<KeyRef> keys, TangentMode mode);

    void SetBroken(string name, IEnumerable<KeyRef> keys, bool broken);

    void SetTangents(string name, KeyRef key, float inTangent, float outTangent);

    /// <summary>복사해 둔 키를 그 시각에 붙이고, 붙은 키를 돌려준다.</summary>
    List<KeyRef> PasteKeys(string name, KeyClipboard clipboard, float atTime, Func<float, float>? snap = null, IReadOnlyList<CurveRef>? targets = null);

    void RemoveKeys(string name, IEnumerable<KeyRef> keys);

    /// <summary>키를 고치는 일 여럿을 되돌리기 한 칸으로 묶는다.</summary>
    void Batch(Action change);
}

/// <summary>선택 변경도 같은 편집에 묶을 수 있는 그래프 호스트가 제공한다.</summary>
public interface IGraphEditorWithHistory : IGraphEditor
{
    void RecordExternal(Action undo, Action redo);

    /// <summary>문서 변경에 따르는 선택 복원. 기존 호스트는 외부 상태와 같은 방식으로 기록한다.</summary>
    void RecordSelection(Action undo, Action redo) => RecordExternal(undo, redo);
}

/// <summary>뷰가 소유하는 복원 통로. 이력에는 주소와 전후 값만 남긴다.</summary>
public sealed class HistoryBinding<T>(Action<IGraphValueHistory, T> restore)
{
    public object Address { get; } = new();
    public void Restore(IGraphValueHistory editor, T value) => restore(editor, value);
}

/// <summary>문서와 자산의 세션 식별자 및 값 기반 복원을 제공하는 호스트.</summary>
public interface IGraphValueHistory : IGraphEditorWithHistory
{
    object DocumentGeneration { get; }
    object Identity(object asset);
    void RecordState<T>(HistoryBinding<T> binding, T before, T after, bool selectionOnly = false);
}

public readonly record struct CurveUpdate(string Motion, CurveRef Curve, bool TimesChanged, bool StructureChanged);

/// <summary>축 목록이 없는 알림은 범위가 알려지지 않았으므로 전체를 다시 읽는다.</summary>
public class GraphChangeEventArgs(IReadOnlyList<CurveUpdate>? updates) : EventArgs
{
    public IReadOnlyList<CurveUpdate>? Updates { get; } = updates;
    public bool Affects(string? name) => Updates is null || Updates.Any(u => u.Motion == name);
    public bool ChangesRows(string? name) => Updates is null || Updates.Any(u => u.Motion == name && u.StructureChanged);
}
