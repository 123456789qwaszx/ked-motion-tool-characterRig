using Ked.Presentation.Core;
using Mt.Authoring.Model;
using Mt.Authoring.Serialization;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    private interface IAssetDraft
    {
        HistoryChange? Finish();
        void Rollback();
    }

    private sealed class AssetEdit(MotionEditor editor)
    {
        private readonly List<IAssetDraft> _drafts = new();

        private T Get<T>(Func<T> create) where T : class, IAssetDraft
        {
            foreach (var draft in _drafts)
                if (draft is T existing) return existing;
            var added = create();
            _drafts.Add(added);
            return added;
        }

        public void Track(object asset)
        {
            switch (asset)
            {
                case MotionAsset motion when EmojiAsset.IsTimelineName(motion.Name, out string name):
                    Track(editor.RequireEmoji(name));
                    break;
                case MotionAsset motion:
                    Get(() => new ListDraft<MotionAsset>(editor, static e => e.Document.Motions)).Track(motion);
                    break;
                case EmojiAsset emoji:
                    Get(() => new ListDraft<EmojiAsset>(editor, static e => e.Document.Emojis)).Track(emoji);
                    break;
                case SceneAsset scene:
                    Get(() => new ListDraft<SceneAsset>(editor, static e => e.Document.Scenes)).Track(scene);
                    break;
                case ClipAsset clip:
                    Get(() => new ListDraft<ClipAsset>(editor, static e => e.Document.Clips)).Track(clip);
                    break;
                default:
                    throw new InvalidOperationException($"등록되지 않은 자산 형식입니다. {asset.GetType().Name}");
            }
        }

        public void TrackSettings() => Get(() => new SettingsDraft(editor.Document));

        // 단독 명령에만 사용한다. 다른 구조 변경과 묶이면 시작 시점의 상위 자산을 한 번 잡는다.
        public void TrackHeader(MotionAsset motion)
            => _drafts.Add(new HeaderDraft(motion, editor.TokenOf(motion)));

        public void TrackChannel(MotionAsset motion, ChannelAsset channel)
        {
            var target = new MotionTarget(motion.Name, editor.TokenOf(motion));
            var draft = new ListDraft<ChannelAsset>(editor, e => target.Resolve(e).Channels);
            draft.Track(channel);
            _drafts.Add(draft);
        }

        public void Rollback()
        {
            for (int i = _drafts.Count - 1; i >= 0; i--) _drafts[i].Rollback();
        }

        public HistoryChange? Finish()
        {
            var changes = _drafts.Select(d => d.Finish()).OfType<HistoryChange>().ToArray();
            return changes.Length switch
            {
                0 => null,
                1 => changes[0],
                _ => new ChangeGroup(changes),
            };
        }
    }

    private void TrackAsset(object asset) => _edit?.Assets?.Track(asset);

    private void Mutate(MotionChangeKind kind, object asset, Action change) => AssetBatch(kind, () =>
    {
        TrackAsset(asset);
        change();
    });

    private void MutateSettings(Action change) => AssetBatch(MotionChangeKind.Document, () =>
    {
        _edit!.Assets?.TrackSettings();
        change();
    });

    private void MutateHeader(MotionAsset motion, Action change)
    {
        if (_edit is not null) Mutate(MotionChangeKind.Metadata, motion, change);
        else AssetBatch(MotionChangeKind.Metadata, () =>
        {
            _edit!.Assets!.TrackHeader(motion);
            change();
        });
    }

    private void MutateChannel(MotionAsset motion, ChannelAsset channel, Action change)
    {
        if (_edit is not null) Mutate(MotionChangeKind.Structure, motion, change);
        else AssetBatch(MotionChangeKind.Structure, () =>
        {
            _edit!.Assets!.TrackChannel(motion, channel);
            change();
        });
    }

    private readonly record struct MotionHeader(string Name, MotionEnd End, MotionChannelMode Mode)
    {
        public MotionHeader(MotionAsset motion) : this(motion.Name, motion.End, motion.PreviewMode) { }

        public void Set(MotionAsset motion)
            => (motion.Name, motion.End, motion.PreviewMode) = (Name, End, Mode);
    }

    private sealed class HeaderDraft(MotionAsset motion, AssetToken token) : IAssetDraft
    {
        private readonly MotionHeader _before = new(motion);
        public void Rollback() => _before.Set(motion);
        public HistoryChange? Finish()
            => new MotionHeader(motion) == _before ? null : new HeaderChange(token, new MotionHeader(motion), _before);
    }

    private sealed record HeaderChange(AssetToken Token, MotionHeader From, MotionHeader To) : HistoryChange
    {
        public override HistoryChange Apply(MotionEditor editor)
        {
            var motion = new MotionTarget(From.Name, Token).Resolve(editor);
            if (new MotionHeader(motion) != From) throw new InvalidOperationException("모션 속성이 이력과 다릅니다.");
            To.Set(motion);
            return new HeaderChange(Token, To, From);
        }
    }

    private sealed record Settings(RigSchemasReference? RigSchemas, FileReference? BaseResolution, SchemaPrint? BuiltOn)
    {
        public static byte[] Read(MotionDocument doc)
            => MotionDocumentJson.Pack(new Settings(doc.RigSchemas, doc.BaseResolution, doc.BuiltOn));

        public static void Restore(MotionDocument doc, byte[] bytes)
            => (doc.RigSchemas, doc.BaseResolution, doc.BuiltOn) = MotionDocumentJson.Unpack<Settings>(bytes);
    }

    private sealed class SettingsDraft(MotionDocument doc) : IAssetDraft
    {
        private readonly byte[] _before = Settings.Read(doc);
        public void Rollback() => Settings.Restore(doc, _before);

        public HistoryChange? Finish()
        {
            var after = Settings.Read(doc);
            return after.AsSpan().SequenceEqual(_before) ? null : new SettingsChange(after, _before);
        }
    }

    private sealed record SettingsChange(byte[] From, byte[] To) : HistoryChange
    {
        public override HistoryChange Apply(MotionEditor editor)
        {
            if (!Settings.Read(editor.Document).AsSpan().SequenceEqual(From))
                throw new InvalidOperationException("문서 설정이 이력과 다릅니다.");
            Settings.Restore(editor.Document, To);
            return new SettingsChange(To, From);
        }
    }
}
