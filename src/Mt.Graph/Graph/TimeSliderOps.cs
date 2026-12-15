using Ked.Presentation.Core;
using Mt.Authoring.Model;

namespace Mt.Authoring.Graph;

/// <summary>
/// 마야 타임 슬라이더의 키 조작 — 현재 시각의 키 전부를 한 덩어리로 다룬다(복사·지우기·인비트윈).
/// 순수 산수. 편집은 <c>MotionEditor</c>가 한다.
/// </summary>
public static class TimeSliderOps
{
    /// <summary>모든 커브에서 그 시각(허용 오차 안)의 키.</summary>
    public static List<KeyRef> KeysAt(MotionAsset motion, double seconds)
    {
        ArgumentNullException.ThrowIfNull(motion);
        var result = new List<KeyRef>();

        foreach (ChannelAsset channel in motion.Channels)
        {
            foreach (Axis axis in new[] { Axis.X, Axis.Y, Axis.Z })
            {
                if (channel.Get(axis) is not { } curve)
                {
                    continue;
                }

                for (int i = 0; i < curve.Keys.Count; i++)
                {
                    if (Math.Abs(curve.Keys[i].T - seconds) <= MotionRules.Tolerance)
                    {
                        result.Add(new KeyRef(new CurveRef(channel.Node, channel.Kind, axis), i));
                    }
                }
            }
        }

        return result;
    }

    /// <summary>모든 커브에서 [a, b] 구간(허용 오차 포함)의 키 — 타임 슬라이더의 빨간 범위 선택.</summary>
    public static List<KeyRef> KeysBetween(MotionAsset motion, double a, double b)
    {
        ArgumentNullException.ThrowIfNull(motion);
        double lo = Math.Min(a, b) - MotionRules.Tolerance;
        double hi = Math.Max(a, b) + MotionRules.Tolerance;
        var result = new List<KeyRef>();

        foreach (ChannelAsset channel in motion.Channels)
        {
            foreach (Axis axis in new[] { Axis.X, Axis.Y, Axis.Z })
            {
                if (channel.Get(axis) is not { } curve)
                {
                    continue;
                }

                for (int i = 0; i < curve.Keys.Count; i++)
                {
                    if (curve.Keys[i].T >= lo && curve.Keys[i].T <= hi)
                    {
                        result.Add(new KeyRef(new CurveRef(channel.Node, channel.Kind, axis), i));
                    }
                }
            }
        }

        return result;
    }

    /// <summary>
    /// 인비트윈 — <paramref name="atSeconds"/> 뒤의 키를 전부 <paramref name="deltaSeconds"/>만큼 민다
    /// (마야 Add Inbetween = +1프레임, Remove Inbetween = −1프레임). 그 시각의 키는 안 움직인다.
    /// 뺄 때 <paramref name="atSeconds"/> 아래로는 안 내려간다. 겹치면 모두 그대로 둔다.
    /// 돌려주는 것은 바뀐 커브만 — 그대로 <c>SetKeysMany</c>에 준다.
    /// </summary>
    public static List<(CurveRef Curve, IEnumerable<KeyAsset> Keys)> Inbetween(MotionAsset motion, float atSeconds, float deltaSeconds, CurveFlags? flags = null)
    {
        ArgumentNullException.ThrowIfNull(motion);
        if (Math.Abs(deltaSeconds) <= MotionRules.Tolerance) return [];

        var keys = new List<KeyRef>();
        foreach (CurveRef curve in MotionTransforms.Curves(motion))
        {
            if (flags?.IsLocked(curve) == true) continue;
            var points = curve.Resolve(motion)!.Keys;
            for (int i = 0; i < points.Count; i++)
                if (points[i].T > atSeconds + MotionRules.Tolerance) keys.Add(new(curve, i));
        }

        return KeyOps.Transform(motion, keys, t => Math.Max(atSeconds, t + deltaSeconds), null, keepOriginals: false);
    }
}
