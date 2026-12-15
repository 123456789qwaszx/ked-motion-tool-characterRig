using Ked.Presentation.Core;
using Mt.Authoring.Model;

namespace Mt.Authoring.Preview;

/// <summary>
/// 시각 t의 포즈 — 리그 트리(덤프에서 세운 시작 상태)에 모션 채널을 얹은 것.
///
/// 수학은 전부 코어다: 시작값 <see cref="MotionMath.StartOf"/>, 합성 <see cref="MotionMath.Compose"/>,
/// 종점 <see cref="MotionMath.EndValue"/>. 그래서 뷰포트가 보여 주는 포즈 = 런타임이 재생하는 포즈다.
///
/// 끝 규칙도 런타임과 같다: 길이를 지나면 restore는 시작 상태(남기는 것이 없다), commit은 마지막 키(클레임)다.
/// relative/absolute는 모션의 <see cref="MotionAsset.PreviewMode"/>(뷰포트의 렌즈)다 — 재생에서는 motion 커맨드의 인자가 그 자리다.
/// </summary>
public static class MotionPreview
{
    /// <param name="isMuted">뮤트된 성분(재생에서 뺀다 — 시작값 그대로). null이면 없음.</param>
    /// <param name="keyPrefix">슬롯 접두사(예: "c1/") — 씬에서 오브젝트 하나에 얹을 때. 비면 접두사 없는 트리.</param>
    public static RectNodeTree Pose(RectNodeTree template, MotionAsset motion, double seconds, Func<Graph.CurveRef, bool>? isMuted = null, string keyPrefix = "")
    {
        ArgumentNullException.ThrowIfNull(motion);
        return Pose(template, motion, seconds, motion.PreviewMode, isMuted, keyPrefix);
    }

    /// <summary>
    /// mode를 쓰는 쪽이 정하는 포즈 — 연출 클립의 블록이 그 "쓰는 쪽"이다(재생에서는 motion 커맨드의 인자).
    /// 모션의 <see cref="MotionAsset.PreviewMode"/>는 읽지 않는다.
    /// </summary>
    public static RectNodeTree Pose(RectNodeTree template, MotionAsset motion, double seconds, MotionChannelMode mode, Func<Graph.CurveRef, bool>? isMuted = null, string keyPrefix = "")
        => Pose(template, motion, seconds, new MotionPlay(mode), isMuted, keyPrefix);

    public static RectNodeTree Pose(RectNodeTree template, MotionAsset motion, double seconds, MotionPlay play,
        Func<Graph.CurveRef, bool>? isMuted = null, string keyPrefix = "", MotionPreviewCache? cache = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(motion);
        RectNodeTree tree = template.Clone();
        ApplyTo(tree, motion, seconds, play, isMuted, keyPrefix ?? "", cache);
        return tree;
    }

    // 호출자가 소유한 트리에만 쓴다. 클립을 겹칠 때도 시작 트리 복제는 한 번이면 된다.
    internal static void ApplyTo(RectNodeTree tree, MotionAsset motion, double seconds, MotionPlay play,
        Func<Graph.CurveRef, bool>? isMuted, string keyPrefix, MotionPreviewCache? cache)
    {
        // 길이 자리(= 마지막 프레임)는 아직 클립 안이다 — 마지막 키의 포즈가 보인다. restore는 길이를 **지난** 뒤에야 시작 상태로 돌아간다.
        // (전에는 길이 자리부터 되돌려서, 끝 프레임의 채널 박스가 키 값 대신 시작값을 보였다.)
        bool ended = seconds > play.DurationOf(motion.Duration) + 1e-6;

        if (ended && motion.End == MotionEnd.Restore)
        {
            return;
        }

        float t = (float)Math.Max(0, seconds);

        MotionClip clip = cache?.Get(motion) ?? MotionAssetCodec.ToClip(motion, skipEmojiOnly: true);
        foreach (MotionChannel source in clip.Channels)
        {
            // 뮤트가 캐시의 원본 축을 지우지 않도록 구조체 복사본에만 적용한다.
            MotionChannel channel = source;
            if (isMuted is not null)
            {
                var kind = ChannelKinds.FromCore(channel.Kind);
                if (isMuted(new(channel.Node, kind, Axis.X))) channel.X = null;
                if (isMuted(new(channel.Node, kind, Axis.Y))) channel.Y = null;
                if (isMuted(new(channel.Node, kind, Axis.Z))) channel.Z = null;
            }

            // 덤프에 없는 노드는 건너뛴다 — 검증이 이미 소리를 낸다. 여기서 던지면 편집 중 화면이 죽는다.
            string key = keyPrefix + channel.Node;

            if (string.IsNullOrEmpty(channel.Node) || !tree.Contains(key))
            {
                continue;
            }

            if (!channel.HasX && !channel.HasY && !channel.HasZ)
            {
                continue;
            }

            RectNodeState state = tree.GetState(key);
            Vec3 start = MotionMath.StartOf(channel, state);
            Vec3 value = ended ? MotionMath.EndValue(channel, play, start) : MotionMath.Compose(channel, play, start, t);
            tree.SetState(key, Apply(ChannelKinds.FromCore(channel.Kind), state, value));
        }
    }

    /// <summary>채널 종류가 노드 상태의 어느 자리를 쓰는가 — 코어 <c>NodeTarget</c>과 같은 대응.</summary>
    public static RectNodeState Apply(ChannelKind kind, in RectNodeState state, Vec3 value) => kind switch
    {
        ChannelKind.Position => state.WithAnchoredPosition(value.XY),
        ChannelKind.Scale => state.WithLocalScale(new Vec3(value.X, value.Y, state.LocalScale.Z)),
        ChannelKind.Euler => state.WithLocalEuler(value),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "모르는 채널 종류"),
    };
}
