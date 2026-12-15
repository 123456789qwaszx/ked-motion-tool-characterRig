using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Settings;

namespace Mt.App;

public partial class MainWindow
{
    private readonly TextBox _libraryQuery = new() { PlaceholderText = "모션 이름 · 분류 검색", FontSize = 12 };
    private readonly ComboBox _libraryFilter = new() { ItemsSource = new[] { "전체", "즐겨찾기", "최근 사용" }, SelectedIndex = 0, FontSize = 12 };
    private readonly TextBox _category = new() { PlaceholderText = "개인 분류", FontSize = 12 };
    private readonly TextBlock _uses = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSteelBlue };
    private readonly TextBlock _noResults = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSteelBlue };
    private LibraryPreferences _localLibrary = new();
    private string? _filteredSelection;

    private LibraryPreferences Library
    {
        get
        {
            if (_session.DocumentPath is not { } path) return _localLibrary;
            string full = Path.GetFullPath(path);
            if (!_settings.Libraries.TryGetValue(full, out var preferences))
            {
                _settings.Libraries[full] = preferences = _localLibrary;
                _localLibrary = new();
            }
            return preferences;
        }
    }

    private void BuildLibrary()
    {
        _libraryLeft.Children.Add(Header("모션 라이브러리"));
        _libraryLeft.Children.Add(_libraryQuery);
        _libraryLeft.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4,
            Children = { _libraryFilter, SmallButton("속성 · 분류", (_, _) => _inspectorTabs.SelectedIndex = 2),
                SmallButton("초기화", (_, _) => ClearFilter()) }
        });
        _motionList.MaxHeight = 275;
        _motionList.ItemTemplate = new FuncDataTemplate<string>((name, _) => LibraryRow(name ?? ""));
        _libraryFilter.SelectionChanged += (_, _) => { if (!_refreshing) RefreshMotionList(); };
        _libraryQuery.TextChanged += (_, _) => { if (!_refreshing) RefreshMotionList(); };
    }

    private Control LibraryRow(string name)
    {
        var m = _session.Editor.Document.Find(name);
        if (m == null) return Small(name);
        var row = new DockPanel();
        bool favorite = Library.Favorites.Contains(name);
        var star = SmallButton(favorite ? "★" : "☆", (_, _) =>
        {
            if (!Library.Favorites.Remove(name)) Library.Favorites.Add(name);
            RefreshMotionList();
        });
        star.Foreground = favorite ? Brushes.Gold : Brushes.LightSlateGray;
        ToolTip.SetTip(star, "즐겨찾기 전환");
        var play = SmallButton("▶", (_, _) => { SelectMotion(name); _viewport.PlayFromStart(); });
        ToolTip.SetTip(play, "처음부터 미리보기");
        DockPanel.SetDock(star, Dock.Left);
        DockPanel.SetDock(play, Dock.Right);
        row.Children.Add(star);
        row.Children.Add(play);
        bool fits = _viewport.SelectedObject is not { } o || _session.Rig is null || _viewport.Scene is null ||
            Mt.Authoring.Preview.ScenePreview.CanWear(_session.Rig, o, m);
        var labels = new StackPanel { Margin = new Thickness(6, 1), Opacity = fits ? 1 : 0.55 };
        labels.Children.Add(new TextBlock { Text = name.Length > 0 ? name : "(이름 없음)", FontSize = 12,
            FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        string group = Library.Categories.GetValueOrDefault(name) ?? m.Rig;
        string end = m.End == MotionEnd.Restore ? "복원" : "유지";
        labels.Children.Add(Small($"{TimeText.Format(m.Duration, TimeDisplay.Frames)}F  ·  {end}  ·  {(fits ? group : "리그 불일치")}"));
        ToolTip.SetTip(labels, $"{name}  ·  {group}  ·  클립 블록 {ClipTiming.UsesOf(_session.Editor.Document, name)}곳");
        row.Children.Add(labels);
        return row;
    }

    private void ConfigureLibrary(List<string> names, string? selected)
    {
        string query = _libraryQuery.Text?.Trim() ?? "";
        var preferences = Library;
        if (_libraryFilter.SelectedIndex == 1) names.RemoveAll(n => !preferences.Favorites.Contains(n));
        if (_libraryFilter.SelectedIndex == 2)
        {
            names.RemoveAll(n => !preferences.Recent.Contains(n));
            names.Sort((a,b) => preferences.Recent.IndexOf(a).CompareTo(preferences.Recent.IndexOf(b)));
        }
        if (query.Length != 0) names.RemoveAll(n => !n.Contains(query, StringComparison.OrdinalIgnoreCase) &&
            !(preferences.Categories.GetValueOrDefault(n) ?? "").Contains(query, StringComparison.OrdinalIgnoreCase));
        _filteredSelection = selected != null && !names.Contains(selected) && _session.Editor.Document.Motions.Any(m => m.Name == selected) ? selected : null;
        _motionList.ItemsSource = names;
        _motionList.IsVisible = names.Count > 0;
        _noResults.IsVisible = names.Count == 0 || _filteredSelection != null;
        _noResults.Text = _filteredSelection != null ? $"편집 중  ·  {_filteredSelection}  (필터 밖)" :
            _session.Editor.Document.Motions.Count == 0 ? "새 모션을 만들거나 아래 프리셋을 추가하세요." : "일치하는 모션이 없습니다.";
    }

    private void ClearFilter()
    {
        _libraryQuery.Text = "";
        _libraryFilter.SelectedIndex = 0;
        RefreshMotionList();
    }

    private void RememberMotion(string name)
    {
        var prefs = Library;
        prefs.Last = name;
        prefs.Recent.Remove(name);
        prefs.Recent.Insert(0, name);
        if (prefs.Recent.Count > 20) prefs.Recent.RemoveRange(20, prefs.Recent.Count - 20);
    }

    private void RestoreMotion()
    {
        if (Library.Last is { } last && _session.Editor.Document.Find(last) != null) SelectMotion(last);
        else if (_motionList.ItemCount > 0) _motionList.SelectedIndex = 0;
        else BindMotion(null);
    }

    private void DuplicateSelection()
    {
        if (SelectedMotion is { } name) SelectMotion(_session.Editor.DuplicateMotion(name));
    }

    private void RenameLibraryItem(string old, string name)
    {
        var prefs = Library;
        if (prefs.Favorites.Remove(old)) prefs.Favorites.Add(name);
        if (prefs.Categories.Remove(old, out var group)) prefs.Categories[name] = group;
        if (prefs.Recent.Remove(old)) prefs.Recent.Insert(0, name);
        if (prefs.Last == old) prefs.Last = name;
        RefreshMotionList();
    }

    private void SetCategory(string input)
    {
        if (_refreshing || _graph.MotionName is not { } name || SelectedEmoji != null) return;
        string value = input.Trim();
        if (value == "") Library.Categories.Remove(name);
        else Library.Categories[name] = value;
        RefreshMotionList();
    }

    private void ShowLibraryDetails(MotionAsset? m)
    {
        _category.IsEnabled = m != null;
        _category.Text = m == null ? "" : Library.Categories.GetValueOrDefault(m.Name, "");
        _uses.Text = "";
        if (m == null) return;
        var clips = _session.Editor.Document.Clips.Where(c => c.Tracks.SelectMany(t => t.Blocks).Any(b => b.Motion == m.Name));
        _uses.Text = $"이 문서의 클립 블록 {ClipTiming.UsesOf(_session.Editor.Document, m.Name)}곳  " + string.Join(", ", clips.Select(c => c.Name));
    }
}
