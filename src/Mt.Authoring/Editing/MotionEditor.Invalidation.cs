using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    private long _allMotionsChanged;

    // 같은 모션을 쓰는 반복 블록과 이모지 타임라인도 같은 번호로 변환을 무효화한다.
    internal long VersionOf(MotionAsset motion, bool times = false)
    {
        var token = TokenOf(motion);
        return Math.Max(_allMotionsChanged, times ? token.Times : token.Content);
    }

    private static bool TimesChanged(CurveChange change)
    {
        if (change.FromCount != change.ToCount) return true;
        for (int i = 0; i < change.Remove.Length; i++)
            if (change.Remove[i].T != change.Insert[i].T) return true;
        return false;
    }

    // 편집과 이력 이동이 같은 변경 기록을 해석한다. 조작 이름으로 실제 쓰기 범위를 추측하지 않는다.
    private MotionChangedEventArgs Invalidate(MotionChangeKind kind, HistoryChange? change)
    {
        List<CurveUpdate>? curves = null;
        bool keysOnly = true;
        void Mark(AssetToken token, bool times)
        {
            token.Content = Revision;
            if (times) token.Times = Revision;
        }

        void Visit(HistoryChange? item)
        {
            switch (item)
            {
                case ChangeGroup group:
                    foreach (var child in group.Changes) Visit(child);
                    return;
                case CurveChange axis:
                    bool moved = TimesChanged(axis);
                    Mark(axis.Target.Token, moved);
                    (curves ??= []).Add(new(axis.Target.Name, axis.Curve, moved,
                        axis.FromCount is null || axis.ToCount is null));
                    return;
                case ChannelTailChange tail:
                    Mark(tail.Target.Token, true);
                    return;
                case PreviewModeChange mode:
                    Mark(mode.Target.Token, false);
                    return;
                case DurationChange duration:
                    Mark(duration.Target.Token, false);
                    break;
                case HeaderChange header:
                    Mark(header.Token, false);
                    break;
                case ListChange<MotionAsset> motions:
                    foreach (var slot in motions.Insert.Concat(motions.Remove)) Mark(slot.Token!, true);
                    break;
                case ListChange<EmojiAsset> emojis:
                    foreach (var slot in emojis.Insert.Concat(emojis.Remove)) Mark(slot.Token!, true);
                    break;
                case ListChange<SceneAsset> or ListChange<ClipAsset>:
                    break;
                default:
                    _allMotionsChanged = Revision;
                    break;
            }
            keysOnly = false;
        }

        Visit(change);
        return keysOnly && curves is not null
            ? new MotionChangedEventArgs(MotionChangeKind.Keys, curves.AsReadOnly())
            : new MotionChangedEventArgs(kind);
    }
}
