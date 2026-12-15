using Avalonia.Controls;
using Avalonia.Layout;
using Mt.App.Services;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.App;

public partial class MainWindow
{
    private MotionCue? _cue;
    private MotionAsset? _reference;
    private Window? _comparison;

    private MotionAsset CurrentSource()
    {
        if (SelectedMotion is not { } name || _session.Editor.Document.Find(name) is not { } motion)
            throw new InvalidOperationException("모션 목록에서 편집할 모션을 먼저 고르세요.");
        return motion;
    }

    private void ReceiveCue(string? encoded, string? motion)
    {
        _cue = MotionCue.Decode(encoded, motion);
        if (_cue != null && motion == SelectedMotion) Compare(compareCue: true);
        else if (encoded != null) _session.SetStatus("연출 조건을 읽지 못했습니다. 원본 모션을 확인하세요.");
    }

    internal void Compare(bool compareCue = false, bool seam = false)
    {
        var current = CurrentSource();
        var cue = compareCue && _cue?.Motion == current.Name ? _cue : null;
        if (compareCue && cue == null) throw new InvalidOperationException("Story Tools에서 이 모션의 원본을 열면 연출 조건을 비교할 수 있습니다.");
        var before = seam || compareCue ? current : _reference;
        if (before == null || before.Name != current.Name)
            throw new InvalidOperationException("이 모션에서 먼저 ‘비교 기준 기록’을 누르고 키를 수정하세요.");
        string? portrait = cue?.Picture(_project);
        if (cue?.Character == null && _viewport.SelectedObject is { } actor) portrait = _session.PortraitPathOf(actor);
        _comparison?.Close();
        _viewport.Pause();
        _comparison = new Views.MotionComparison(_session, before, current, portrait, cue, seam);
        _comparison.Show(this);
    }

    private Button BuildMotionMenu()
    {
        var amount = new TextBox { Text = "1.2", FontSize = 12, Width = 70 };
        var duration = new TextBox { PlaceholderText = "24f, 1s", FontSize = 12, Width = 85 };
        Button Run(string label, Action action) => ToolButton(label, (_, _) => Guard(label, action));
        void Transform(KeyOperation op)
        {
            var motion = CurrentSource();
            var selection = _selection.ToList();
            if (selection.Any(k => _flags.IsLocked(k.Curve))) throw new InvalidOperationException("잠긴 채널을 제외하고 선택하세요.");
            float scale = 1;
            if (op == KeyOperation.Amplitude && (!TryFloat(amount.Text ?? "", out scale) || !float.IsFinite(scale)))
                throw new InvalidOperationException("유효한 배율을 입력하세요.");
            _selection.EditAndSelect(_session.Editor, motion.Name, () => _graph.Motion,
                () => _session.Editor.TransformKeys(motion.Name, selection, op, scale));
        }

        return Popup("모션 편집",
            Run("선택 키 −1f    Shift+,", () => NudgeSelected(-1)),
            Run("선택 키 +1f    Shift+.", () => NudgeSelected(1)),
            Run("선택 키 등간격", () => Transform(KeyOperation.EvenSpacing)),
            Run("선택 키 시간 반전", () => Transform(KeyOperation.Reverse)),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = {
                amount, Run("진폭 배율 적용", () => Transform(KeyOperation.Amplitude)) } },
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = {
                duration, Run("길이 비례 조정", () =>
                {
                    var motion = CurrentSource();
                    if (MotionTransforms.Curves(motion).Any(_flags.IsLocked))
                        throw new InvalidOperationException("잠긴 채널이 있어 길이를 조정할 수 없습니다.");
                    if (!TimeText.TryParse(duration.Text ?? "", Display, out var t))
                        throw new InvalidOperationException("24f 또는 1s처럼 길이를 입력하세요.");
                    _session.Editor.Retime(motion.Name, (float)t);
                }) } },
            Run("좌우 대칭 사본 만들기", () => SelectMotion(_session.Editor.DuplicateMotion(CurrentSource().Name, mirror: true))),
            Run("비교 기준 기록", () =>
            {
                _reference = MotionTransforms.Copy(CurrentSource());
                _session.SetStatus($"비교 기준을 기록했습니다 · {_reference.Name}");
            }),
            Run("기준과 현재 비교", () => Compare()),
            Run("원본과 대사 연출 비교", () => Compare(compareCue: true)),
            Run("시작 · 끝 연결 검사", () => Compare(seam: true)));
    }
}
