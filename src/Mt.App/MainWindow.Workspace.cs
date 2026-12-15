using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Ked.Presentation.Core;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Settings;

namespace Mt.App;

public partial class MainWindow
{
    private readonly ToggleButton _keyedOnly = ToolToggle("키 있음");
    private readonly ToggleButton _selectedOnly = ToolToggle("선택");
    private readonly TextBox _keyTime = new() { Width = 54, FontSize = 11 };
    private Control _sceneArea = null!;
    private GridSplitter _rowGrip = null!;
    private int _focusArea;

    private static ScrollViewer ScrollAcross(Control content) => new()
    {
        Content = content,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };

    private static Button Popup(string label, params Control[] items)
    {
        var body = new StackPanel { MinWidth = 148, Spacing = 4 };
        var flyout = new Flyout { Content = new ScrollViewer { Content = body, MaxHeight = 460 } };
        foreach (Control item in items)
        {
            item.HorizontalAlignment = HorizontalAlignment.Stretch;
            if (item is Button button && item is not ToggleButton)
                button.Click += (_, _) => { if (button.Flyout is null) flyout.Hide(); };
            body.Children.Add(item);
        }
        return new Button { Content = label + " ▾", Flyout = flyout, FontSize = 12, Padding = new Thickness(8, 4) };
    }

    private Button BuildViewMenu()
    {
        CheckBox Option(string label, bool value, Action<bool> change)
        {
            var control = new CheckBox { Content = label, IsChecked = value, FontSize = 12 };
            control.IsCheckedChanged += (_, _) => { change(control.IsChecked == true); _viewport.InvalidateVisual(); };
            return control;
        }

        return Popup("보기",
            ToolButton("기본 배치", (_, _) =>
            {
                if (_workspace == WorkspaceKind.Preview) ChooseWorkspace(WorkspaceKind.Animation);
                FocusArea(0);
                _leftHidden = _rightHidden = false;
                ApplyLayout();
                ApplySides();
            }),
            ToolButton("왼쪽 패널 접기 / 펼치기", (_, _) => ToggleSide(true)),
            ToolButton("오른쪽 패널 접기 / 펼치기", (_, _) => ToggleSide(false)),
            ToolButton("뷰포트 최대화", (_, _) => FocusArea(1)),
            ToolButton("편집기 최대화", (_, _) => FocusArea(2)),
            ToolButton("그래프와 도프 시트", (_, _) => ToggleSplit()),
            ToolButton("무대 맞춤", (_, _) => _viewport.ResetView()),
            ToolButton("인물 전체", (_, _) => _viewport.FramePortrait(1)),
            ToolButton("상반신", (_, _) => _viewport.FramePortrait(0.56)),
            ToolButton("얼굴", (_, _) => _viewport.FramePortrait(0.3)),
            Option("격자", _viewport.ShowGrid, v => _viewport.ShowGrid = v),
            Option("리그 표시", true, v => _viewport.ShowHandles = v),
            Option("이전 · 다음 키 잔상", false, v => _viewport.Onion = v),
            Option("이동 궤적", false, v => _viewport.Trail = v),
            Option("시작 자세 겹쳐 보기", false, v => _viewport.CompareStart = v));
    }

    private void ConstrainPanels()
    {
        if (_focusArea != 0 || Bounds.Width < 1) return;
        double limit = Math.Max(250, (Bounds.Width - 430) / 2);
        foreach (int i in new[] { 0, 4 })
            Shell.ColumnDefinitions[i].MaxWidth = Math.Min(limit, Bounds.Width * 0.34);
    }

