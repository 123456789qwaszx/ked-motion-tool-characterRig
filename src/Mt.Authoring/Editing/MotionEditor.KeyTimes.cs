using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    // 슬라이더와 잔상이 현재 모션의 시각을 공유한다. 전체와 선택 축을 한 벌씩만 유지한다.
    private MotionAsset? _timeMotion;
    private long _timeRevision;
    private IReadOnlyList<float>? _allTimes;
    private HashSet<CurveRef>? _timeCurves;
    private IReadOnlyList<float>? _curveTimes;

    public IReadOnlyList<float> TimesFor(MotionAsset motion, IReadOnlySet<CurveRef>? curves = null)
    {
        if (IsEditing || IsRestoring)
            return curves is null ? KeyTimes.All(motion) : KeyTimes.ForCurves(motion, curves);

        if (!ReferenceEquals(_timeMotion, motion) || _timeRevision != Revision)
        {
            _timeMotion = motion;
            _timeRevision = Revision;
            _allTimes = _curveTimes = null;
        }

        if (curves is null) return _allTimes ??= KeyTimes.All(motion).AsReadOnly();
        if (_curveTimes is null || !_timeCurves!.SetEquals(curves))
        {
            _timeCurves = curves.ToHashSet();
            _curveTimes = KeyTimes.ForCurves(motion, curves).AsReadOnly();
        }
        return _curveTimes;
    }
}
