using Ked.Presentation.Core;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;

namespace Mt.App.Views;

public sealed partial class ViewportView
{
    private MotionPreviewCache? _previewCache;
    // 씬 전체의 시작 상태(오브젝트마다 슬롯 접두사). 모션은 선택 오브젝트에만 얹는다.
    private RectNodeTree? _template;

    internal int TemplateBuildCount { get; private set; }

    private void RebuildTemplate()
    {
        _trailMotion = null;
        _template = null;
        SceneAsset? scene = Scene;

        if (_rig is null || scene is null)
        {
            return;
        }

        TemplateBuildCount++;
        _template = ScenePreview.Build(_rig, scene, AspectOf, null, _depth, _focus, _stage);
    }

    internal void SetTangentPreview(TangentPreview? preview)
    {
        _previewCache?.SetPreview(preview);
        _trailMotion = null;
        InvalidateVisual();
    }

    /// <summary>무대 시각의 원본 포즈. 잔상과 궤적에는 잡고 있는 포즈나 미확정 값을 섞지 않는다.</summary>
    public RectNodeTree? PoseAt(double seconds)
    {
        MotionAsset? motion = Motion;
        if (_template is null)
        {
            return null;
        }

        if (_editor is not null && ShownClip is { } clip)
        {
            return ClipPreview.Pose(_template, _editor.Document, clip, seconds, IsClipTrackMuted, cache: _previewCache);
        }

        if (ComparisonPlay is { } play && motion != null && SelectedObject is { } actor)
            return MotionPreview.Pose(_template, motion, seconds, play, keyPrefix: actor.Prefix, cache: _previewCache);

        return motion is not null && SelectedObject is { } o && CanWear(o)
            ? MotionPreview.Pose(_template, motion, seconds, new MotionPlay(motion.PreviewMode), _flags.IsMuted, o.Prefix, _previewCache)
            : _template.Clone();
    }

    /// <summary>지금 보이는 포즈 — 시각의 포즈에 키 없는 포즈를 얹은 것.</summary>
    public RectNodeTree? CurrentPose()
    {
        if (_held is not null)
        {
            return _held;
        }

        RectNodeTree? pose = PoseAt(Time);

        if (pose is null)
        {
            return null;
        }

        // 키가 없는 축만 덮는다. 다른 축은 그래프 편집과 실행 취소를 즉시 따라야 한다.
        foreach (((string node, ChannelKind kind), HashSet<Axis> axes) in _pending)
        {
            string key = Prefix + node;
            if (!_overrides.TryGetValue(key, out var pending) || !pose.Contains(key)) continue;
            RectNodeState state = pose.GetState(key);
            foreach (Axis axis in axes)
                state = PoseEdit.WithComponent(kind, state, axis, PoseEdit.Component(kind, pending, axis));
            pose.SetState(key, state);
        }

        if (_dragPose is { } preview && SelectedKey is { } target && pose.Contains(target))
            pose.SetState(target, preview);

        return pose;
    }

    /// <summary>키 값을 읽는 기준 — 클립 안에서는 블록의 재생 기준(모션의 렌즈가 아니다).</summary>
    private MotionChannelMode EditModeOf(MotionAsset motion) => ContextEntry?.Block.Mode ?? motion.PreviewMode;

    /// <summary>
    /// 키 값의 시작값 — 보통은 씬으로 세운 트리. 클립 안에서는 지금 시각의 클립 포즈에서 현재 회차부터 이 블록을 제외한 값이다
    /// (앞 블록이 남긴 값 위에 이 블록이 얹힌다 — 미리보기와 같은 함수라 놓은 키가 보이는 자리에 그대로 선다).
    /// </summary>
    private RectNodeState StartStateOf(string key)
    {
        if (_editor is not null && _template is not null && ShownClip is { } clip && ContextMotion is { } entry)
        {
            RectNodeTree start = ClipPreview.Pose(_template, _editor.Document, clip, Time, IsClipTrackMuted, entry.Block, CycleOf(entry.Block, entry.Motion).Cycle, _previewCache);
            return start.GetState(key);
        }

        return _template!.GetState(key);
    }
}
