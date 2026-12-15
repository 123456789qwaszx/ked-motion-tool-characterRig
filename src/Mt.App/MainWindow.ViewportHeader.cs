using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using Mt.App.Views;
using Mt.Authoring.Preview;

namespace Mt.App;

public partial class MainWindow
{
    private readonly TextBlock _poseTitle = new()
    {
        FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 0),
        VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis
    };

    private Control BuildViewportHeader()
    {
        var header = new DockPanel { MinHeight = 32, LastChildFill = true };
        Control tools = ScrollAcross(BuildToolStrip());
        DockPanel.SetDock(tools, Dock.Right);
        header.Children.Add(tools);
        header.Children.Add(_poseTitle);
        header.SizeChanged += (_, _) =>
        {
            bool tight = header.Bounds.Width < 590;
            foreach (var (mode, button) in _toolButtons)
                button.Content = (mode, tight) switch
                {
                    (ManipulatorMode.Select, _) => tight ? "Q" : "선택 Q",
                    (ManipulatorMode.Move, _) => tight ? "W" : "이동 W",
                    (ManipulatorMode.Rotate, _) => tight ? "E" : "회전 E",
                    _ => tight ? "R" : "크기 R"
                };
            RefreshViewportHeader();
        };
        return header;
    }

    internal string PoseTitle => _poseTitle.Text ?? "";

    private void RefreshViewportHeader()
    {
        string Stamp(double time) => EditorMarkers.Stamp(time, Display);
        var motion = _viewport.EditMotion;
        string now = Stamp(_viewport.Time);
        string title = _viewport.ShownClip is { } clip
            ? motion is null ? $"{clip.Name} · {now}" : $"클립 {now} · {motion.Name} {Stamp(_viewport.EditTime)}"
            : $"{_viewport.EmojiName ?? motion?.Name ?? "무대"} · {_viewport.SelectedObjectId} · {now}";
        _poseTitle.Foreground = _viewport.HasPending ? Brushes.Orange : Brushes.WhiteSmoke;
        _poseTitle.Text = _viewport.HasPending
            ? (_viewport.IsHoldingPose ? "보관 포즈" : $"미확정 {_viewport.PendingAxisCount}축") + " · S 확정 · Esc 버리기"
            : title;
        string? tip = _viewport.HasPending ? title + " · " + _pendingText.Text
            : motion is null ? null : $"{motion.Name} · {motion.Rig} · " +
                (motion.End == MotionEnd.Restore ? "끝에서 시작 자세로 복원" : "끝 자세 유지");
        if (!Equals(ToolTip.GetTip(_poseTitle), tip)) ToolTip.SetTip(_poseTitle, tip);
    }

    // 같은 보기 명령을 상단 메뉴와 뷰포트에서 사용한다. 상태는 뷰포트가 소유한다.
    private readonly List<Action> _readGuideOptions = new();
    private bool _readingGuides;

    private void RefreshGuideOptions()
    {
        if (_readingGuides) return;
        _readingGuides = true;
        try { foreach (Action read in _readGuideOptions) read(); }
        finally { _readingGuides = false; }
    }

    private Button GuideMenu()
    {
        CheckBox Option(string label, Func<bool> get, Action<bool> set)
        {
            var option = new CheckBox { Content = label, FontSize = 12, IsChecked = get() };
            _readGuideOptions.Add(() => option.IsChecked = get());
            option.IsCheckedChanged += (_, _) =>
            {
                if (_readingGuides) return;
                set(option.IsChecked == true);
                RefreshGuideOptions();
                _viewport.InvalidateVisual();
            };
            return option;
        }
        var menu = Popup("보조",
            Option("이전 · 다음 키 잔상", () => _viewport.Onion, v => _viewport.Onion = v),
            Option("잔상 · 선택한 축 기준", () => _viewport.Onion && _viewport.OnionSelectionOnly, v =>
            {
                _viewport.OnionSelectionOnly = v;
                if (v) _viewport.Onion = true;
            }),
            Option("이동 궤적", () => _viewport.Trail, v => _viewport.Trail = v),
            Option("시작 자세 겹쳐 보기", () => _viewport.CompareStart, v => _viewport.CompareStart = v),
            Option("격자", () => _viewport.ShowGrid, v => _viewport.ShowGrid = v),
            Option("리그 표시", () => _viewport.ShowHandles, v => _viewport.ShowHandles = v),
            Option("재생 중 보조선 숨기기", () => _viewport.HideGuidesWhilePlaying, v => _viewport.HideGuidesWhilePlaying = v),
            Option("범위 반복", () => _viewport.Mode == PlaybackMode.Loop,
                v => _viewport.Mode = v ? PlaybackMode.Loop : PlaybackMode.Once),
            SmallButton("인물 전체", (_, _) => _viewport.FramePortrait(1)),
            SmallButton("얼굴 맞춤", (_, _) => _viewport.FramePortrait(.3)),
            SmallButton("무대 맞춤", (_, _) => _viewport.ResetView()));
        _readGuideOptions.Add(() =>
        {
            int count = (_viewport.Onion ? 1 : 0) + (_viewport.Trail ? 1 : 0) + (_viewport.CompareStart ? 1 : 0);
            menu.Content = count == 0 ? "보조 ▾" : $"보조 {count} ▾";
            menu.Foreground = count == 0 ? Brushes.WhiteSmoke : Brushes.DeepSkyBlue;
        });
        return menu;
    }
}
