using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    // 저장한 키는 가변 KeyAsset과 참조를 공유하지 않는다. 이웃 기울기까지 계산한 결과를 기록한다.
    private readonly record struct KeyValue(float T, float V, float In, float Out, TangentMode Mode, bool Broken)
    {
        public KeyValue(KeyAsset key) : this(key.T, key.V, key.InTangent, key.OutTangent, key.Tangent, key.Broken) { }

        public KeyAsset Materialize() => new()
        {
            T = T, V = V, InTangent = In, OutTangent = Out, Tangent = Mode, Broken = Broken,
        };
    }

    // null은 축 없음, 0은 기존 파일에 남아 있는 빈 축이다.
    private sealed record CurveChange(MotionTarget Target, CurveRef Curve, int? FromCount, int? ToCount, int Start,
        KeyValue[] Remove, KeyValue[] Insert) : HistoryChange
    {
        public override HistoryChange Apply(MotionEditor editor)
        {
            var motion = Target.Resolve(editor);
            var channel = UniqueChannel(motion, Curve);
            var keys = channel.Get(Curve.Axis)?.Keys;
            if (keys?.Count != FromCount)
                throw new InvalidOperationException("커브의 키 개수가 이력과 다릅니다.");
            for (int i = 0; i < Remove.Length; i++)
                if (new KeyValue(keys![Start + i]) != Remove[i])
                    throw new InvalidOperationException("복원할 키가 이력과 다릅니다.");

            // 확인과 복사에 실패해도 원본은 그대로다. 재생 시 정렬·스냅·탄젠트 계산을 반복하지 않는다.
            ComponentCurve? result = null;
            if (ToCount is int count)
            {
                var updated = keys is null ? new List<KeyAsset>(count) : new List<KeyAsset>(keys);
                updated.RemoveRange(Start, Remove.Length);
                updated.InsertRange(Start, Array.ConvertAll(Insert, value => value.Materialize()));
                result = new ComponentCurve { Keys = updated };
            }
            channel.Set(Curve.Axis, result);
            return new CurveChange(Target, Curve, ToCount, FromCount, Start, Insert, Remove);
        }
    }

    private static ChannelAsset UniqueChannel(MotionAsset motion, CurveRef curve)
        => motion.Channels.Single(c => c.Node == curve.Node && c.Kind == curve.Kind);

    private void ChangeCurve(MotionAsset motion, ChannelAsset channel, Axis axis, ComponentCurve? next)
    {
        if (_edit is not null)
        {
            TrackCurve(motion, new CurveRef(channel.Node, channel.Kind, axis));
            channel.Set(axis, next);
            return;
        }

        EnsureBoundary();
        var address = new CurveRef(channel.Node, channel.Kind, axis);
        var current = UniqueChannel(motion, address).Get(axis);
        if (next is not null) EnforceStepped(channel.Kind, next);
        var target = new MotionTarget(motion.Name, TokenOf(motion));
        if (Difference(target, address, current, next) is not { } inverse) return;
        channel.Set(axis, next);
        CommitLocal(inverse, MotionChangeKind.Keys);
    }

    private static CurveChange? Difference(MotionTarget target, CurveRef address,
        ComponentCurve? current, ComponentCurve? next)
    {
        IReadOnlyList<KeyAsset> before = current?.Keys ?? [];
        IReadOnlyList<KeyAsset> after = next?.Keys ?? [];
        foreach (var key in after)
            if (!float.IsFinite(key.T) || !float.IsFinite(key.V) ||
                !float.IsFinite(key.InTangent) || !float.IsFinite(key.OutTangent))
                throw new ArgumentException("키 시각, 값, 기울기는 유한한 수여야 합니다.");

        int common = Math.Min(before.Count, after.Count);
        int start = 0, end = 0;
        while (start < common && new KeyValue(before[start]) == new KeyValue(after[start])) start++;
        if (start == before.Count && start == after.Count && (current is null) == (next is null)) return null;
        while (start + end < common && new KeyValue(before[^(end + 1)]) == new KeyValue(after[^(end + 1)])) end++;

        KeyValue[] Segment(IReadOnlyList<KeyAsset> keys)
        {
            var values = new KeyValue[keys.Count - start - end];
            for (int i = 0; i < values.Length; i++) values[i] = new KeyValue(keys[start + i]);
            return values;
        }

        return new CurveChange(target, address, next?.Keys.Count, current?.Keys.Count, start, Segment(after), Segment(before));
    }
}
