using Mt.Authoring.Model;

namespace Mt.Authoring.Graph;

/// <summary>
/// 한 번의 손잡이 드래그 동안만 읽는 모션. 편집 중인 축은 그래프의 임시 키를 따라가고
/// 나머지 축은 원본을 그대로 읽는다. 문서나 실행 취소 이력에는 넣지 않는다.
/// </summary>
public sealed class TangentPreview
{
    public MotionAsset Source { get; }
    public MotionAsset Motion { get; }

    public TangentPreview(MotionAsset source, IReadOnlyDictionary<CurveRef, List<KeyAsset>> curves)
    {
        Source = source;
        Motion = new MotionAsset
        {
            Name = source.Name, Rig = source.Rig, End = source.End,
            Duration = source.Duration, PreviewMode = source.PreviewMode
        };
        foreach (var channel in source.Channels)
        {
            ComponentCurve? Read(Axis axis) =>
                curves.TryGetValue(new CurveRef(channel.Node, channel.Kind, axis), out var keys)
                    ? new ComponentCurve { Keys = keys }
                    : channel.Get(axis);
            Motion.Channels.Add(new ChannelAsset
            {
                Node = channel.Node, Kind = channel.Kind, X = Read(Axis.X), Y = Read(Axis.Y), Z = Read(Axis.Z)
            });
        }
    }
}
