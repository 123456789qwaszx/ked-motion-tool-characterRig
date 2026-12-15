using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Mt.Authoring.Delivery;

namespace Mt.App;

// 게임 파일 자리(2026-12-09 — 런처로 받은 zip에는 mt가 없다 · ked-launcher 계획 §6.5 G3) — 툴바의 「게임 파일 자리…」가 여는 작은 창.
// 저장할 때 다시 쓸 게임 파일(motions.json · emojis.json)의 자리를 정한다 — 저작본 곁의 <이름>.game.json(GameTargets.Point — mt target과 같은 길).
// 이 툴이 쓴 적 없는 파일이 이미 있는 자리를 고르면 덮어도 되는지 한 번 더 묻는다(「덮어도 된다 — 정하기」) — 게임의 기본 파일을 말없이 덮지 않는다.
// 프로젝트(ked-project.json이 있는 폴더) 안의 저작본이고 자리 파일이 아직 없으면 프로젝트의 자리를 칸에 채워 둔다(2026-12-10 소유자 R2 · R3 —
// ProjectFolder.Suggest). 스스로 정해 적지는 않는다 — 사람이 보고 「정하기」를 누른다(R1).
public partial class MainWindow
{
    private Window? _targetsWindow;
    private readonly TextBox _targetMotions = new() { FontSize = 12, PlaceholderText = "비우면 쓰지 않는다 — 예: <프로젝트>/game/motions.json" };
    private readonly TextBox _targetEmojis = new() { FontSize = 12, PlaceholderText = "비우면 쓰지 않는다 — 예: <프로젝트>/game/emojis.json" };
    private readonly TextBlock _targetsNote = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Goldenrod };
    private readonly Button _targetsSet = new() { Content = "정하기", FontSize = 12 };
    private bool _targetsConfirming;
    private bool _targetsWired;

    /// <summary>테스트 손잡이 — 창을 연다(이미 열려 있으면 앞으로).</summary>
    internal void OpenGameTargetsFromForm() => OpenGameTargets();

    /// <summary>테스트 손잡이 — 창이 열려 있는가.</summary>
    internal bool GameTargetsOpen => _targetsWindow is not null;

    /// <summary>테스트 손잡이 — 창(장면을 그림으로 뽑는다).</summary>
    internal Window? GameTargetsWindow => _targetsWindow;

    /// <summary>테스트 손잡이 — 칸을 채운다(빈 글은 그 자리를 걷는다).</summary>
    internal void FillGameTargetsFromForm(string motions, string emojis)
    {
        _targetMotions.Text = motions;
        _targetEmojis.Text = emojis;
    }

    /// <summary>테스트 손잡이 — 칸 · 알림 · 단추의 글.</summary>
    internal (string Motions, string Emojis, string Note, string Button) GameTargetsFormState
        => (_targetMotions.Text ?? "", _targetEmojis.Text ?? "", _targetsNote.Text ?? "", _targetsSet.Content as string ?? "");

    /// <summary>테스트 손잡이 — 「정하기」. 정했으면 null, 아니면 창에 선 알림.</summary>
    internal string? SetGameTargetsFromForm() => SetGameTargets();

    private void OpenGameTargets()
    {
        if (_targetsWindow is not null)
        {
            _targetsWindow.Activate();
            return;
        }

        if (!_targetsWired)
        {
            _targetsWired = true;
            _targetsSet.Click += (_, _) => SetGameTargets();
            // 칸을 고치면 「덮어도 된다」는 처음으로 — TextChanged는 뒤에 붙어 오므로(채운 뒤 세운 알림을 지운다) 값이 바뀌는 그 자리에서 본다.
            foreach (TextBox box in new[] { _targetMotions, _targetEmojis })
            {
                box.PropertyChanged += (_, e) =>
                {
                    if (e.Property == TextBox.TextProperty)
                    {
                        ResetTargetsConfirm();
                    }
                };
            }
        }

        string? document = _session.DocumentPath;
        GameTargets? now = null;
        string? unread = null;

        try
        {
            now = document is null ? null : GameTargets.Load(document);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or System.Text.Json.JsonException or InvalidOperationException)
        {
            unread = $"자리 파일을 읽지 못했다 — {exception.Message}. 그 파일을 고치거나 지운 뒤 다시 연다";
        }

        // 자리 파일이 아직 없을 때만 프로젝트의 자리를 채운다 — 자리 파일이 있으면 빈 칸은 사람이 일부러 걷은 것이다(R4와 같은 금).
        SuggestedTargets? suggested = document is not null && unread is null && now is null ? ProjectFolder.Suggest(document) : null;

        _targetMotions.Text = document is not null && now?.Motions is { } motions ? GameTargets.Resolve(document, motions) : suggested?.Motions ?? "";
        _targetEmojis.Text = document is not null && now?.Emojis is { } emojis ? GameTargets.Resolve(document, emojis) : suggested?.Emojis ?? "";
        ResetTargetsConfirm();
        _targetsNote.Text = document is null ? "저작본을 먼저 저장한다(다른 이름으로…) — 자리는 저작본 곁의 파일에 적힌다"
            : unread ?? (suggested is not null ? "프로젝트의 자리를 채웠다 — 맞으면 「정하기」" : "");
        _targetsSet.IsEnabled = document is not null;

        Button close = new() { Content = "닫기", FontSize = 12 };
        close.Click += (_, _) => _targetsWindow?.Close();

        Grid rows = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        AddTargetRow(rows, 0, "motions.json", _targetMotions, GameDelivery.MotionsKind);
        AddTargetRow(rows, 1, "emojis.json", _targetEmojis, GameDelivery.EmojisKind);

        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { _targetsSet, close } };
        StackPanel panel = new()
        {
            Margin = new Thickness(14),
            Spacing = 10,
            Children =
            {
                new TextBlock
                {
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Text = "저장할 때마다 이 저작본을 게임 파일로 다시 쓴다 — 켜 둔 플레이어는 저장 한 번으로 지금 줄을 다시 튼다. " +
                           "보통은 프로젝트(ked-project.json이 있는 폴더)의 game/ 안이다 — 프로젝트 안의 저작본이면 그 자리를 채워 두니 맞으면 「정하기」만 누른다. " +
                           "그 밖의 자리(유니티 프로젝트 안 등)도 고를 수 있다.",
                },
                rows,
                new TextBlock
                {
                    FontSize = 11,
                    Opacity = 0.7,
                    TextWrapping = TextWrapping.Wrap,
                    Text = "자리는 저작본 곁의 <이름>.game.json에 저작본에서 본 상대 경로로 적힌다. 이 툴이 쓴 적 없는 파일이 있는 자리는 덮어도 되는지 한 번 더 묻는다.",
                },
                _targetsNote,
                buttons,
            },
        };

        var window = new Window { Title = "게임 파일 자리", Width = 640, Height = 360, Content = panel };
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                window.Close();
            }
        };
        window.Closed += (_, _) =>
        {
            // 칸들은 창보다 오래 산다 — 다음에 열 때 다시 쓰도록 떼어 둔다.
            buttons.Children.Clear();
            rows.Children.Clear();
            panel.Children.Clear();
            _targetsWindow = null;
        };
        _targetsWindow = window;
        window.Show();
    }

    private void AddTargetRow(Grid rows, int row, string label, TextBox box, string kind)
    {
        TextBlock caption = new() { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 3) };
        Button find = new() { Content = "찾기…", FontSize = 12, Margin = new Thickness(8, 3, 0, 3) };
        box.Margin = new Thickness(0, 3);
        find.Click += async (_, _) =>
        {
            string? path = await PickSaveAsync($"{label}의 자리 — 보통 프로젝트의 game/ 안", label, new FilePickerFileType(label) { Patterns = ["*.json"] });

            if (path is not null)
            {
                box.Text = path;
            }
        };
        ToolTip.SetTip(find, kind == GameDelivery.MotionsKind ? "캐릭터 모션을 쓸 파일" : "이모지를 쓸 파일");

        Grid.SetRow(caption, row);
        Grid.SetRow(box, row);
        Grid.SetRow(find, row);
        Grid.SetColumn(box, 1);
        Grid.SetColumn(find, 2);
        rows.Children.Add(caption);
        rows.Children.Add(box);
        rows.Children.Add(find);
    }

    private void ResetTargetsConfirm()
    {
        _targetsConfirming = false;
        _targetsSet.Content = "정하기";
        _targetsNote.Text = "";
    }

    private string? SetGameTargets()
    {
        if (_session.DocumentPath is not { } document)
        {
            return TargetsNote("저작본을 먼저 저장한다(다른 이름으로…) — 자리는 저작본 곁의 파일에 적힌다");
        }

        try
        {
            // 상대 경로는 저작본에서 본 것으로 읽는다 — 자리 파일에 적히는 꼴과 같다.
            string motions = Absolute(document, _targetMotions.Text);
            string emojis = Absolute(document, _targetEmojis.Text);

            foreach (string target in new[] { motions, emojis }.Where(t => t.Length > 0))
            {
                // 프로젝트의 game/ 안이면 없는 폴더도 받는다 — 저장할 때 만든다(R6 · GameDelivery).
                if (Path.GetDirectoryName(target) is { } folder && !Directory.Exists(folder) && !ProjectFolder.IsInGameFolder(target))
                {
                    return TargetsNote($"폴더가 없다 — {folder}");
                }
            }

            List<string> foreign = [];

            if (motions.Length > 0 && GameTargets.HasForeignFile(document, GameDelivery.MotionsKind, motions))
            {
                foreign.Add(Path.GetFileName(motions));
            }

            if (emojis.Length > 0 && GameTargets.HasForeignFile(document, GameDelivery.EmojisKind, emojis))
            {
                foreign.Add(Path.GetFileName(emojis));
            }

            if (foreign.Count > 0 && !_targetsConfirming)
            {
                _targetsConfirming = true;
                _targetsSet.Content = "덮어도 된다 — 정하기";
                return TargetsNote($"이미 있는 파일이다 — {string.Join(" · ", foreign)}. 이 툴이 쓴 것이 아니라서, 정하면 다음 저장 때 이 저작본의 것으로 덮는다" +
                                   "(원래 내용은 사라진다). 맞으면 한 번 더 누른다");
            }

            GameTargets targets = GameTargets.Point(document, motions, emojis, adoptExisting: _targetsConfirming);
            _session.ResetDelivery();
            _targetsWindow?.Close();

            string where = string.Join(" · ", new[] { targets.Motions, targets.Emojis }.OfType<string>().Select(t => Path.GetFileName(t)));
            _session.SetStatus(where.Length == 0
                ? "게임 파일 자리를 모두 걷었다 — 저장해도 게임 파일은 쓰지 않는다"
                : $"게임 파일 자리를 정했다 — 저장(Ctrl+S)하면 거기에 쓴다: {where}");
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException
                                              or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return TargetsNote($"정하지 못했다 — {exception.Message}");
        }
    }

    private static string Absolute(string document, string? text)
        => (text ?? "").Trim() is { Length: > 0 } trimmed ? GameTargets.Resolve(document, trimmed) : "";

    private string TargetsNote(string text)
    {
        _targetsNote.Text = text;
        return text;
    }
}
