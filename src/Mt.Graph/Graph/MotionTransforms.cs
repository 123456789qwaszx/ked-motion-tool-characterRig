using Ked.Presentation.Core;
using Mt.Authoring.Model;

namespace Mt.Authoring.Graph;

public enum KeyOperation { EvenSpacing, Reverse, Amplitude }

/// <summary>편집기와 분리한 키 변환. 검증이 끝난 사본만 호출자에게 돌려준다.</summary>
public static class MotionTransforms
{
    public static IEnumerable<CurveRef> Curves(MotionAsset motion)
    {
        foreach (var channel in motion.Channels)
            foreach (var axis in Enum.GetValues<Axis>())
                if (channel.Get(axis) != null) yield return new(channel.Node, channel.Kind, axis);
    }

    public static ChannelAsset CopyChannel(ChannelAsset source)
    {
        static ComponentCurve? CopyCurve(ComponentCurve? curve) => curve == null ? null :
            new ComponentCurve { Keys = curve.Keys.Select(MotionKeyEdits.Clone).ToList() };
        return new ChannelAsset
        {
            Node = source.Node, Kind = source.Kind,
            X = CopyCurve(source.X), Y = CopyCurve(source.Y), Z = CopyCurve(source.Z),
        };
    }

    public static MotionAsset Copy(MotionAsset source) => new()
    {
        Name = source.Name, Rig = source.Rig, End = source.End, Duration = source.Duration, PreviewMode = source.PreviewMode,
        Channels = source.Channels.ConvertAll(CopyChannel),
    };

    public static void MirrorCopy(MotionAsset copy)
    {
        foreach (var curve in Curves(copy))
        {
            // MotionMath의 relative flip과 같은 축. 위치 X, 회전 Y와 Z를 반전한다.
            if ((curve.Kind == ChannelKind.Position && curve.Axis == Axis.X)
                || (curve.Kind == ChannelKind.Euler && curve.Axis != Axis.X))
                foreach (var key in curve.Resolve(copy)!.Keys) Scale(key, 0, -1);
        }
    }

    private static void Scale(KeyAsset key, float neutral, float factor)
    {
        key.V = neutral + (key.V - neutral) * factor;
        key.InTangent *= factor;
        key.OutTangent *= factor;
        Validate(key);
    }

    private static void Validate(KeyAsset key)
    {
        if (!float.IsFinite(key.T) || !float.IsFinite(key.V) || !float.IsFinite(key.InTangent) || !float.IsFinite(key.OutTangent))
            throw new InvalidOperationException("계산 결과가 유효한 숫자 범위를 벗어났습니다.");
    }

    private static void CheckSpacing(List<KeyAsset> keys)
    {
        for (int i = 1; i < keys.Count; i++)
            if (keys[i].T - keys[i - 1].T <= MotionRules.Tolerance)
                throw new InvalidOperationException("다른 키와 겹칩니다. 키 간격을 확인하세요.");
    }

    public static MotionAsset Retime(MotionAsset source, float duration)
    {
        if (!float.IsFinite(duration) || duration <= 0 || source.Duration <= 0)
            throw new InvalidOperationException("길이는 0보다 큰 유한한 값이어야 합니다.");
        var result = Copy(source);
        double ratio = (double)duration / source.Duration;
        result.Duration = duration;
        foreach (var curve in Curves(result))
        {
            var keys = curve.Resolve(result)!.Keys;
            foreach (var k in keys)
            {
                k.T = (float)(k.T * ratio);
                k.InTangent = (float)(k.InTangent / ratio);
                k.OutTangent = (float)(k.OutTangent / ratio);
                Validate(k);
            }
            CheckSpacing(keys);
        }
        return result;
    }

    public static List<(CurveRef Curve, IEnumerable<KeyAsset> Keys)> Transform(MotionAsset motion, IReadOnlyList<KeyRef> selection,
        KeyOperation op, float factor, out List<KeyRef> moved)
    {
        var selected = selection.Distinct().ToArray();
        if (selected.Length == 0 || selected.Any(k => k.Resolve(motion) == null))
            throw new InvalidOperationException("그래프나 도프 시트에서 키를 먼저 선택하세요.");
        var times = selected.Select(k => k.Resolve(motion)!.T).Distinct().Order().ToArray();
        if (op == KeyOperation.EvenSpacing && times.Length < 3 || op == KeyOperation.Reverse && times.Length < 2)
            throw new InvalidOperationException("등간격에는 세 시점, 시간 반전에는 두 시점 이상이 필요합니다.");
        var edits = new List<(CurveRef, IEnumerable<KeyAsset>)>();
        moved = [];
        foreach (var group in selected.GroupBy(k => k.Curve))
        {
            var keys = group.Key.Resolve(motion)!.Keys.Select(MotionKeyEdits.Clone).ToList();
            var changed = group.Select(k => keys[k.Index]).ToHashSet();
            foreach (var k in changed)
            {
                switch (op)
                {
                    case KeyOperation.EvenSpacing:
                        int index = Array.BinarySearch(times, k.T);
                        if (index > 0 && index < times.Length - 1)
                            k.T = times[0] + (times[^1] - times[0]) * index / (times.Length - 1);
                        break;
                    case KeyOperation.Reverse:
                        if (k.Tangent == TangentMode.Step) throw new InvalidOperationException("계단 키는 시간 반전을 지원하지 않습니다.");
                        k.T = (float)((double)times[0] + times[^1] - k.T);
                        (k.InTangent, k.OutTangent) = (-k.OutTangent, -k.InTangent);
                        break;
                    case KeyOperation.Amplitude:
                        Scale(k, group.Key.Kind == ChannelKind.Scale ? 1 : 0, factor);
                        break;
                }
                Validate(k);
            }
            keys.Sort((a, b) => a.T.CompareTo(b.T));
            CheckSpacing(keys);
            for (int i = 0; i < keys.Count; i++)
                if (changed.Contains(keys[i])) moved.Add(new KeyRef(group.Key, i));
            edits.Add((group.Key, keys));
        }
        return edits;
    }

    public static string[] SeamDifferences(MotionAsset motion)
    {
        var issues = new List<string>();
        foreach (var c in Curves(motion))
        {
            var keys = c.Resolve(motion)!.Keys;
            if (keys.Count == 0) continue;
            var first = keys[0];
            var last = keys[^1];
            var neutral = c.Kind == ChannelKind.Scale ? 1 : 0;
            bool jump = Math.Abs(last.V - first.V) > MotionRules.Tolerance;
            bool snap = motion.End == MotionEnd.Restore && motion.PreviewMode == MotionChannelMode.Relative &&
                Math.Abs(last.V - neutral) > MotionRules.Tolerance;
            bool slope = Math.Abs(last.InTangent - first.OutTangent) > MotionRules.Tolerance;
            if (jump || snap || slope)
                issues.Add($"{c}   {last.V:0.###} → {first.V:0.###}  {(jump ? "반복 값 " : "")}{(snap ? "복원 값 " : "")}{(slope ? "기울기" : "")}");
        }
        return issues.ToArray();
    }
}
