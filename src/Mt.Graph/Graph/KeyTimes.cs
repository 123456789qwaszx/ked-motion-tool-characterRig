using Ked.Presentation.Core;
using Mt.Authoring.Model;

namespace Mt.Authoring.Graph;

/// <summary>모션의 키 시각 목록 — 타임 슬라이더의 틱과 다음/이전 키 점프(`.` `,`)에 쓴다.</summary>
public static class KeyTimes
{
    /// <summary>모든 성분의 키 시각을 허용 오차로 합쳐 오름차순으로.</summary>
    public static List<float> All(MotionAsset motion)
    {
        ArgumentNullException.ThrowIfNull(motion);
        var times = new List<float>();

        foreach (ChannelAsset channel in motion.Channels)
        {
            foreach (Axis axis in new[] { Axis.X, Axis.Y, Axis.Z })
            {
                if (channel.Get(axis) is not { } curve)
                {
                    continue;
                }

                foreach (KeyAsset key in curve.Keys)
                {
                    times.Add(key.T);
                }
            }
        }

        return Unique(times);
    }

    /// <summary>선택된 키들의 시각(허용 오차로 합침).</summary>
    public static List<float> OfSelection(MotionAsset motion, IEnumerable<KeyRef> selection)
    {
        ArgumentNullException.ThrowIfNull(motion);
        var times = new List<float>();

        foreach (KeyRef key in selection)
        {
            if (key.Resolve(motion) is { } k)
            {
                times.Add(k.T);
            }
        }

        return Unique(times);
    }

    public static List<float> ForCurves(MotionAsset motion, IEnumerable<CurveRef> curves)
    {
        var times = new List<float>();
        foreach (var curve in curves)
            if (curve.Resolve(motion) is { } component)
                foreach (var key in component.Keys) times.Add(key.T);
        return Unique(times);
    }

    // 정렬한 뒤 같은 시각은 가장 이른 키로 대표한다. 마지막으로 남긴 키와 비교해 연쇄 병합을 막는다.
    private static List<float> Unique(List<float> times)
    {
        times.Sort();
        int used = 0;
        for (int i = 0; i < times.Count; i++)
            if (used == 0 || times[i] - times[used - 1] > MotionRules.Tolerance)
                times[used++] = times[i];
        times.RemoveRange(used, times.Count - used);
        return times;
    }

    public static float? Next(IReadOnlyList<float> times, double now)
    {
        int index = Boundary(times, now + MotionRules.Tolerance, after: true);
        return index < times.Count ? times[index] : null;
    }

    public static float? Previous(IReadOnlyList<float> times, double now)
    {
        int index = Boundary(times, now - MotionRules.Tolerance, after: false);
        return index > 0 ? times[index - 1] : null;
    }

    private static int Boundary(IReadOnlyList<float> times, double t, bool after)
    {
        int low = 0, high = times.Count;
        while (low < high)
        {
            int mid = low + (high - low) / 2;
            if (after ? times[mid] <= t : times[mid] < t) low = mid + 1;
            else high = mid;
        }
        return low;
    }
}
