using Ked.Presentation.Core;
using Mt.Authoring.Model;

namespace Mt.Authoring.Graph;

/// <summary>
/// 키 묶음에 대한 편집의 순수 산수 — 이동·시간 스케일·복제·곡선 위 끼우기. 결과는 커브마다 새 키 목록이고,
/// <c>MotionEditor.SetKeysMany</c>가 한 번의 조작으로 적용한다. 그래프와 도프시트가 같은 함수를 쓴다.
///
/// 같은 성분 안에서 키가 겹치면 전체 이동을 거부한다(빈 목록). 붙여넣기의 명시적인 덮어쓰기와 구분한다.
/// 시각은 0 아래로 내려가지 않는다.
/// </summary>
public static class KeyOps
{
    /// <summary>시각순으로 확정된 목록에서 허용 오차 안의 첫 키를 찾는다. 없으면 -1.</summary>
    public static int IndexAt(IReadOnlyList<KeyAsset> keys, float time)
    {
        // 기존 선형 검색과 같은 float 뺄셈으로 경계를 판정한다. 두 키가 모두 가까우면 앞쪽을 택한다.
        int low = 0, high = keys.Count;
        while (low < high)
        {
            int mid = low + (high - low) / 2;
            float t = keys[mid].T;
            if (float.IsNaN(t) || time - t > MotionRules.Tolerance) low = mid + 1;
            else high = mid;
        }

        return low < keys.Count && Math.Abs(keys[low].T - time) <= MotionRules.Tolerance ? low : -1;
    }

    /// <summary>
    /// 곡선 위의 값·접선으로 키를 끼운 목록(마야 Insert Key — 모양이 안 변한다). 같은 시각에 키가 있으면 그 키를 대신한다.
    /// <paramref name="newKeyTangent"/>를 주면 그 모드로(키가 없던 커브의 첫 키도 그 모드). null이면 접선을 지키는 free.
    /// </summary>
    public static List<KeyAsset> WithKeyOnCurve(IReadOnlyList<KeyAsset> keys, float t, TangentMode? newKeyTangent = null)
    {
        ArgumentNullException.ThrowIfNull(keys);
        (float value, float slope) = TangentMath.OnCurve(keys, t);
        List<KeyAsset> result = keys.Where(k => Math.Abs(k.T - t) > MotionRules.Tolerance).Select(MotionKeyEdits.Clone).ToList();

        result.Add(new KeyAsset
        {
            T = t,
            V = value,
            InTangent = slope,
            OutTangent = slope,
            Tangent = newKeyTangent ?? (keys.Count == 0 ? TangentMode.Auto : TangentMode.Free),
        });

        return result;
    }

    /// <summary>선택 키의 시각에 delta를 더한다.</summary>
    public static List<(CurveRef Curve, IEnumerable<KeyAsset> Keys)> Move(
        MotionAsset motion, IEnumerable<KeyRef> keys, float deltaSeconds, Func<float, float>? snap = null)
        => Transform(motion, keys, t => t + deltaSeconds, snap, keepOriginals: false);

    /// <summary>pivot을 기준으로 선택 키의 시각을 factor배 늘린다. factor는 양수여야 한다.</summary>
    public static List<(CurveRef Curve, IEnumerable<KeyAsset> Keys)> Scale(
        MotionAsset motion, IEnumerable<KeyRef> keys, float pivotSeconds, float factor, Func<float, float>? snap = null)
    {
        if (!(factor > 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "시간 스케일은 양수여야 한다");
        }

        return Transform(motion, keys, t => pivotSeconds + (t - pivotSeconds) * factor, snap, keepOriginals: false);
    }

    /// <summary>선택 키의 사본을 offset만큼 옮겨 둔다. 원본은 그대로.</summary>
    public static List<(CurveRef Curve, IEnumerable<KeyAsset> Keys)> Duplicate(
        MotionAsset motion, IEnumerable<KeyRef> keys, float offsetSeconds, Func<float, float>? snap = null)
        => Transform(motion, keys, t => t + offsetSeconds, snap, keepOriginals: true);

