using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Mt.App.Views;

namespace Mt.App;

public partial class MainWindow
{
    private readonly TextBlock _keyCaption = Small("선택 키");
    private readonly ToggleButton _linkAxes = new()
    {
        Content = "시간축 연결", IsChecked = true, IsVisible = false,
        Padding = new Avalonia.Thickness(6, 3), FontSize = 11
    };
    private Control _graphColumn = null!;
    private (double Origin, double Scale, bool Fitted)? _independentDope;
    internal bool AxesLinked => _independentDope.HasValue;
    internal void LinkAxes(bool linked) => _linkAxes.IsChecked = linked;

    private void SetupTimeAxes()
    {
        ToolTip.SetTip(_linkAxes, "그래프와 도프 시트의 시간 눈금과 가로 확대를 맞춥니다. 끄면 도프 시트의 이전 배율로 돌아갑니다.");
        _linkAxes.IsCheckedChanged += (_, _) => ApplyAxisLink();
        _graph.TimeAxisChanged += (_, _) => SynchronizeAxis();
        _graphColumn.SizeChanged += (_, _) => SynchronizeAxis();
        _dope.TimeAxisChanged += (_, _) =>
        {
            if (AxesLinked) _graph.SetTimeAxis(_dope.TimeOrigin, _dope.PixelsPerSecond);
            _timeSlider.InvalidateVisual();
        };
        _editorTabs.SelectionChanged += (_, _) => _timeSlider.InvalidateVisual();
        _timeSlider.VisibleWindow = () =>
        {
            if (_focusArea == 1 || (_viewport.EmojiName is not null && _viewport.EmojiLife) || _graph.Motion is null) return null;
            var (start, end) = _dual.Parent is null && _editorTabs.SelectedIndex == 1
                ? (_dope.TimeOrigin, _dope.TimeAtX(_dope.Bounds.Width))
                : _graph.VisibleTimes;
            double offset = _viewport.ClipBlockTimeOffset;
            return (start + offset, end + offset);
        };
    }

    private void BindDopeSheet(string? motion)
    {
        _dope.Controllers = _settings.ShowRigNodes ? null : _session.ControllersOf(_graph.Motion?.Rig);
        _dope.Bind(_session.Editor, motion);
        // 새 모션에서는 이전 모션의 독립 배율을 복원하지 않는다.
        if (AxesLinked) _independentDope = (0, 1, false);
    }

    private void ApplyAxisLink()
    {
        if (_linkAxes.IsVisible && _linkAxes.IsChecked == true)
        {
            _independentDope ??= (_dope.TimeOrigin, _dope.PixelsPerSecond, _dope.HasFitted);
            SynchronizeAxis();
        }
        else if (_independentDope is { } saved)
        {
            _independentDope = null;
            _dope.SetTimeAxis(saved.Origin, saved.Scale, DopeSheetView.LabelWidth);
            if (!saved.Fitted) _dope.FitAll();
        }
    }

    private void SynchronizeAxis()
    {
        if (AxesLinked)
            _dope.SetTimeAxis(_graph.Camera.TimeOrigin, _graph.Camera.PixelsPerSecond,
                _graphColumn.Bounds.X + GraphEditorView.PadLeft);
        _timeSlider.InvalidateVisual();
    }
}
