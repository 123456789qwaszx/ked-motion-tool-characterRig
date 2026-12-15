using Avalonia.Controls;
using Avalonia.Layout;
using Mt.Authoring.Settings;

namespace Mt.App;

public partial class MainWindow
{
    private Control _manipulatorBar = null!;
    private readonly TabControl _navigator = new();
    private readonly TabItem _assetsTab = new() { Header = "라이브러리", FontSize = 12 };
    private WorkspaceKind _workspace;
    private bool _leftHidden, _rightHidden;
    private bool _spaceHeld;
    private const double SceneMinimum = 292;
    private bool _compact, _reopened;
    private bool LeftCollapsed => _leftHidden || (_compact && !_reopened);

    private void AdaptToWidth()
    {
        bool compact = Bounds.Width is > 0 and < 1120;
        if (compact == _compact) return;
        if (_focusArea == 0) CaptureLayout();
        _compact = compact;
        if (_focusArea != 0) return;
        ApplyLayout();
        ApplySides();
    }

    private readonly ComboBox _layoutChoice = new()
    {
        ItemsSource = new[] { "애니메이션", "그래프", "타이밍", "미리보기", "합성" },
        SelectedIndex = 0, FontSize = 12, Width = 112, MinHeight = 26
    };

    private void WireLayoutControls()
    {
        _layoutChoice.SelectionChanged += (_, _) =>
        {
            if (_layoutChoice.SelectedIndex >= 0 && !_refreshing && _workspace != (WorkspaceKind)_layoutChoice.SelectedIndex)
                ChooseWorkspace((WorkspaceKind)_layoutChoice.SelectedIndex);
        };
        ToolTip.SetTip(_layoutChoice, "작업 공간 · 패널에 커서를 놓고 Space로 확대 / 복귀");
        AddHandler(KeyUpEvent, (_, e) => { if (e.Key == Avalonia.Input.Key.Space) _spaceHeld = false; },
            Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        Deactivated += (_, _) => _spaceHeld = false;
    }

    private void RestoreWorkspace()
    {
        if (_settings.Workspace != WorkspaceKind.Animation)
            ChooseWorkspace(_settings.Workspace, restoring: true);
        else
            RestoreSides();
    }

    private void RememberLayout()
    {
        _settings.Layouts[_workspace] = new(_settings.LeftPanelWidth, _settings.RightPanelWidth,
            _settings.ViewportRowStar, _settings.GraphRowStar, _leftHidden, _rightHidden);
    }

    internal void ChooseWorkspace(WorkspaceKind kind, bool restoring = false)
    {
        if (!restoring) CaptureLayout();
        if (_focusArea != 0) FocusArea(0);
        _settings.Workspace = _workspace = kind;
        _layoutChoice.SelectedIndex = (int)kind;
        if (kind == WorkspaceKind.Composition && !restoring) SwitchWorkMode(WorkMode.Clip);
        if (_dual.Parent != null) ToggleSplit();
        _editorTabs.SelectedIndex = kind == WorkspaceKind.Timing ? 1 : 0;
        if (_settings.Layouts.TryGetValue(kind, out var layout) && layout is not null)
        {
            _settings.LeftPanelWidth = Math.Clamp(layout.Left, 220, 1200);
            _settings.RightPanelWidth = Math.Clamp(layout.Right, 250, 1200);
            _settings.ViewportRowStar = Math.Clamp(layout.Top, 0.01, 10000);
            _settings.GraphRowStar = Math.Clamp(layout.Bottom, 0.01, 10000);
        }
        else if (!restoring)
        {
            _settings.LeftPanelWidth = _settings.RightPanelWidth = 270;
            (_settings.ViewportRowStar, _settings.GraphRowStar) = kind switch
            {
                WorkspaceKind.Graph => (1, 3),
                WorkspaceKind.Timing => (2, 3),
                WorkspaceKind.Composition => (1, 1),
                _ => (3, 2)
            };
        }
        RestoreSides();
        if (kind == WorkspaceKind.Preview) FocusArea(1);
        _viewport.CleanPreview = kind == WorkspaceKind.Preview;
        _manipulatorBar.IsVisible = kind != WorkspaceKind.Preview;
        _viewport.InvalidateVisual();
    }

    private void RestoreSides()
    {
        _settings.Layouts.TryGetValue(_workspace, out var layout);
        _leftHidden = layout?.HideLeft ?? _workspace is WorkspaceKind.Graph or WorkspaceKind.Timing;
        _rightHidden = layout?.HideRight ?? false;
        ApplyLayout();
        ApplySides();
    }

    internal void ToggleSide(bool left)
    {
        if (_workspace == WorkspaceKind.Preview) ChooseWorkspace(WorkspaceKind.Animation);
        if (_focusArea != 0) FocusArea(0);
        CaptureLayout();
        if (left)
        {
            _leftHidden = !LeftCollapsed;
            _reopened = !_leftHidden;
        }
        else _rightHidden = !_rightHidden;
        ApplyLayout();
        ApplySides();
    }

    private void ApplySides()
    {
        foreach (var c in Shell.Children)
        {
            int index = Grid.GetColumn(c);
            if (index == 2) continue;
            c.IsVisible = index < 2 ? !LeftCollapsed : !_rightHidden;
            var col = Shell.ColumnDefinitions[index];
            if (!c.IsVisible) col.MinWidth = 0;
            if (!c.IsVisible || index is 1 or 3) col.Width = new GridLength(c.IsVisible ? 5 : 0);
        }
        ConstrainPanels();
    }

    private void ToggleHoveredPanel()
    {
        if (_workspace == WorkspaceKind.Preview) { ChooseWorkspace(WorkspaceKind.Animation); return; }
        if (_focusArea != 0) FocusArea(0);
        else if (_editorsGrid.IsPointerOver) FocusArea(2);
        else if (_sceneArea.IsPointerOver) FocusArea(1);
        else if (LeftPanel.IsPointerOver) FocusArea(3);
        else if (RightPanel.IsPointerOver) FocusArea(4);
    }
}
