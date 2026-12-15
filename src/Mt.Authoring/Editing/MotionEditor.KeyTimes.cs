using System.Runtime.CompilerServices;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    // 자산당 전체 시각과 마지막 선택 축 한 벌만 둔다. 제거된 모션을 캐시가 붙들지 않는다.
    private sealed class TimeCache
    {
        public long Version;
        public IReadOnlyList<float>? All;
        public HashSet<CurveRef>? Curves;
        public IReadOnlyList<float>? Selected;
    }

    private readonly ConditionalWeakTable<MotionAsset, TimeCache> _times = new();

    public IReadOnlyList<float> TimesFor(MotionAsset motion, IReadOnlySet<CurveRef>? curves = null)
    {
        if (IsEditing || IsRestoring)
            return curves is null ? KeyTimes.All(motion) : KeyTimes.ForCurves(motion, curves);

        var cache = _times.GetOrCreateValue(motion);
        long version = VersionOf(motion, times: true);
        if (cache.Version != version)
        {
            cache.Version = version;
            cache.All = cache.Selected = null;
        }

        if (curves is null) return cache.All ??= KeyTimes.All(motion).AsReadOnly();
        if (cache.Selected is null || !cache.Curves!.SetEquals(curves))
        {
            cache.Curves = curves.ToHashSet();
            cache.Selected = KeyTimes.ForCurves(motion, curves).AsReadOnly();
        }
        return cache.Selected;
    }
}
