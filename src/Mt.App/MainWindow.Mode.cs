using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Mt.Authoring.Settings;

namespace Mt.App;

// 모션과 클립은 씬을 공유한다. 왼쪽 목록과 편집할 시간축은 각 모드의 선택을 따른다.
// 이모지 모드에서는 인물 대신 그림과 수명을 편집한다.
public partial class MainWindow
{
    private readonly ToggleButton _modeClip = ToolToggle("클립");
    private readonly StackPanel _clipLeft = new() { Spacing = 6 };
    private readonly StackPanel _libraryLeft = new() { Spacing = 6 };
    private readonly ToggleButton _modeMotion = new() { Content = "모션", FontSize = 11, Padding = new Avalonia.Thickness(10, 3) };
    private readonly ToggleButton _modeEmoji = new() { Content = "이모지", FontSize = 11, Padding = new Avalonia.Thickness(10, 3) };
    private readonly StackPanel _motionLeft = new() { Spacing = 6 };
    private readonly StackPanel _emojiLeft = new() { Spacing = 6 };
    private readonly List<(WorkMode Mode, Control Control)> _modeOnly = new();
    private TabItem[] _inspectorTabItems = Array.Empty<TabItem>();
    private Control _emojiPane = new Panel();
    private WorkMode _workMode;

    /// <summary>테스트 손잡이 — 지금의 작업 모드.</summary>
    internal WorkMode Mode => _workMode;

    /// <summary>테스트 손잡이 — 툴바에서 모드를 고른다(단추를 누르는 것과 같은 길).</summary>
    internal void SwitchWorkModeFromForm(WorkMode mode) => SwitchWorkMode(mode);

    /// <summary>테스트 손잡이 — 모드가 보이는 것: 왼쪽의 두 묶음 · 오른쪽의 탭들과 이모지의 칸 · 보이는 툴바의 내보내기.</summary>
    internal (bool MotionLeft, bool EmojiLeft, bool Tabs, bool EmojiPane, IReadOnlyList<string> Exports) WorkModeFormState
        => (_motionLeft.IsVisible,
            _emojiLeft.IsVisible,
            _inspectorTabs.IsVisible,
            _emojiPane.IsVisible,
            _modeOnly.Where(m => m.Control.IsVisible && m.Control is Button).Select(m => ((Button)m.Control).Content as string ?? "").ToList());

    private void BuildWorkModeSwitch()
    {
        _modeMotion.Click += (_, _) => SwitchWorkMode(WorkMode.Motion);
        _modeEmoji.Click += (_, _) => SwitchWorkMode(WorkMode.Emoji);
        ToolTip.SetTip(_modeMotion, "모션과 씬을 편집한다 — 이모지의 목록과 탭은 보이지 않는다");
        ToolTip.SetTip(_modeEmoji, "이모지를 만든다 — 씬 · 모션 · 클립의 목록과 탭은 보이지 않는다. 이모지를 고르거나 만들면 저절로 이 모드가 된다");
        // 모드마다 툴바의 내용이 달라도(콤보가 있고 없고) 높이가 같게 — 아래 화면이 튀지 않는다.
        Toolbar.MinHeight = 32;
        Toolbar.Children.Add(_modeMotion);
        _modeClip.Click += (_, _) => SwitchWorkMode(WorkMode.Clip);
        Toolbar.Children.Add(_modeClip);
        Toolbar.Children.Add(_modeEmoji);
        Toolbar.Children.Add(Separator());
    }

    private Button EmojiExportButton()
    {
        Button export = ToolButton("emojis.json 내보내기…", OnExportEmojisClick);
        ToolTip.SetTip(export, "emojis.json(emojis/2) 내보내기 — 구간마다 따로 선 클립. 막는 문제가 있거나 런타임 로더가 다시 읽지 못하면 쓰지 않는다");
        return export;
    }

