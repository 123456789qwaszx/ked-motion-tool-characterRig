using Avalonia.Controls;
using Avalonia.Input;

namespace Mt.App.Views;

/// <summary>드래그를 시작한 포인터만 확정할 수 있다. 캡처를 빼앗기거나 화면이 닫히면 미리보기를 버린다.</summary>
public sealed class PointerDrag
{
    private readonly Control _owner;
    private readonly Action _reset;
    private IPointer? _pointer;

    public PointerDrag(Control owner, Action reset)
    {
        _owner = owner;
        _reset = reset;
        owner.PointerCaptureLost += (_, e) =>
        {
            if (Owns(e.Pointer)) Cancel();
        };
        owner.DetachedFromVisualTree += (_, _) => Cancel();
    }

    public bool Active => _pointer is not null;
    public bool Owns(IPointer pointer) => ReferenceEquals(pointer, _pointer);

    public void Begin(IPointer pointer)
    {
        _pointer = pointer;
        pointer.Capture(_owner);
    }

    public bool Finish(IPointer pointer)
    {
        if (!Owns(pointer)) return false;

        // Capture(null)이 동기적으로 보내는 캡처 상실은 정상 종료다.
        _pointer = null;
        if (ReferenceEquals(pointer.Captured, _owner)) pointer.Capture(null);
        return true;
    }

    public bool Cancel()
    {
        if (_pointer is null) return false;
        Finish(_pointer);
        _reset();
        return true;
    }
}
