using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ked.Presentation.Core;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;
using Mt.Authoring.Rig;

namespace Mt.App.Views;

/// <summary>
/// 모션, 연출 클립, 이모지가 공유하는 뷰포트. 재생 시계와 편집 시각은 Playback에서 관리한다.
/// Pose와 EmojiPose가 평가한 트리를 Render에서 화면에 그린다.
/// 타임 슬라이더는 따로(<see cref="TimeSliderView"/>)다. 재생 토글은 전역 Alt+`(셸), Home/End 처음/끝.
/// <b>포즈 들고 스크럽</b>(마야 MMB 드래그): <see cref="HoldScrubTo"/>로 시각을 옮겨도 보이는 포즈는 그대로라 S로 그 포즈를 다른 프레임에 키한다.
/// </summary>
public sealed partial class ViewportView : Control
{
    private const double Pad = 8;

    private MotionEditor? _editor;
    private string? _motionName;
    private string? _clipName;
    private string? _lastClipName; // 모션을 열었다 돌아와도 같은 클립이면 끈 배역이 남는다
    private RigSchemaFile? _rig;
    private DepthTuningFile? _depth;
    private FocusTuningFile? _focus;
    // 무대 뼈대(PresentataionUIRoot). 리그가 있으면 내장 뼈대를 쓴다 — 카메라·패럴랙스가 이 트리에 들어간다.
    private RigSchemaRigDto? _stage;
    private readonly Dictionary<string, Bitmap?> _portraits = new();
    private string? _selectedObjectId;
    internal MotionPlay? ComparisonPlay { get; init; }
    internal bool ContextInHeader { get; set; }
    internal bool HideGuidesWhilePlaying { get; set; }
    public bool CleanPreview
    {
        get => field || (HideGuidesWhilePlaying && IsPlaying);
        set;
    }
    public int PendingAxisCount => _pending.Values.Sum(axes => axes.Count);
    public bool ShowNodeNames { get; set; }
    public bool ShowGrid { get; set; } = true;
    private Vec2 _stageSize = BaseResolutionFile.Default;
    private KeySelection _selection = new();
    private CurveFlags _flags = new();