    internal void FocusArea(int area)
    {
        if (_centerGrid is not { } grid) return;
        if (_focusArea == 0) CaptureLayout();
        _focusArea = area;
        foreach (Control c in Shell.Children)
            if (c != GraphHost) c.IsVisible = area == 0;
        foreach (int i in new[] { 0, 1, 3, 4 })
        {
            var col = Shell.ColumnDefinitions[i];
            col.MinWidth = 0;
            col.Width = new GridLength(area == 0 ? 5 : 0);
        }
        GraphHost.IsVisible = area < 3;
        if (area >= 3)
        {
            int index = area == 3 ? 0 : 4;
            Shell.ColumnDefinitions[2].MinWidth = 0;
            Shell.ColumnDefinitions[2].Width = new GridLength(0);
            Shell.ColumnDefinitions[index].MaxWidth = double.PositiveInfinity;
            Shell.ColumnDefinitions[index].Width = GridLength.Star;
            foreach (Control c in Shell.Children) c.IsVisible = Grid.GetColumn(c) == index;
            return;
        }
        Shell.ColumnDefinitions[2].Width = GridLength.Star;
        _sceneArea.IsVisible = area != 2;
        _editorsGrid.IsVisible = area != 1;
        _rowGrip.IsVisible = area == 0;
        grid.RowDefinitions[0].MinHeight = area == 2 ? 0 : 200;
        grid.RowDefinitions[2].MinHeight = area == 1 ? 0 : 160;
        grid.RowDefinitions[1].Height = new GridLength(area == 0 ? 4 : 0);
        if (area == 0)
        {
            ApplyLayout();
            ApplySides();
        }
        else
        {
            grid.RowDefinitions[0].Height = area == 1 ? GridLength.Star : new GridLength(0);
            grid.RowDefinitions[2].Height = area == 2 ? GridLength.Star : new GridLength(0);
        }
    }

    private readonly Grid _dual = new() { RowDefinitions = new RowDefinitions("*,4,*") };
    private TabItem[] Editors => (TabItem[])_editorTabs.ItemsSource!;

    internal void ToggleSplit()
    {
        if (_focusArea == 1) FocusArea(0);
        var tabs = Editors;
        if (_dual.Parent == null)
        {
            var graph = (Control)tabs[0].Content!;
            tabs[0].Content = tabs[1].Content = null;
            _editorTabs.IsVisible = false;
            var grip = new GridSplitter { ResizeDirection = GridResizeDirection.Rows };
            Grid.SetRow(grip, 1);
            Grid.SetRow(_dope, 2);
            _dual.Children.Add(graph);
            _dual.Children.Add(grip);
            _dual.Children.Add(_dope);
            Grid.SetRow(_dual, 2);
            _editorsGrid.Children.Add(_dual);
        }
        else
        {
            var graph = _dual.Children[0];
            _dual.Children.Clear();
            _editorsGrid.Children.Remove(_dual);
            tabs[0].Content = graph;
            tabs[1].Content = _dope;
            _editorTabs.IsVisible = true;
        }
    }

    internal void MoveKeyTime(string text)
    {
        if (_refreshing || _graph.Motion is not { } m || _selection.Count == 0) return;
        Guard("키 시각", () =>
        {
            var keys = _selection.ToList();
            text = text.Trim();
            bool relative = text.StartsWith("+=") || text.StartsWith("-=");
            if (!TimeText.TryParse(relative ? text[2..] : text, Display, out double t)
                || !double.IsFinite(t) || (!relative && keys.Count > 1))
                throw new InvalidOperationException("여러 키는 +=2f 또는 -=0.1s처럼 입력하세요.");
            double delta = relative ? (text[0] == '-' ? -t : t) : t - keys[0].Resolve(m)!.T;
            if (Math.Abs(delta) < MotionRules.Tolerance) return;
            var selected = keys.ToHashSet();
            foreach (var k in keys)
            {
                var curve = k.Curve.Resolve(m)!;
                double target = k.Resolve(m)!.T + delta;
                if (_flags.IsLocked(k.Curve) || target < -MotionRules.Tolerance || target > m.Duration + MotionRules.Tolerance ||
                    curve.Keys.Where((_, i) => !selected.Contains(new KeyRef(k.Curve, i))).Any(x => Math.Abs(x.T - target) < MotionRules.Tolerance))
                    throw new InvalidOperationException("잠금, 범위 또는 기존 키와의 충돌을 확인하세요.");
            }
            var moved = _session.Editor.MoveKeys(m.Name, keys, (float)delta);
            _selection.Set(moved.Select(x => new KeyRef(x.Curve,
                x.Curve.Resolve(m)!.Keys.FindIndex(k => Math.Abs(k.T - x.T) <= MotionRules.Tolerance))).Where(k => k.Index >= 0));
        });
        RefreshKeyInspector();
    }
}