    /// <summary>선택 키의 값만 바꾼다(시각은 그대로). 값 스케일·상대 입력이 쓴다.</summary>
    public static List<(CurveRef Curve, IEnumerable<KeyAsset> Keys)> MapValues(
        MotionAsset motion, IEnumerable<KeyRef> keys, Func<KeyAsset, float> map)
    {
        ArgumentNullException.ThrowIfNull(motion);
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(map);

        var byCurve = new Dictionary<CurveRef, HashSet<int>>();

        foreach (KeyRef key in keys)
        {
            if (key.Resolve(motion) is null)
            {
                continue;
            }

            if (!byCurve.TryGetValue(key.Curve, out HashSet<int>? indices))
            {
                indices = new HashSet<int>();
                byCurve[key.Curve] = indices;
            }

            indices.Add(key.Index);
        }

        var edits = new List<(CurveRef, IEnumerable<KeyAsset>)>();

        foreach ((CurveRef curveRef, HashSet<int> indices) in byCurve)
        {
            ComponentCurve curve = curveRef.Resolve(motion)!;
            var result = new List<KeyAsset>();

            for (int i = 0; i < curve.Keys.Count; i++)
            {
                KeyAsset copy = MotionKeyEdits.Clone(curve.Keys[i]);

                if (indices.Contains(i))
                {
                    copy.V = map(MotionKeyEdits.Clone(curve.Keys[i]));
                }

                result.Add(copy);
            }

            edits.Add((curveRef, result));
        }

        return edits;
    }

    /// <summary>변환 뒤 선택이 가리킬 (커브, 시각) — 편집 뒤 자리를 다시 푸는 데 쓴다.</summary>
    public static List<(CurveRef Curve, float T)> ResultingTimes(
        MotionAsset motion, IEnumerable<KeyRef> keys, Func<float, float> map, Func<float, float>? snap = null)
    {
        var result = new List<(CurveRef, float)>();

        foreach (KeyRef key in keys.Distinct())
        {
            if (key.Resolve(motion) is { } asset)
            {
                result.Add((key.Curve, Clamp(map(asset.T), snap)));
            }
        }

        return result;
    }

    // 드래그 중에는 키의 인덱스를 보존한다. 순서가 뒤집혔을 때만 시각 사본을 정렬한다.
    public static float? CollisionTime(IReadOnlyList<KeyAsset> keys)
    {
        for (int i = 1; i < keys.Count; i++)
        {
            float gap = keys[i].T - keys[i - 1].T;
            if (gap > MotionRules.Tolerance) continue;
            if (gap >= 0) return keys[i].T;
            float[] times = keys.Select(k => k.T).ToArray();
            return CollisionTime(times);
        }
        return null;
    }

    public static float? CollisionTime(Span<float> times)
    {
        times.Sort();
        for (int i = 1; i < times.Length; i++)
            if (times[i] - times[i - 1] <= MotionRules.Tolerance) return times[i];
        return null;
    }

    internal static List<(CurveRef Curve, IEnumerable<KeyAsset> Keys)> Transform(
        MotionAsset motion, IEnumerable<KeyRef> keys, Func<float, float> map, Func<float, float>? snap, bool keepOriginals)
    {
        ArgumentNullException.ThrowIfNull(motion);
        ArgumentNullException.ThrowIfNull(keys);

        var byCurve = new Dictionary<CurveRef, HashSet<int>>();

        foreach (KeyRef key in keys)
        {
            if (key.Resolve(motion) is null)
            {
                continue;
            }

            if (!byCurve.TryGetValue(key.Curve, out HashSet<int>? indices))
            {
                indices = new HashSet<int>();
                byCurve[key.Curve] = indices;
            }

            indices.Add(key.Index);
        }

        var edits = new List<(CurveRef, IEnumerable<KeyAsset>)>();

        foreach ((CurveRef curveRef, HashSet<int> indices) in byCurve)
        {
            ComponentCurve curve = curveRef.Resolve(motion)!;
            var result = new List<KeyAsset>(curve.Keys.Count + (keepOriginals ? indices.Count : 0));
            for (int i = 0; i < curve.Keys.Count; i++)
            {
                KeyAsset source = curve.Keys[i];
                bool selected = indices.Contains(i);
                if (keepOriginals || !selected) result.Add(MotionKeyEdits.Clone(source));
                if (!selected) continue;
                KeyAsset moved = MotionKeyEdits.Clone(source);
                moved.T = Clamp(map(source.T), snap);
                if (!float.IsFinite(moved.T)) return [];
                result.Add(moved);
            }

            if (CollisionTime(result) is not null) return [];
            edits.Add((curveRef, result));
        }

        return edits;
    }

    private static float Clamp(float t, Func<float, float>? snap)
    {
        float snapped = snap is null ? t : snap(t);
        return Math.Max(0f, snapped);
    }

}
