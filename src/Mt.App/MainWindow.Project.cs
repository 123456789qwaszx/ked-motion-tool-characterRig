using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Mt.Authoring.Delivery;
using Mt.Authoring.Editing;
using Mt.Authoring.Settings;

namespace Mt.App;

public partial class MainWindow
{
    private string? _project;
    private string? _locatedDocument;

    private void RefreshProject()
    {
        string? path = _session.DocumentPath;
        if (path != _locatedDocument)
        {
            _locatedDocument = path;
            _project = path == null ? null : ProjectFolder.Find(Path.GetDirectoryName(Path.GetFullPath(path))!);
        }
        ProjectLabel.Text = (_project == null ? "" : Path.GetFileName(_project) + "  /  ") +
            (path == null ? "새 문서" : Path.GetFileName(path).Replace(".motion-authoring.json", "")) +
            (_session.IsDirty ? "  •" : "");
        ToolTip.SetTip(ProjectLabel, path);
        var results = _session.LastDelivery;
        bool failed = _session.DeliveryError != null || results.Any(r => !r.Ok);
        string delivery = failed ? "반영 실패" : results.Count > 0 ? "게임 파일 반영" :
            path != null && File.Exists(GameTargets.PathFor(path)) ? "연결 설정 확인" : "연결 안 됨";
        DeliveryBadge.Content = (_session.IsDirty ? "편집 중" : path == null ? "저장 전" : "저장됨") + "  ·  " +
            (_session.IsDirty && results.Count > 0 ? "마지막 저장 " : "") + delivery;
        DeliveryBadge.Foreground = failed ? Brushes.Salmon : results.Count > 0 ? Brushes.MediumAquamarine : Brushes.LightSteelBlue;
        ToolTip.SetTip(DeliveryBadge, _session.DeliveryError ?? (results.Count == 0 ? "게임 파일 자리 설정" :
            string.Join("\n", results.Select(r => $"{r.Path}  ·  {(r.Ok ? "반영됨" : r.Message)}"))));
    }

    private void BrowsePortraits() => Guard("초상", () =>
    {
        if (_viewport.SelectedObjectId is not { } id) throw new InvalidOperationException("캐릭터를 먼저 선택하세요.");
        if (_project == null || !Directory.Exists(Path.Combine(_project, "assets", "portraits")))
        {
            OnPickPortraitClick(null, new());
            return;
        }
        string root = Path.Combine(_project, "assets", "portraits");
        var paths = Directory.EnumerateFiles(root, "*.png", new EnumerationOptions
        {
            RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint, MatchCasing = MatchCasing.CaseInsensitive,
        }).Select(p => Path.GetRelativePath(root, p)).Where(p => p.Split(Path.DirectorySeparatorChar).Length == 3).Order().ToArray();
        var query = new TextBox { PlaceholderText = "인물 · 의상 · 표정 검색" };
        var list = new ListBox { ItemsSource = paths, Height = 290, Width = 300 };
        var preview = new Image { Width = 240, Height = 290, Stretch = Stretch.Uniform };
        var dialog = new Window { Title = "프로젝트 초상  ·  " + id, Width = 596, Height = 420 };
        var apply = ToolButton("선택한 초상 적용", (_, _) =>
        {
            if (list.SelectedItem is not string relative) return;
            Guard("초상", () =>
            {
                _session.Editor.AssetBatch(MotionChangeKind.Scene, () =>
                {
                    _session.Editor.SetObjectCharacter(null, id, relative.Split(Path.DirectorySeparatorChar)[0]);
                    _session.SetPortrait(id, Path.Combine(root, relative));
                });
                dialog.Close();
            });
        });
        apply.IsEnabled = false;
        list.SelectionChanged += (_, _) =>
        {
            (preview.Source as Bitmap)?.Dispose();
            preview.Source = null;
            apply.IsEnabled = false;
            if (list.SelectedItem is string file) Guard("초상 읽기", () =>
            {
                using var stream = File.OpenRead(Path.Combine(root, file));
                preview.Source = Bitmap.DecodeToHeight(stream, 320);
                apply.IsEnabled = true;
            });
        };
        query.TextChanged += (_, _) => list.ItemsSource = paths.Where(p => p.Contains(query.Text ?? "", StringComparison.OrdinalIgnoreCase)).ToList();
        dialog.Closed += (_, _) => (preview.Source as Bitmap)?.Dispose();
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 10,
            Children = { query, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { list, preview } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = {
                    apply, ToolButton("다른 PNG…", (_, _) => { dialog.Close(); OnPickPortraitClick(null, new()); }) } } }
        };
        list.SelectedIndex = paths.Length == 0 ? -1 : 0;
        _ = dialog.ShowDialog(this);
    });

    private void ReloadPictures() => Guard("그림 다시 읽기", () =>
    {
        _session.SetStatus("초상과 이모지 그림을 다시 읽었습니다.");
        RefreshAssets();
    });

    // 프로젝트 밖에서 고른 그림은 기존 파일을 덮지 않고 프로젝트 안에 복사한다.
    internal string ImportPicture(string path)
    {
        if (_project == null) return _session.DocumentRelative(path);
        string folder = Path.Combine(_project, ProjectFolder.AssetsFolderName, ProjectFolder.EmojiPicturesFolderName);
        if (!string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("PNG 파일만 사용할 수 있습니다.");
        string file = Path.GetFullPath(path);
        string target = ProjectFolder.EmojiPictureIn(folder, file);
        if (file == target) return _session.DocumentRelative(target);
        Directory.CreateDirectory(folder);
        if (File.Exists(target))
        {
            if (!File.ReadAllBytes(target).AsSpan().SequenceEqual(File.ReadAllBytes(file)))
                throw new IOException($"같은 이름의 다른 그림이 있습니다. 이름을 바꿔 주세요. {target}");
        }
        else File.Copy(file, target, overwrite: false);
        return _session.DocumentRelative(target);
    }

    private void SelectOnOpen(string? requested)
    {
        var doc = _session.Editor.Document;
        if (requested != null && doc.Motions.Any(m => m.Name == requested))
        {
            SelectMotion(requested);
            return;
        }
        if (Mode == WorkMode.Emoji && doc.Emojis.Count != 0) SwitchWorkMode(WorkMode.Emoji);
        else if (Mode == WorkMode.Clip && doc.Clips.Count != 0) SwitchWorkMode(WorkMode.Clip);
        else if (doc.Motions.Count != 0) { ApplyWorkMode(WorkMode.Motion); RestoreMotion(); }
        else if (doc.Emojis.Count != 0) SwitchWorkMode(WorkMode.Emoji);
        else if (doc.Clips.Count != 0) SwitchWorkMode(WorkMode.Clip);
        if (requested != null) _session.SetStatus($"이 저작본에 '{requested}' 모션이 없습니다.");
    }
}
