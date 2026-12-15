using System.Runtime.CompilerServices;
using Mt.Authoring.Model;
using Mt.Authoring.Serialization;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    // 각 기록은 현재 상태를 확인하고 한 방향으로 적용한 뒤 반대 방향의 기록을 돌려준다.
    private abstract record HistoryChange
    {
        public abstract HistoryChange Apply(MotionEditor editor);
    }

    private sealed record ChangeGroup(HistoryChange[] Changes) : HistoryChange
    {
        public override HistoryChange Apply(MotionEditor editor)
        {
            var inverse = new HistoryChange[Changes.Length];
            int done = 0;
            try
            {
                for (; done < Changes.Length; done++)
                    inverse[^(done + 1)] = Changes[done].Apply(editor);
                return new ChangeGroup(inverse);
            }
            catch
            {
                // 뒤쪽 축이 거부돼도 먼저 적용한 축과 채널은 원래 상태로 되돌린다.
                for (int i = Changes.Length - done; i < Changes.Length; i++)
                    inverse[i].Apply(editor);
                throw;
            }
        }
    }

    // 이름 변경과 문서 복원을 넘어 같은 자산을 찾되, 이력이 모델 자체를 붙잡지는 않는다.
    private sealed class AssetToken
    {
        public long Content;
        public long Times;
    }
    private readonly ConditionalWeakTable<object, AssetToken> _tokens = new();
    private AssetToken TokenOf(object asset) => _tokens.GetValue(asset, static _ => new AssetToken());

    private sealed record Snapshot(byte[] Bytes, AssetToken[] Tokens) : HistoryChange
    {
        public override HistoryChange Apply(MotionEditor editor)
        {
            var inverse = editor._committed ?? editor.Capture();
            editor.Restore(this);
            return inverse;
        }
    }

    internal int SnapshotCount { get; private set; }

    private int _restoreCount;
    internal (int Writes, int Reads) SnapshotIo => (SnapshotCount, _restoreCount);

    private static IEnumerable<object> Identities(MotionDocument doc)
        => doc.AllMotions.Cast<object>().Concat(doc.Scenes).Concat(doc.Clips)
            .Concat(doc.Scenes.SelectMany(Children)).Concat(doc.Clips.SelectMany(Children));

    private static IEnumerable<object> Children(object owner) => owner switch
    {
        ClipAsset clip => clip.Tracks.SelectMany(t => t.Blocks),
        SceneAsset scene => scene.Objects,
        _ => [],
    };

    private Snapshot Capture()
    {
        SnapshotCount++;
        return new Snapshot(MotionDocumentJson.Snapshot(Document), Identities(Document).Select(TokenOf).ToArray());
    }

    private void Restore(Snapshot snapshot)
    {
        _restoreCount++;
        var restored = MotionDocumentJson.Restore(snapshot.Bytes);
        BindTokens(restored, snapshot.Tokens);
        Document = restored;
    }

    private void BindTokens(MotionDocument document, AssetToken[] tokens)
    {
        int index = 0;
        foreach (var asset in Identities(document))
            _tokens.AddOrUpdate(asset, tokens[index++]);
    }

    private readonly record struct MotionTarget(string Name, AssetToken Token)
    {
        public MotionAsset Resolve(MotionEditor editor)
        {
            if (editor.Document.Find(Name) is not { } motion || editor.TokenOf(motion) != Token)
                throw new InvalidOperationException("이력의 대상 모션이 바뀌었습니다.");
            return motion;
        }
    }

    private sealed record DurationChange(MotionTarget Target, float From, float To) : HistoryChange
    {
        public override HistoryChange Apply(MotionEditor editor)
        {
            var motion = Target.Resolve(editor);
            if (motion.Duration != From) throw new InvalidOperationException("모션 길이가 이력과 다릅니다.");
            motion.Duration = To;
            return new DurationChange(Target, To, From);
        }
    }

    // 단독 명령만 이 길로 온다. 바깥 묶음이나 제스처가 있으면 그 작업이 복원을 책임진다.
    private void CommitLocal(HistoryChange inverse, MotionChangeKind kind)
    {
        _committed = null;
        RecordCommit(inverse, Array.Empty<ExternalEdit>());
        Notify(kind, inverse);
    }

    private void ChangeDuration(MotionAsset motion, float seconds)
    {
        EnsureBoundary();
        if (!float.IsFinite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (motion.Duration == seconds) return;
        var inverse = new DurationChange(new MotionTarget(motion.Name, TokenOf(motion)), seconds, motion.Duration);
        motion.Duration = seconds;
        CommitLocal(inverse, MotionChangeKind.Metadata);
    }
}