    /// <summary>그 모드에서만 보이는 컨트롤로 적어 둔다.</summary>
    private T OnlyIn<T>(WorkMode mode, T control)
        where T : Control
    {
        _modeOnly.Add((mode, control));
        return control;
    }

    /// <summary>왼쪽 패널에 쌓은 것을 두 묶음으로 나눈다 — <paramref name="emojiFrom"/>번째부터가 이모지 모드의 것이다.</summary>
    private void GroupLeftByWorkMode(int emojiFrom)
    {
        List<Control> all = LeftPanel.Children.ToList();
        LeftPanel.Children.Clear();

        for (int i = 0; i < all.Count; i++)
        {
            (i < emojiFrom ? _motionLeft : _emojiLeft).Children.Add(all[i]);
        }

        var scene = new StackPanel { Spacing = 6 };
        foreach (var child in _motionLeft.Children.ToList())
        {
            _motionLeft.Children.Remove(child);
            scene.Children.Add(child);
        }
        var lists = new StackPanel { Children = { _libraryLeft, _clipLeft } };
        _assetsTab.Content = lists;
        _navigator.ItemsSource = new[] { _assetsTab, new TabItem { Header = "씬 계층", Content = scene, FontSize = 12 } };
        _motionLeft.Children.Add(_navigator);
        LeftPanel.Children.Add(_motionLeft);
        LeftPanel.Children.Add(_emojiLeft);
    }

    /// <summary>모드가 보이는 것을 맞춘다 — 선택은 건드리지 않는다.</summary>
    private void ApplyWorkMode(WorkMode mode)
    {
        _workMode = mode;
        _settings.WorkMode = mode;
        bool emoji = mode == WorkMode.Emoji;

        _refreshDepth++;

        try
        {
            bool clip = mode == WorkMode.Clip;
            _modeMotion.IsChecked = mode == WorkMode.Motion;
            _modeClip.IsChecked = clip;
            _assetsTab.Header = clip ? "클립" : "라이브러리";
            _navigator.SelectedIndex = 0;
            _libraryLeft.IsVisible = mode == WorkMode.Motion;
            _clipLeft.IsVisible = clip;
            _modeEmoji.IsChecked = emoji;
            _motionLeft.IsVisible = !emoji;
            _emojiLeft.IsVisible = emoji;

            foreach ((WorkMode only, Control control) in _modeOnly)
            {
                control.IsVisible = only == mode || (clip && only == WorkMode.Motion);
            }

            _inspectorTabs.IsVisible = !emoji;
            _emojiPane.IsVisible = emoji;
            _inspectorTabs.SelectedIndex = clip ? 3 : Math.Clamp(_settings.InspectorTab, 0, _inspectorTabItems.Length - 1);
        }
        finally
        {
            _refreshDepth--;
        }
    }

    /// <summary>시간의 주인을 따라 모드에 들어선다 — 이미 그 모드면 아무 일도 없다.</summary>
    private void EnterWorkMode(WorkMode mode)
    {
        if (_workMode != mode)
        {
            ApplyWorkMode(mode);
        }
    }

    /// <summary>숨긴 목록의 선택을 풀고 새 모드에서 편집할 대상을 고른다.</summary>
    private void SwitchWorkMode(WorkMode mode)
    {
        ApplyWorkMode(mode);
        if (mode == WorkMode.Motion)
        {
            DeselectClip();
            DeselectEmoji();
            if (SelectedMotion is null) RestoreMotion();
        }
        else if (mode == WorkMode.Clip)
        {
            DeselectEmoji();
            ClearMotion();
            if (SelectedClip is null) _clipList.SelectedIndex = _clipList.ItemCount > 0 ? 0 : -1;
        }
        else
        {
            DeselectClip();
            ClearMotion();
            if (SelectedEmoji is null) _emojiList.SelectedIndex = _emojiList.ItemCount > 0 ? 0 : -1;
        }
        if (SelectedMotion is null && SelectedEmoji is null && SelectedClip is null) BindMotion(null);
        RefreshTweenNote();
    }
}
