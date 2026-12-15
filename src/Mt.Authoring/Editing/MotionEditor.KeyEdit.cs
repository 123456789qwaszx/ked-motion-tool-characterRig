using Ked.Presentation.Core;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    // 키 명령은 기존 축을 고치거나 채널을 뒤에 붙인다. 첫 키의 재생 기준도 같은 조작이다.
    // 기존 채널 삭제·재배치 등은 이 편집에 섞지 않는다.
    private sealed class KeyEdit
    {
        private readonly Dictionary<MotionAsset, (int Channels, MotionChannelMode Mode)> _motions = new();
        private readonly Dictionary<(MotionAsset Motion, CurveRef Curve), ComponentCurve?> _before = new();

        public bool Failed { get; set; }

        public void Track(MotionAsset motion) => _motions.TryAdd(motion, (motion.Channels.Count, motion.PreviewMode));

        public void Track(MotionAsset motion, CurveRef curve)
        {
            if (_before.ContainsKey((motion, curve))) return;
            if (!Enum.IsDefined(curve.Axis)) throw new ArgumentOutOfRangeException(nameof(curve));
            var channel = motion.Channels.SingleOrDefault(c => c.Node == curve.Node && c.Kind == curve.Kind);
            var current = channel?.Get(curve.Axis);
            Track(motion);
            _before.Add((motion, curve), current is null ? null :
                new ComponentCurve { Keys = current.Keys.ConvertAll(MotionKeyEdits.Clone) });
        }

        public void Normalize()
        {
            foreach (var (motion, curve) in _before.Keys)
                if (ChannelKinds.IsAlwaysStepped(curve.Kind) && curve.Resolve(motion) is { } component)
                    EnforceStepped(curve.Kind, component);
        }

        public void Rollback()
        {
            foreach (var ((motion, curve), original) in _before)
                motion.FindChannel(curve.Node, curve.Kind)?.Set(curve.Axis, original);

            foreach (var (motion, start) in _motions)
            {
                motion.PreviewMode = start.Mode;
                motion.Channels.RemoveRange(start.Channels, motion.Channels.Count - start.Channels);
            }
        }

        public HistoryChange? Finish(MotionEditor editor)
        {
            if (Failed) throw new InvalidOperationException("실패한 키 편집은 확정할 수 없습니다.");
            Normalize();
            var undo = new List<HistoryChange>();
            foreach (var ((motion, curve), before) in _before)
            {
                var target = new MotionTarget(motion.Name, editor.TokenOf(motion));
                if (Difference(target, curve, before, curve.Resolve(motion)) is { } change)
                    undo.Add(change);
            }

            // 취소할 때 축부터 비우고 맨 끝 채널부터 뺀다. 다시 실행할 때는 반대 순서다.
            foreach (var (motion, start) in _motions)
            {
                var target = new MotionTarget(motion.Name, editor.TokenOf(motion));
                for (int i = motion.Channels.Count - 1; i >= start.Channels; i--)
                {
                    var channel = motion.Channels[i];
                    undo.Add(new ChannelTailChange(target, i, channel.Node, channel.Kind, Remove: true));
                }
                if (motion.PreviewMode != start.Mode)
                    undo.Add(new PreviewModeChange(target, motion.PreviewMode, start.Mode));
            }

            return undo.Count switch
            {
                0 => null,
                1 => undo[0],
                _ => new ChangeGroup(undo.ToArray()),
            };
        }
    }

    private void TrackCurve(MotionAsset motion, CurveRef curve) => _edit?.Keys?.Track(motion, curve);

    private void EditCurves(MotionAsset motion, IEnumerable<CurveRef> curves, Action change)
        => KeyBatch(() =>
        {
            foreach (var curve in curves) TrackCurve(motion, curve);
            change();
        });

    private sealed record PreviewModeChange(MotionTarget Target, MotionChannelMode From, MotionChannelMode To) : HistoryChange
    {
        public override HistoryChange Apply(MotionEditor editor)
        {
            var motion = Target.Resolve(editor);
            if (motion.PreviewMode != From) throw new InvalidOperationException("재생 기준이 이력과 다릅니다.");
            motion.PreviewMode = To;
            return new PreviewModeChange(Target, To, From);
        }
    }

    private sealed record ChannelTailChange(MotionTarget Target, int Index, string Node, ChannelKind Kind, bool Remove)
        : HistoryChange
    {
        public override HistoryChange Apply(MotionEditor editor)
        {
            var motion = Target.Resolve(editor);
            var channels = motion.Channels;
            if (Remove)
            {
                if (channels.Count != Index + 1 || channels[Index] is not { X: null, Y: null, Z: null } channel ||
                    channel.Node != Node || channel.Kind != Kind)
                    throw new InvalidOperationException("키가 만들었던 채널의 순서나 내용이 바뀌었습니다.");
                channels.RemoveAt(Index);
            }
            else
            {
                if (channels.Count != Index || motion.FindChannel(Node, Kind) is not null)
                    throw new InvalidOperationException("키를 복원할 채널 위치가 바뀌었습니다.");
                channels.Add(new ChannelAsset { Node = Node, Kind = Kind });
            }
            return this with { Remove = !Remove };
        }
    }
}
