using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.App;

public partial class MainWindow
{
    /// <summary>그래프와 도프시트가 같은 선택을 든다 — 한 모델, 두 뷰.</summary>
    private readonly KeySelection _selection = new();

    /// <summary>잠금·뮤트 — 그래프·도프시트·뷰포트가 같은 객체를 든다.</summary>
    private readonly CurveFlags _flags = new();
    private readonly KeyClipboardSlot _clipboard = new();

    /// <summary>선택 키의 노드 따라가기 — 하이어아키·아웃라이너에서 고르면 꺼지고, 모션을 바꾸면 켜진다(설정 아님).</summary>
    private bool _followSelection = true;

    private void ShareEditorModels()
    {
        _graph.ComponentLabel = curve => _dope.Controllers?.EditLabel(curve) ?? $"{ChannelKindLabel.Of(curve.Kind)} {curve.Axis}";
        _graph.TangentPreviewChanged += preview =>
        {
            _viewport.SetTangentPreview(preview);
            RefreshChannelBox();
        };
        _selection.CurrentBlock = () => _viewport.ActiveBlock;
        _graph.Selection = _selection;
        _dope.Selection = _selection;
        _viewport.Selection = _selection;
        _graph.Flags = _flags;
        _dope.Flags = _flags;
        _viewport.Flags = _flags;
        _timeSlider.Flags = _flags;
        _graph.ResolveEditTime = CurrentKeyTime;
        _dope.ResolveEditTime = CurrentKeyTime;
        _graph.Clipboard = _clipboard;
        _dope.Clipboard = _clipboard;
        _timeSlider.Viewport = _viewport;
        _timeSlider.Selection = _selection;
        _timeSlider.Clipboard = _clipboard;
        _rangeSlider.Viewport = _viewport;
    }

    private void WireSelection()
    {
        _selection.Changed += (_, _) =>
        {
            RefreshKeyInspector();
            RefreshSelectedNode();
        };
        _graph.CurvesChanged += (_, _) => RefreshSelectedNode();
        _graph.CurveFocusChanged += (_, _) => RefreshSelectedNode();
        // 그래프가 잠긴 키와 곡선을 선택에서 제외한 뒤 공유 상태를 읽는다.
        _flags.Changed += (_, _) => RefreshSelectedNode();
        _timeline.SelectionChanged += (_, _) =>
        {
            SyncBlockContext();
            RefreshViewportHeader();
            RefreshClipBlockInspector();
            RefreshChannelBox();
        };
    }

    private void SelectViewportNode(string? node)
    {
        _followSelection = false;
        _viewport.SelectedNode = node;
        _viewport.InvalidateVisual();
    }

    private void BindKeyEditors(string? name)
    {
        _followSelection = true;
        _graph.Bind(_session.Editor, name);
        SyncGraphStacked();
        BindDopeSheet(name);
    }

    private void BindMotion(string? name)
    {
        EndTweenDrag();
        string? graphName = GraphMotionFor(name); // 모션이 없고 이모지를 골랐으면 그 타임라인
        BindKeyEditors(graphName);

        // 모션이 없고 클립을 골랐으면 뷰포트(와 그 시계)는 클립의 것이다 — 그래프·도프 시트·타임 슬라이더의 키 틱은 빈다.
        // 이모지를 골랐으면 뷰포트는 그 이모지를 보인다(시계 = 타임라인, 또는 수명).
        if (name is null && SelectedClip is { } clip)
        {
            _viewport.BindClip(_session.Editor, clip);
        }
        else if (name is null && SelectedEmoji is { } emoji)
        {
            _viewport.BindEmoji(_session.Editor, emoji);
            _viewport.EmojiLife = _emojiLifeToggle.IsChecked == true;
        }
        else
        {
            _viewport.Bind(_session.Editor, name);
        }

        _timeSlider.Bind(_session.Editor, graphName);
        RefreshEmojiMarks();
        _timeline.Bind(_session.Editor);
        SyncBlockContext();
        RefreshViewportHeader();
        RefreshSelectedNode();
    }

    /// <summary>
    /// 클립 안에서 고치기(<c>PLAN-clip.md</c> K4b 1단계) — 타임라인에서 고른 모션 블록의 모션을 그래프·도프 시트에 묶는다. 클립은 고른 채로 남고
    /// 뷰포트는 계속 클립 전체를 보이므로, 커브를 고치면 다른 출연자와 함께 바로 보인다. 그래프의 시각은 모션 기준(0부터)이고
    /// 뷰포트 시계와는 블록의 현재 반복 회차 시작 시각만큼 어긋난다. 블록을 안 골랐으면 그래프는 빈다.
    /// 블록을 옮기면 시각 차가, 모션을 바꾸면 묶인 모션이 따라간다. 키 편집은 이 관계를 유지한다.
    /// </summary>
    private void SyncBlockContext()
    {
        if (SelectedClip is null || _viewport.ClipName is null)
        {
            return; // 모션 층 — 그래프는 고른 모션의 것이다(BindMotion)
        }

        ClipBlock? block = CurrentClip is { } clip && _timeline.SelectedBlock is { } at
            && at.Track >= 0 && at.Track < clip.Tracks.Count && at.Index >= 0 && at.Index < clip.Tracks[at.Track].Blocks.Count
                ? clip.Tracks[at.Track].Blocks[at.Index]
                : null;
        string? motion = block is not null && _session.Editor.Document.Find(block.Motion) is not null ? block.Motion : null;
        // 뷰포트도 같은 블록을 본다 — 끌기·채널 박스·S가 그 블록의 모션에 키를 놓는다(2단계).
        _viewport.ClipBlockContext = motion is null ? null : _timeline.SelectedBlock;

        if (_graph.MotionName != motion)
        {
            BindKeyEditors(motion);
            RefreshChannels();
            RefreshMotionInspector();
            RefreshKeyInspector();
        }

        _timeSlider.InvalidateVisual(); // 고치는 블록의 모션의 키 틱

        SynchronizeTime(refreshPanels: false);
    }

    private void RefreshSelectedNode()
    {
        var active = ActiveCurves();
        _dope.ActiveCurves = active;
        _viewport.GuideCurves = active;
        _dope.ReferenceOnly = _graph.Curves.Where(s => !s.Visible && _graph.IsPinned(s.Curve)).Select(s => s.Curve).ToHashSet();
        _dope.InvalidateVisual();

        if (_followSelection || _viewport.SelectedNode is null)
        {
            string? node = _selection.Count > 0 ? _selection.First().Curve.Node
                : active.Count == 1 ? active.First().Node : _graph.Motion?.Channels.FirstOrDefault()?.Node;
            _viewport.SelectedNode = node ?? _viewport.SelectedNode;
        }

        _viewport.InvalidateVisual();
        RefreshChannelBox();
        RefreshChannels();
    }

    private HashSet<CurveRef> ActiveCurves()
    {
        var active = _selection.Select(k => k.Curve).ToHashSet();
        active.UnionWith(_graph.SelectedCurves);
        if (active.Count == 0)
        {
            var shown = _graph.Curves.Where(s => s.Visible).Take(2).ToList();
            if (shown.Count == 1 && !_flags.IsLocked(shown[0].Curve)) active.Add(shown[0].Curve);
        }
        return active;
    }
}