    /// <summary>뮤트된 성분은 재생에서 뺀다(시작값 그대로). 그래프·도프시트와 같은 객체.</summary>
    public CurveFlags Flags
    {
        get => _flags;
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            if (ReferenceEquals(_flags, value))
            {
                return;
            }

            _flags.Changed -= OnFlagsChanged;
            _flags = value;
            _flags.Changed += OnFlagsChanged;
            OnFlagsChanged(this, EventArgs.Empty);
        }
    }

    private void OnFlagsChanged(object? sender, EventArgs e)
    {
        CancelInteraction();
        _trailMotion = null;
        InvalidateVisual();
    }

    private enum Drag { None, MoveFree, MoveX, MoveY, Rotate, ScaleFree, ScaleX, ScaleY }

    private Drag _drag = Drag.None;

    private const double GizmoArm = 60;
    private const double GizmoHit = 9;

    // 키로 아직 안 들어간 포즈(마야: 키 없이 바꾼 값). 시각이 바뀌면 버린다.
    private readonly Dictionary<string, RectNodeState> _overrides = new();
    private readonly Dictionary<(string Node, ChannelKind Kind), HashSet<Axis>> _pending = new();

    // 들고 있는 포즈(마야 MMB 스크럽). 시각이 바뀌어도 이것을 보여 주고, S가 이것을 키한다.
    private RectNodeTree? _held;
    private bool _holdScrub;

    // 드래그 미리보기는 놓기 전까지 미확정 포즈와 이력에 들어가지 않는다.
    private RectNodeState? _dragPose;
    private Vec2 _dragStartRoot;
    private Vec2 _dragPivotRoot;
    private Point _dragPointer;
    private Point _dragStartControl;
    private Vec2 _dragScaleDirection;
    private RectNodeState _dragStartState;

    private readonly PointerDrag _interaction;

    public bool CancelInteraction() => _interaction.Cancel();

    private void ResetDrag()
    {
        _panning = false;
        _dragPose = null;
        CancelEmojiPress();
        _drag = Drag.None;
        InvalidateVisual();
    }

    public ViewportView()
    {
        _interaction = new PointerDrag(this, ResetDrag);
        MinHeight = 120;
        ClipToBounds = true;
        Focusable = true;
        _timer.Tick += OnTick;
        _selection.Changed += OnSelectionChanged;
        _flags.Changed += OnFlagsChanged;
    }

    /// <summary>키 없이 바꾼 포즈가 생기거나 사라졌다(S로 키를 놓거나 시각이 바뀌면 사라진다).</summary>
    public event EventHandler? PendingChanged;

    /// <summary>매니퓰레이터·S·Auto Key로 키가 들어갔다.</summary>
    public event EventHandler? PoseKeyed;

    private ManipulatorMode _manipulator = ManipulatorMode.Move;

    /// <summary>지금 도구 — 선택(Q) · 이동(W) · 회전(E) · 크기(R). 캐릭터의 컨트롤러와 이모지의 그림이 함께 쓴다.</summary>
    public ManipulatorMode Manipulator
    {
        get => _manipulator;
        set
        {
            if (_manipulator != value)
            {
                CancelInteraction();
                _manipulator = value;
                ManipulatorChanged?.Invoke(this, EventArgs.Empty);
                InvalidateVisual();
            }
        }
    }

    /// <summary>도구가 바뀌었다(단축키든 단추든).</summary>
    public event EventHandler? ManipulatorChanged;

    // 보기 변환(네비게이션): 무대를 컨트롤에 맞춘 배율 × ViewZoom, 가운데에서 ViewPan만큼. 씬 데이터가 아니라 화면뿐이다.
    private double _viewZoom = 1;
    private Vector _viewPan;
    private bool _panning;
    private Point _panPointerStart;
    private Vector _panStart;

    public const double MinViewZoom = 0.2;
    public const double MaxViewZoom = 10;

    /// <summary>보기 배율 — 1 = 무대가 컨트롤에 맞는다(레터박스). 휠이 커서를 축으로 바꾼다.</summary>
    public double ViewZoom => _viewZoom;

    /// <summary>보기 이동(컨트롤 픽셀) — MMB 드래그.</summary>
    public Vector ViewPan => _viewPan;

    /// <summary>보기 맞춤 — 배율 1, 이동 0. F는 이모지를 보고 있으면 <see cref="FrameEmoji"/>.</summary>
    public void ResetView()
    {
        _viewZoom = 1;
        _viewPan = default;
        InvalidateVisual();
    }

    /// <summary>커서 아래의 루트 점이 제자리에 있도록 배율을 바꾼다(그래프 편집기 휠과 같은 관습).</summary>
    public void ZoomViewAt(Point anchor, double factor)
    {
        double next = Math.Clamp(_viewZoom * factor, MinViewZoom, MaxViewZoom);

        if (Math.Abs(next - _viewZoom) < 1e-9)
        {
            return;
        }

        Vec2 under = ToRoot(anchor);
        _viewZoom = next;
        Point moved = ToControl(under);
        _viewPan = new Vector(_viewPan.X + anchor.X - moved.X, _viewPan.Y + anchor.Y - moved.Y);
        InvalidateVisual();
    }

    /// <summary>켜져 있으면 매니퓰레이터를 놓는 순간 키가 들어간다. 꺼져 있으면 S를 누를 때까지 "키 없는 포즈"다.</summary>
    public bool AutoKey { get; set; }

    /// <summary>새 키의 탄젠트 모드(설정).</summary>
    public TangentMode DefaultTangent { get; set; } = TangentMode.Auto;

    public bool SnapEnabled { get; set; } = true;

    public double SnapStep { get; set; } = TimeSnap.DefaultStep;

    public bool HasPending => _pending.Count > 0 || _held is not null;

    /// <summary>포즈를 들고 있는가(MMB 스크럽 뒤). S가 모든 채널에 그 포즈를 키한다.</summary>
    public bool IsHoldingPose => _held is not null;

    /// <summary>매니퓰레이터를 둘 수 있는 노드들 — 덤프의 노드 중 __root·키잉 금지 노드를 뺀 것.</summary>
    public IReadOnlyList<string> NodeChoices
    {
        get
        {
            if (_rig is null || SelectedObject is not { } o || !_rig.TryGetRig(o.Rig, out RigSchemaRigDto dto))
            {
                return Array.Empty<string>();
            }

            return dto.nodes.Select(n => n.id).Where(k => k != RigSchemaLoader.RootKey && !MotionRules.ForbiddenNodes.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        }
    }

    // ── 씬·오브젝트 ───────────────────────────────────────────────────

    /// <summary>뷰포트가 보여 주는 씬 — 문서의 활성 씬. 클립을 보는 중이면 그 클립의 시작 씬.</summary>
    public SceneAsset? Scene => _editor is null
        ? null
        : ShownClip is { } clip ? ClipPreview.SceneOf(_editor.Document, clip) ?? _editor.Document.ActiveSceneAsset : _editor.Document.ActiveSceneAsset;

    public IReadOnlyList<SceneObject> SceneObjects => Scene?.Objects ?? (IReadOnlyList<SceneObject>)Array.Empty<SceneObject>();

    /// <summary>선택 오브젝트 — 매니퓰레이터·모션 미리보기·초상 바꾸기의 대상.</summary>
    public string? SelectedObjectId
    {
        get => _selectedObjectId;
        set
        {
            if (_selectedObjectId == value)
            {
                return;
            }

            _trailMotion = null;
            DiscardPending();
            _selectedObjectId = value;
            ObjectSelected?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }
    }

    public SceneObject? SelectedObject => _selectedObjectId is null ? null : Scene?.Find(_selectedObjectId);

    /// <summary>
    /// 포즈를 잡는 오브젝트의 노드 키 접두사("c1/"). 보통은 선택 오브젝트이고, 클립 안에서 블록을 고치는 중이면 그 블록의 배역을 맡은 오브젝트다
    /// (뷰포트에서 다른 오브젝트를 눌러도 키는 그 블록의 캐릭터에 놓인다). 오브젝트가 없으면 빈 문자열.
    /// </summary>
    private string Prefix => ContextActor?.Prefix ?? SelectedObject?.Prefix ?? "";

    // ── 클립 안에서 블록의 모션을 고친다(PLAN-clip.md K4b 2단계) ─────────

    private (int Track, int Index)? _contextBlock;

    /// <summary>
    /// 클립을 보는 중에 포즈를 잡을 블록(타임라인에서 고른 모션 블록). 끌기·채널 박스·S가 그 블록의 모션에 키를 놓는다 —
    /// 시각은 클립 시각 − 블록의 시작, 재생 기준은 블록의 것, 시작값은 "이 블록이 얹히기 전의 상태"다. null이면 클립 층에서는 포즈를 잡지 않는다.
    /// </summary>
    public (int Track, int Index)? ClipBlockContext
    {
        get => _contextBlock;
        set
        {
            if (_contextBlock == value)
            {
                return;
            }

            DiscardPending(); // 다른 블록의 키 없는 포즈를 들고 넘어가지 않는다
            _contextBlock = value;

            if (ContextActor is { } actor)
            {
                SelectedObjectId = actor.Id;
            }

            PendingChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }
    }

    /// <summary>문맥의 블록 — 클립을 보는 중이고, 그 자리에 블록이 있고, 꺼지지 않았을 때만.</summary>
    private (ClipTrack Track, ClipBlock Block)? ContextEntry
    {
        get
        {
            if (_motionName is not null || ShownClip is not { } clip || _contextBlock is not { } at
                || at.Track < 0 || at.Track >= clip.Tracks.Count || at.Index < 0 || at.Index >= clip.Tracks[at.Track].Blocks.Count)
            {
                return null;
            }

            ClipTrack track = clip.Tracks[at.Track];
            ClipBlock block = track.Blocks[at.Index];
            return !block.IsMuted && !IsClipTrackMuted(track) ? (track, block) : null;
        }
    }

    private SceneObject? ContextActor
        => _editor is not null && ShownClip is { } clip && ContextEntry is { } entry ? ClipPreview.ObjectOf(_editor.Document, clip, entry.Track) : null;

    /// <summary>선택 노드의 트리 키(접두사 포함).</summary>
    private string? SelectedKey => SelectedNode is null ? null : Prefix + SelectedNode;

    /// <summary>오브젝트를 골랐다.</summary>
    public event EventHandler? ObjectSelected;

    /// <summary>이 오브젝트에 지금 모션을 입혀 볼 수 있나(rigKind가 같거나 채널 노드가 전부 있으면).</summary>
    public bool CanWear(SceneObject o) => _rig is not null && Motion is { } motion && ScenePreview.CanWear(_rig, o, motion);

    /// <summary>오브젝트의 그림(초상) 사각형 — 루트 공간. 그림 노드가 없는 리그면 루트 rect. 트리가 없으면 null.</summary>
    public Quad? ObjectQuad(string objectId)
    {
        RectNodeTree? pose = PoseAt(Time);
        SceneObject? o = Scene?.Find(objectId);

        if (pose is null || o is null)
        {
            return null;
        }

        return QuadOf(pose, o);
    }

    /// <summary>포즈 위의 오브젝트 사각형(루트 공간) — 초상이 있으면 보이는 그림, 없으면 루트 rect.</summary>
    private Quad? QuadOf(RectNodeTree pose, SceneObject o)
    {
        string? image = ScenePreview.ImageKeyOf(pose, o);
        return image is not null
            ? PortraitLayout.VisualQuad(pose, image, AspectOf(o))
            : pose.Contains(ScenePreview.RootKeyOf(o)) ? PortraitLayout.RectQuad(pose, ScenePreview.RootKeyOf(o)) : null;
    }

    private float AspectOf(SceneObject o)
        => _portraits.TryGetValue(o.Id, out Bitmap? bitmap) && bitmap is { PixelSize: { Width: > 0, Height: > 0 } }
            ? bitmap.PixelSize.Width / (float)bitmap.PixelSize.Height
            : PortraitLayout.PlaceholderAspect;

    private double SnapTime(double seconds) => SnapEnabled ? TimeSnap.Snap(seconds, SnapStep) : seconds;

    /// <summary>매니퓰레이터 중심(컨트롤 좌표). 테스트가 쓴다.</summary>
    public Point? GizmoCenter()
    {
        RectNodeTree? pose = CurrentPose();

        if (pose is null || SelectedKey is not { } key || !pose.Contains(key))
        {
            return null;
        }

        return ToControl(GizmoAnchor(pose, key));
    }

    /// <summary>
    /// 매니퓰레이터가 서는 점(루트 공간) — 노드의 원점. 원점이 오브젝트 그림 밖이면(화면 크기 스트레치 노드의 pivot —
    /// 발 기준 회전의 SwayPivot은 rect 아래 끝이라 무대 밖으로 나간다) 그림 가운데에 둔다. 손잡이는 늘 보이는 곳에 있어야 한다.
    /// </summary>
    private Vec2 GizmoAnchor(RectNodeTree pose, string key)
    {
        Vec2 origin = pose.TransformPoint(key, Vec3.Zero).XY;

        if (SelectedObject is not { } o || QuadOf(pose, o) is not { } quad)
        {
            return origin;
        }

        float minX = Math.Min(Math.Min(quad.BottomLeft.X, quad.BottomRight.X), Math.Min(quad.TopLeft.X, quad.TopRight.X));
        float maxX = Math.Max(Math.Max(quad.BottomLeft.X, quad.BottomRight.X), Math.Max(quad.TopLeft.X, quad.TopRight.X));
        float minY = Math.Min(Math.Min(quad.BottomLeft.Y, quad.BottomRight.Y), Math.Min(quad.TopLeft.Y, quad.TopRight.Y));
        float maxY = Math.Max(Math.Max(quad.BottomLeft.Y, quad.BottomRight.Y), Math.Max(quad.TopLeft.Y, quad.TopRight.Y));
        bool inside = origin.X >= minX && origin.X <= maxX && origin.Y >= minY && origin.Y <= maxY;
        return inside ? origin : quad.Center;
    }

    /// <summary>
    /// Set Key(S). 키 없는 포즈가 있으면 그것을 키로. 없으면 선택 노드의 있는 채널·성분을 지금 포즈 값으로 키(홀드 키).
    /// </summary>
    public void SetKey()
    {
        CancelInteraction();
        // 이모지를 보는 중이면 그 대상의 지금 값을 키한다(ViewportView.Emoji).
        if (ShownEmoji is not null)
        {
            KeyEmojiTarget();
            return;
        }

        MotionAsset? motion = EditMotion;

        if (_editor is null || motion is null)
        {
            return;
        }

        // 조작 하나 — 되돌리기 한 칸(성분·노드가 여럿이어도). 되돌리면 키 확정 직전의 키 없는 포즈로.
        AsOneEdit(() => SetKeyCore(motion));
    }

    private void SetKeyCore(MotionAsset motion)
    {
        if (_held is not null)
        {
            KeyHeldPose(motion);
            return;
        }

        if (_pending.Count > 0)
        {
            foreach (((string node, ChannelKind kind), HashSet<Axis> axes) in _pending.ToList())
            {
                KeyNow(node, kind, axes.ToList());
            }

            return;
        }

        if (SelectedNode is null)
        {
            return;
        }

        foreach (ChannelAsset channel in motion.Channels.Where(c => c.Node == SelectedNode).ToList())
        {
            var axes = new List<Axis>();

            foreach (Axis axis in new[] { Axis.X, Axis.Y, Axis.Z })
            {
                if (channel.Get(axis) is not null)
                {
                    axes.Add(axis);
                }
            }

            if (axes.Count > 0)
            {
                KeyNow(channel.Node, channel.Kind, axes);
            }
        }
    }

    /// <summary>들고 있는 포즈를 모든 채널의 있는 성분에 한 조작으로 키(마야: MMB로 옮긴 뒤 S).</summary>
    private void KeyHeldPose(MotionAsset motion)
    {
        RectNodeTree? pose = _held;

        if (_editor is null || _template is null || pose is null)
        {
            ClearPending();
            return;
        }

        var items = new List<(string, ChannelKind, IReadOnlyList<(Axis, float)>)>();

        foreach (ChannelAsset channel in motion.Channels)
        {
            string key = Prefix + channel.Node;

            if (!pose.Contains(key))
            {
                continue;
            }

            RectNodeState start = StartStateOf(key);
            RectNodeState posed = pose.GetState(key);
            var values = new List<(Axis, float)>();

            foreach (Axis axis in new[] { Axis.X, Axis.Y, Axis.Z })
            {
                if (channel.Get(axis) is not null && !_flags.IsLocked(new(channel.Node, channel.Kind, axis)))
                {
                    values.Add((axis, PoseEdit.KeyValueFor(channel.Kind, EditModeOf(motion), PoseEdit.Component(channel.Kind, start, axis), PoseEdit.Component(channel.Kind, posed, axis))));
                }
            }

            if (values.Count > 0) items.Add((channel.Node, channel.Kind, values));
        }

        if (items.Count == 0) return;
        float time = (float)Math.Max(0, SnapTime(EditTime));
        ClearPending();
        _editor.KeyPose(motion.Name, time, items, DefaultTangent);
        PoseKeyed?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>지금 포즈의 값으로 키를 놓는다 — 시작값은 덤프(템플릿), 키 값은 모션의 재생 기준(relative/absolute)를 따른다.</summary>
    private void KeyNow(string node, ChannelKind kind, IReadOnlyList<Axis> axes)
    {
        axes = axes.Where(axis => !_flags.IsLocked(new(node, kind, axis))).ToArray();
        MotionAsset? motion = EditMotion;
        RectNodeTree? pose = CurrentPose();

        string key = Prefix + node;

        if (_editor is null || motion is null || _template is null || pose is null || !pose.Contains(key) || axes.Count == 0)
        {
            return;
        }

        MotionChannelMode mode = EditModeOf(motion);
        RectNodeState start = StartStateOf(key);
        RectNodeState posed = pose.GetState(key);
        var values = new List<(Axis, float)>();

        foreach (Axis axis in axes)
        {
            values.Add((axis, PoseEdit.KeyValueFor(kind, mode, PoseEdit.Component(kind, start, axis), PoseEdit.Component(kind, posed, axis))));
        }

        foreach (Axis axis in axes) RemovePendingAxis(new(node, kind, axis));
        _editor.KeyComponents(motion.Name, node, kind, (float)Math.Max(0, SnapTime(EditTime)), values, DefaultTangent);
        PendingChanged?.Invoke(this, EventArgs.Empty);
        PoseKeyed?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>선택 키를 띠에 보이려고 든다. 그래프·도프시트와 같은 객체를 꽂는다.</summary>
    public KeySelection Selection
    {
        get => _selection;
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            if (ReferenceEquals(_selection, value))
            {
                return;
            }

            _selection.Changed -= OnSelectionChanged;
            _selection = value;
            _selection.Changed += OnSelectionChanged;
            InvalidateVisual();
        }
    }

    private void OnSelectionChanged(object? sender, EventArgs e) => InvalidateVisual();

    /// <summary>축을 그릴 노드. null이면 안 그린다.</summary>
    public string? SelectedNode
    {
        get;
        set
        {
            if (field != value) CancelInteraction();
            field = value;
        }
    }

    public Vec2 StageSize
    {
        get => _stageSize;
        set
        {
            _stageSize = value.X > 0 && value.Y > 0 ? value : BaseResolutionFile.Default;
            InvalidateVisual();
        }
    }

    public string? MotionName => _motionName;

    public MotionAsset? Motion => _editor is not null && _motionName is not null ? _editor.Document.Find(_motionName) : null;

    /// <summary>보고 있는 연출 클립의 이름(<see cref="BindClip"/>). 모션을 묶으면 비워진다 — 시간의 주인은 둘 중 하나다.</summary>
    public string? ClipName => _clipName;

    private readonly HashSet<string> _mutedClipRoles = new(StringComparer.Ordinal);

    /// <summary>배역 끄기가 바뀌었다 — 타임라인이 다시 그린다.</summary>
    public event EventHandler? ClipMuteChanged;

    /// <summary>
    /// 끈 배역인가 — 그 배역의 블록은 미리보기에서 빠진다(마야의 뮤트). 보기 상태라 문서·되돌리기·산출물에 없고,
    /// 다른 클립을 묶으면 비워진다.
    /// </summary>
    public bool IsClipRoleMuted(string role) => _mutedClipRoles.Contains(role);

    public bool IsClipTrackMuted(ClipTrack track) => track is not null && _mutedClipRoles.Contains(track.Role);

    public void SetClipRoleMuted(string role, bool muted)
    {
        if (muted ? _mutedClipRoles.Add(role) : _mutedClipRoles.Remove(role))
        {
            ClipMuteChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }
    }

    /// <summary>끈 배역을 다 켠다 — 문서를 갈아 끼웠을 때.</summary>
    public void ClearClipMutes()
    {
        _lastClipName = null;

        if (_mutedClipRoles.Count > 0)
        {
            _mutedClipRoles.Clear();
            ClipMuteChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }
    }

    /// <summary>씬으로 세운 시작 상태의 트리(읽기 전용으로 쓴다) — 굽기가 표본을 뜨는 바탕.</summary>
    public RectNodeTree? TemplateTree => _template;

    public ClipAsset? ShownClip => _editor is not null && _clipName is not null ? _editor.Document.FindClip(_clipName) : null;

    public bool HasRig => _template is not null;

    /// <summary>선택 오브젝트의 초상 종횡비(없으면 자리표시).</summary>
    public float Aspect => SelectedObject is { } o ? AspectOf(o) : PortraitLayout.PlaceholderAspect;

    // ── 바인딩 ────────────────────────────────────────────────────────

    public void Bind(MotionEditor? editor, string? motionName)
        => BindContent(editor, motionName);

    /// <summary>연출 클립은 무대 시각으로 재생한다. 고른 블록은 ClipBlockContext로 지정한다.</summary>
    public void BindClip(MotionEditor? editor, string? clipName)
        => BindContent(editor, null, clipName: clipName);

    // 모션·클립·이모지를 먼저 결정하고, 새 시계와 씬이 준비되면 한 번만 알린다.
    private void BindContent(MotionEditor? editor, string? motionName, string? clipName = null, string? emojiName = null)
    {
        CancelInteraction();
        bool sameClip = ReferenceEquals(_editor, editor) && _lastClipName == clipName;
        if (ReferenceEquals(_editor, editor))
        {
            DiscardPending(); // 같은 문서에서 모션을 바꾸는 것 — 버린 포즈도 이력에
        }
        else
        {
            ClearPending(); // 문서가 갈렸다 — 이전 문서의 포즈·이력은 남지 않는다
        }

        if (_editor is not null)
        {
            _editor.Changed -= OnEditorChanged;
        }

        _editor = editor;
        _previewCache = editor is null ? null : new MotionPreviewCache(editor);
        _motionName = motionName;
        _clipName = clipName;
        bool clearMutes = clipName is not null && !sameClip && _mutedClipRoles.Count > 0;
        if (clearMutes) _mutedClipRoles.Clear();
        _lastClipName = clipName ?? _lastClipName;

        // 이모지에 맞춘 보기는 이모지를 놓으면 무대 맞춤으로 돌아온다(이모지로 다시 묶으면 BindEmoji가 정한다).
        if (_emojiName is not null && (motionName is null || !EmojiAsset.IsTimelineName(motionName, out _)))
        {
            ResetView();
        }

        _emojiName = emojiName;
        CancelEmojiPress();
        _contextBlock = null;

        if (_editor is not null)
        {
            _editor.Changed += OnEditorChanged;
        }

        StopClock();
        SyncDuration();
        PickSelectedObject();
        RebuildTemplate();
        if (clearMutes) ClipMuteChanged?.Invoke(this, EventArgs.Empty);
        PlayStateChanged?.Invoke(this, EventArgs.Empty);
        TimeChanged?.Invoke(this, EventArgs.Empty);
        PendingChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    public void SetRig(RigSchemaFile? rig)
    {
        CancelInteraction();
        _rig = rig;
        _emojiFrame = null;
        _stage = rig is null ? null : BuiltinTuning.StageRig;
        PickSelectedObject();
        RebuildTemplate();
        InvalidateVisual();
    }

    /// <summary>카메라가 트리(뼈대의 Zoom/Pan 노드)에 들어가 있나. 뼈대가 없으면 보기 변환으로 입힌다(같은 식).</summary>
    public bool CameraInTree => _stage is not null;

    /// <summary>presets/depth.json — 레이어를 깊이(DepthOffset·DepthScale)로. null이면 레이어는 그리는 순서만.</summary>
    public void SetDepth(DepthTuningFile? depth)
    {
        _depth = depth;
        RebuildTemplate();
        InvalidateVisual();
    }

    /// <summary>presets/focus.json — focus 오프셋(base + bust)이 깊이·place 폴드에 들어간다.</summary>
    public void SetFocus(FocusTuningFile? focus)
    {
        _focus = focus;
        RebuildTemplate();
        InvalidateVisual();
    }

    /// <summary>씬 카메라(보기 전용) 배율 — 코어 규약 zoom 1당 +0.05.</summary>
    public float CameraScale => ShotIntentMath.EvaluateCameraScale(Scene?.Camera.Zoom ?? 0f);

    private Vec2 CameraPan => Scene is { } scene ? new Vec2(scene.Camera.PanX, scene.Camera.PanY) : Vec2.Zero;

    /// <summary>루트 공간 → 컨트롤 좌표(카메라 적용). 테스트가 쓴다.</summary>
    public Point ToScreen(Vec2 root) => ToControl(root);

    /// <summary>오브젝트의 초상 비트맵. 종횡비는 비트맵에서 온다.</summary>
    public void SetPortrait(string objectId, Bitmap? portrait)
    {
        ArgumentNullException.ThrowIfNull(objectId);
        _portraits[objectId] = portrait;
        RebuildTemplate();
        InvalidateVisual();
    }

    private bool HasPortrait(SceneObject o) => _portraits.TryGetValue(o.Id, out Bitmap? portrait) && portrait is not null;

    public void ClearPortraits()
    {
        _portraits.Clear();
        RebuildTemplate();
        InvalidateVisual();
    }

    private void OnEditorChanged(object? sender, MotionChangedEventArgs e)
    {
        if (!e.Affects(_motionName) && !(ShownClip is { } clip &&
            clip.Tracks.Any(t => t.Blocks.Any(b => e.Affects(b.Motion))))) return;
        CancelInteraction();
        _trailMotion = null;
        if (HasPending && _pendingTarget != CurrentTarget()) ClearPending();
        double before = Time;
        SyncDuration();

        if (e.Kind != MotionChangeKind.Keys)
        {
            PickSelectedObject();
            RebuildTemplate();
        }

        NotifyClockMove(before);
        InvalidateVisual();
    }

    /// <summary>선택 오브젝트가 없거나 씬에서 사라졌으면 — 모션을 입을 수 있는 첫 오브젝트, 없으면 첫 오브젝트.</summary>
    private void PickSelectedObject()
    {
        SceneAsset? scene = Scene;

        if (scene is null || scene.Objects.Count == 0)
        {
            SelectedObjectId = null;
            return;
        }

        if (_selectedObjectId is not null && scene.Find(_selectedObjectId) is not null)
        {
            return;
        }

        SceneObject pick = scene.Objects.FirstOrDefault(CanWear) ?? scene.Objects[0];
        SelectedObjectId = pick.Id;
    }

    /// <summary>지금 시각의 초상 사각형(루트 공간). 리그가 없으면 null.</summary>
    public Quad? CurrentPortraitQuad()
    {
        return SelectedObject is { } o ? ObjectQuad(o.Id) : null;
    }

    // ── 좌표 ──────────────────────────────────────────────────────────

    /// <summary>무대가 놓이는 컨트롤 영역(레터박스).</summary>
    public Rect StageRect
    {
        get
        {
            double availableWidth = Math.Max(1, Bounds.Width - Pad * 2);
            double availableHeight = Math.Max(1, Bounds.Height - Pad * 2);
            double scale = Math.Min(availableWidth / _stageSize.X, availableHeight / _stageSize.Y) * _viewZoom;
            double width = _stageSize.X * scale;
            double height = _stageSize.Y * scale;
            double centerX = Bounds.Width / 2 + _viewPan.X;
            double centerY = Bounds.Height / 2 + _viewPan.Y;
            return new Rect(centerX - width / 2, centerY - height / 2, width, height);
        }
    }

    // 카메라(샷): 보이는 좌표 = 루트 × 배율 + pan (코어 ShotIntentMath와 같은 규약). 보기만 바뀐다.
    private Point ToControl(Vec2 root)
    {
        Rect stage = StageRect;
        Vec2 shot = CameraInTree ? root : root * CameraScale + CameraPan;
        Vec2 canvas = PortraitLayout.ToCanvas(shot, _stageSize);
        double scale = stage.Width / _stageSize.X;
        return new Point(stage.X + canvas.X * scale, stage.Y + canvas.Y * scale);
    }

    /// <summary>컨트롤 좌표 → 루트 공간(가운데 원점·y 위). 카메라를 벗긴다.</summary>
    public Vec2 ToRoot(Point control)
    {
        Rect stage = StageRect;
        double scale = stage.Width / _stageSize.X;
        double canvasX = (control.X - stage.X) / scale;
        double canvasY = (control.Y - stage.Y) / scale;
        var shot = new Vec2((float)(canvasX - _stageSize.X / 2), (float)(_stageSize.Y / 2 - canvasY));
        return CameraInTree ? shot : (shot - CameraPan) * (1f / CameraScale);
    }

    // ── 입력 ──────────────────────────────────────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_interaction.Active) return;
        Focus();
        Point position = e.GetPosition(this);

        // MMB·RMB 드래그 = 보기 이동(팬). 씬·키는 안 건드린다. (소유자: 그래프와 같이 둘 다)
        PointerPointProperties pressed = e.GetCurrentPoint(this).Properties;

        if (pressed.IsMiddleButtonPressed || pressed.IsRightButtonPressed)
        {
            _panning = true;
            _panPointerStart = position;
            _panStart = _viewPan;
            _interaction.Begin(e.Pointer);
            e.Handled = true;
            return;
        }

        if (!pressed.IsLeftButtonPressed || CleanPreview)
        {
            return;
        }

        // 이모지를 보는 중 — 그림을 고르고 매니퓰레이터로 끈다(타임라인 보기, ViewportView.Emoji). 캐릭터의 포즈는 잡지 않는다.
        if (ShownEmoji is not null)
        {
            if (TryStartEmojiDrag(position, e.KeyModifiers.HasFlag(KeyModifiers.Shift) || e.KeyModifiers.HasFlag(KeyModifiers.Control)))
            {
                Pause();
                _interaction.Begin(e.Pointer);
                e.Handled = true;
            }

            return;
        }

        // 클립 층에서는 고른 블록 안에서만 포즈를 잡는다(EditMotion).
        bool canPose = ShownClip is null || (EditMotion is not null && ContextEntry is not null);

        if (!CleanPreview && ShowHandles && canPose && TryStartManipulation(position))
        {
            Pause();
            _interaction.Begin(e.Pointer);
            e.Handled = true;
            return;
        }

        if (TryPickObject(position, out string picked))
        {
            SelectedObjectId = picked;
            e.Handled = true;
        }
    }

    /// <summary>클릭 자리의 오브젝트(앞 레이어 우선). 초상 사각형 안이면 맞은 것.</summary>
    private bool TryPickObject(Point position, out string objectId)
    {
        objectId = "";
        RectNodeTree? pose = CurrentPose();
        SceneAsset? scene = Scene;

        if (pose is null || scene is null)
        {
            return false;
        }

        var at = new Pixel(position.X, position.Y);

        foreach (SceneObject o in scene.DrawOrder().Reverse())
        {
            if (!o.Visible)
            {
                continue;
            }

            if (ObjectQuad(o.Id) is not { } quad)
            {
                continue;
            }

            var polygon = new List<Pixel>();

            foreach (Vec2 corner in new[] { quad.BottomLeft, quad.BottomRight, quad.TopRight, quad.TopLeft })
            {
                Point p = ToControl(corner);
                polygon.Add(new Pixel(p.X, p.Y));
            }

            if (GraphHitTest.Contains(polygon, at))
            {
                objectId = o.Id;
                return true;
            }
        }

        return false;
    }

    private bool TryStartManipulation(Point position)
    {
        RectNodeTree? pose = CurrentPose();

        if (Manipulator == ManipulatorMode.Select || SelectedKey is not { } key || pose is null || !pose.Contains(key))
        {
            return false;
        }

        (Point center, Point xEnd, Point yEnd) = GizmoPoints(pose);
        double toCenter = Distance(position, center);
        Drag drag = Drag.None;

        switch (Manipulator)
        {
            case ManipulatorMode.Move:
                drag = Distance(position, xEnd) <= GizmoHit ? Drag.MoveX
                    : Distance(position, yEnd) <= GizmoHit ? Drag.MoveY
                    : toCenter <= GizmoHit + 2 ? Drag.MoveFree : Drag.None;
                break;
            case ManipulatorMode.Scale:
                drag = Distance(position, xEnd) <= GizmoHit ? Drag.ScaleX
                    : Distance(position, yEnd) <= GizmoHit ? Drag.ScaleY
                    : toCenter <= GizmoHit + 2 ? Drag.ScaleFree : Drag.None;
                break;
            case ManipulatorMode.Rotate:
                drag = Math.Abs(toCenter - GizmoArm) <= GizmoHit ? Drag.Rotate : Drag.None;
                break;
        }

        if (drag == Drag.None)
        {
            return false;
        }

        _drag = drag;
        _dragStartRoot = ToRoot(position);
        _dragStartControl = position;
        _dragPivotRoot = GizmoAnchor(pose, key);
        // 배율은 팔 방향(화면)으로 잰다 — 자유(가운데)는 x 팔 방향.
        Point arm = drag == Drag.ScaleY ? yEnd : xEnd;
        _dragScaleDirection = new Vec2((float)(arm.X - center.X), (float)(arm.Y - center.Y));
        _dragStartState = pose.GetState(key);
        _dragPose = null;
        return true;
    }

    private void DragManipulation(Point position)
    {
        RectNodeTree? pose = CurrentPose();

        if (SelectedKey is not { } key || pose is null || !pose.Contains(key))
        {
            return;
        }

        Vec2 now = ToRoot(position);
        RectNodeState start = _dragStartState;
        RectNodeState next;

        switch (_drag)
        {
            case Drag.MoveFree:
            case Drag.MoveX:
            case Drag.MoveY:
            {
                Vec2 delta = PoseEdit.RootDeltaToLocal(pose, key, _dragStartRoot, now);
                float dx = _drag == Drag.MoveY ? 0f : delta.X;
                float dy = _drag == Drag.MoveX ? 0f : delta.Y;
                next = start.WithAnchoredPosition(new Vec2(start.AnchoredPosition.X + dx, start.AnchoredPosition.Y + dy));
                break;
            }

            case Drag.Rotate:
            {
                float angle = PoseEdit.AngleDelta(_dragPivotRoot, _dragStartRoot, now);
                Vec3 euler = start.LocalEulerAngles;
                next = start.WithLocalEuler(new Vec3(euler.X, euler.Y, euler.Z + angle));
                break;
            }

            case Drag.ScaleFree:
            case Drag.ScaleX:
            case Drag.ScaleY:
            {
                var fromControl = new Vec2((float)_dragStartControl.X, (float)_dragStartControl.Y);
                var toControl = new Vec2((float)position.X, (float)position.Y);
                float factor = PoseEdit.ScaleAlong(_dragScaleDirection, fromControl, toControl, (float)GizmoArm);
                float sx = _drag == Drag.ScaleY ? start.LocalScale.X : start.LocalScale.X * factor;
                float sy = _drag == Drag.ScaleX ? start.LocalScale.Y : start.LocalScale.Y * factor;
                next = start.WithLocalScale(new Vec3(sx, sy, start.LocalScale.Z));
                break;
            }

            default:
                return;
        }

        _dragPointer = position;
        if (SelectedNode is { } node && _flags.Locked.Count != 0)
        {
            var (kind, axes) = ChangedAxes(start, next);
            foreach (var axis in axes)
                if (_flags.IsLocked(new(node, kind, axis)))
                    next = PoseEdit.WithComponent(kind, next, axis, PoseEdit.Component(kind, start, axis));
        }
        _dragPose = next;
        InvalidateVisual();
    }

    /// <summary>놓는 순간: Auto Key거나 그 시각에 이미 키가 있으면 키로, 아니면 키 없는 포즈로 남긴다.</summary>
    private void EndManipulation()
    {
        if (_dragPose is not { } posed || EditMotion is not { } motion || SelectedNode is not { } node) return;

        (ChannelKind kind, List<Axis> axes) = ChangedAxes(_dragStartState, posed);
        _dragPose = null;
        if (axes.Count > 0) AsOneEdit(() => CommitPose(motion, node, kind, axes, posed));
    }

    private void CommitPose(MotionAsset motion, string node, ChannelKind kind, IReadOnlyList<Axis> axes, RectNodeState posed)
    {
        _overrides[Prefix + node] = posed;
        if (!_pending.TryGetValue((node, kind), out var pendingAxes))
        {
            pendingAxes = new HashSet<Axis>();
            _pending[(node, kind)] = pendingAxes;
        }
        pendingAxes.UnionWith(axes);

        ChannelAsset? channel = motion.FindChannel(node, kind);
        float time = (float)SnapTime(EditTime);
        // 자동 키를 껐을 때 같은 손잡이로 조작한 축도 기존 키 유무가 다를 수 있다.
        IReadOnlyList<Axis> toKey = AutoKey ? axes : axes.Where(a =>
            channel?.Get(a)?.Keys.Any(k => Math.Abs(k.T - time) <= MotionRules.Tolerance) == true).ToArray();

        if (toKey.Count > 0)
        {
            KeyNow(node, kind, toKey);
            return;
        }

        PendingChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    // ── 채널 박스(마야) ───────────────────────────────────────────────

    /// <summary>선택 오브젝트의 노드 성분의 지금 포즈 값(키 없는 포즈 포함). 노드·리그가 없으면 null.</summary>
    public float? ComponentValue(string node, ChannelKind kind, Axis axis)
        => ComponentValue(CurrentPose(), node, kind, axis);

    internal float? ComponentValue(RectNodeTree? pose, string node, ChannelKind kind, Axis axis)
    {
        string key = Prefix + node;

        if (pose is null || !pose.Contains(key))
        {
            return null;
        }

        return PoseEdit.Component(kind, pose.GetState(key), axis);
    }

    /// <summary>이 성분이 키 없는 포즈로 남아 있는가(채널 박스가 주황으로 보인다).</summary>
    public bool IsPending(string node, ChannelKind kind, Axis axis)
        => _pending.TryGetValue((node, kind), out HashSet<Axis>? axes) && axes.Contains(axis);

    /// <summary>
    /// 채널 박스 입력 — 노드 성분 하나를 이 값으로. 매니퓰레이터를 놓은 것과 같다:
    /// Auto Key거나 그 시각에 키가 있으면 키로, 아니면 키 없는 포즈(S로 키·Esc로 버림). 값이 같으면 아무것도 안 한다.
    /// </summary>
    public void SetComponent(string node, ChannelKind kind, Axis axis, float value)
        => SetComponents(node, kind, new[] { (axis, value) });

    /// <summary>여러 성분을 한 번에(깊이 컨트롤러의 X·Y 배율처럼). 바뀐 성분만 키·키 없는 포즈가 된다.</summary>
    public void SetComponents(string node, ChannelKind kind, IReadOnlyList<(Axis Axis, float Value)> values)
    {
        CancelInteraction();
        ArgumentNullException.ThrowIfNull(values);
        MotionAsset? motion = EditMotion;
        RectNodeTree? pose = CurrentPose();
        string key = Prefix + node;

        if (motion is null || pose is null || !pose.Contains(key) || MotionRules.ForbiddenNodes.Contains(node))
        {
            return;
        }

        RectNodeState state = pose.GetState(key);
        var changed = new List<Axis>();

        foreach ((Axis axis, float value) in values)
        {
            if (_flags.IsLocked(new(node, kind, axis)) || Math.Abs(PoseEdit.Component(kind, state, axis) - value) < 1e-6f)
            {
                continue;
            }

            state = PoseEdit.WithComponent(kind, state, axis, value);
            changed.Add(axis);
        }

        if (changed.Count == 0)
        {
            return;
        }

        AsOneEdit(() => CommitPose(motion, node, kind, changed, state));
    }

    /// <summary>채널 박스의 ● — 성분 하나를 지금 포즈 값으로 지금 키(마야 Key Selected). 없는 채널·성분은 생긴다.</summary>
    public void KeyComponent(string node, ChannelKind kind, Axis axis) => KeyComponents(node, kind, new[] { axis });

    public void KeyComponents(string node, ChannelKind kind, IReadOnlyList<Axis> axes)
    {
        CancelInteraction();
        if (MotionRules.ForbiddenNodes.Contains(node) || axes.Count == 0)
        {
            return;
        }

        AsOneEdit(() => KeyNow(node, kind, axes));
    }

    /// <summary>드래그 종류의 채널 종류와, 실제로 값이 바뀐 성분만(마야 Auto Key의 "바뀐 속성만").</summary>
    private (ChannelKind Kind, List<Axis> Axes) ChangedAxes(in RectNodeState start, in RectNodeState posed)
    {
        const float epsilon = 1e-4f;
        var axes = new List<Axis>();

        switch (_drag)
        {
            case Drag.MoveFree:
            case Drag.MoveX:
            case Drag.MoveY:
                if (Math.Abs(posed.AnchoredPosition.X - start.AnchoredPosition.X) > epsilon) axes.Add(Axis.X);
                if (Math.Abs(posed.AnchoredPosition.Y - start.AnchoredPosition.Y) > epsilon) axes.Add(Axis.Y);
                return (ChannelKind.Position, axes);
            case Drag.Rotate:
                if (Math.Abs(posed.LocalEulerAngles.Z - start.LocalEulerAngles.Z) > epsilon) axes.Add(Axis.Z);
                return (ChannelKind.Euler, axes);
            default:
                if (Math.Abs(posed.LocalScale.X - start.LocalScale.X) > epsilon) axes.Add(Axis.X);
                if (Math.Abs(posed.LocalScale.Y - start.LocalScale.Y) > epsilon) axes.Add(Axis.Y);
                return (ChannelKind.Scale, axes);
        }
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_interaction.Owns(e.Pointer)) return;

        if (_panning)
        {
            Point now = e.GetPosition(this);
            _viewPan = new Vector(_panStart.X + now.X - _panPointerStart.X, _panStart.Y + now.Y - _panPointerStart.Y);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_emojiPress)
        {
            DragEmojiPlace(e.GetPosition(this));
            e.Handled = true;
            return;
        }

        switch (_drag)
        {
            case Drag.MoveFree:
            case Drag.MoveX:
            case Drag.MoveY:
            case Drag.Rotate:
            case Drag.ScaleFree:
            case Drag.ScaleX:
            case Drag.ScaleY:
                DragManipulation(e.GetPosition(this));
                e.Handled = true;
                break;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_interaction.Finish(e.Pointer)) return;

        try
        {
            if (_emojiPress) EndEmojiDrag();
            else if (_drag != Drag.None) EndManipulation();
        }
        finally
        {
            ResetDrag();
            e.Handled = true;
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ZoomViewAt(e.GetPosition(this), Math.Pow(1.15, e.Delta.Y));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        switch (e.Key)
        {
            case Key.F when e.KeyModifiers == KeyModifiers.None:
                // 이모지를 보고 있으면 이모지에, 아니면 무대에 맞춘다.
                if (!FrameEmoji())
                {
                    ResetView();
                }

                break;
            case Key.Home:
                Pause();
                ScrubTo(0);
                break;
            case Key.End:
                Pause();
                ScrubTo(Clock.Duration);
                break;
            case Key.Left:
                Pause();
                ScrubTo(Time - 1.0 / TimeSnap.FramesPerSecond);
                break;
            case Key.Right:
                Pause();
                ScrubTo(Time + 1.0 / TimeSnap.FramesPerSecond);
                break;
            case Key.OemPeriod:
                JumpToNextKey();
                break;
            case Key.OemComma:
                JumpToPreviousKey();
                break;
            case Key.Q:
                Manipulator = ManipulatorMode.Select;
                InvalidateVisual();
                break;
            case Key.W:
                Manipulator = ManipulatorMode.Move;
                InvalidateVisual();
                break;
            case Key.E:
                Manipulator = ManipulatorMode.Rotate;
                InvalidateVisual();
                break;
            case Key.R:
                Manipulator = ManipulatorMode.Scale;
                InvalidateVisual();
                break;
            case Key.S:
                SetKey();
                break;
            case Key.Escape:
                if (!CancelInteraction()) DiscardPending();
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}
