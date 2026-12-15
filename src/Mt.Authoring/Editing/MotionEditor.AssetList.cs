using Mt.Authoring.Model;
using Mt.Authoring.Serialization;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    // 이모지의 키 이력은 타임라인을 가리킨다. 채널은 부모 모션의 식별자와 목록 위치로 찾는다.
    private static object IdentityOf(object asset) => asset is EmojiAsset emoji ? emoji.Timeline : asset;

    private sealed record AssetSlot(int Index, AssetToken? Token, AssetToken[] ChildTokens, byte[] Bytes)
    {
        public static AssetSlot Read<T>(MotionEditor editor, int index, T item) where T : class
            => new(index, item is ChannelAsset ? null : editor.TokenOf(IdentityOf(item)),
                Children(item).Select(editor.TokenOf).ToArray(), MotionDocumentJson.Pack(item));

        public T Materialize<T>(MotionEditor editor) where T : class
        {
            var item = MotionDocumentJson.Unpack<T>(Bytes);
            Bind(editor, item);
            return item;
        }

        public void Bind(MotionEditor editor, object item)
        {
            if (Token is not null) editor._tokens.AddOrUpdate(IdentityOf(item), Token);
            int index = 0;
            foreach (var child in Children(item)) editor._tokens.AddOrUpdate(child, ChildTokens[index++]);
        }

        public bool SameValue(AssetSlot slot) => Index == slot.Index && Bytes.AsSpan().SequenceEqual(slot.Bytes);
    }

    // get은 현재 편집기에서 목록을 다시 찾는다. 기록에 문서·목록·편집기 자체를 보관하지 않는다.
    private sealed record ListChange<T>(Func<MotionEditor, List<T>> Get, int Count, AssetSlot[] Remove, AssetSlot[] Insert)
        : HistoryChange where T : class
    {
        public override HistoryChange Apply(MotionEditor editor)
        {
            var list = Get(editor);
            if (list.Count != Count) throw new InvalidOperationException("자산 개수가 이력과 다릅니다.");
            foreach (var slot in Remove)
            {
                var actual = AssetSlot.Read(editor, slot.Index, list[slot.Index]);
                if (actual.Token != slot.Token || !actual.ChildTokens.AsSpan().SequenceEqual(slot.ChildTokens) || !actual.SameValue(slot))
                    throw new InvalidOperationException("복원할 자산의 위치나 내용이 바뀌었습니다.");
            }

            // 모든 검사와 역직렬화를 먼저 마친다. 뒤에서부터 빼고 앞에서부터 넣어 원래 순서를 보존한다.
            var restored = Array.ConvertAll(Insert, slot => slot.Materialize<T>(editor));
            for (int i = Remove.Length - 1; i >= 0; i--) list.RemoveAt(Remove[i].Index);
            for (int i = 0; i < Insert.Length; i++) list.Insert(Insert[i].Index, restored[i]);
            return new ListChange<T>(Get, list.Count, Insert, Remove);
        }
    }

    // 목록의 처음 순서는 편집 중에만 유지한다. 실제로 쓴 항목만 독립적인 값으로 보관한다.
    private sealed class ListDraft<T>(MotionEditor editor, Func<MotionEditor, List<T>> get) : IAssetDraft where T : class
    {
        private readonly T[] _order = get(editor).ToArray();
        private readonly Dictionary<T, AssetSlot?> _touched = new(ReferenceEqualityComparer.Instance);

        public void Track(T item)
        {
            if (_touched.ContainsKey(item)) return;
            int index = Array.IndexOf(_order, item);
            _touched.Add(item, index < 0 ? null : AssetSlot.Read(editor, index, item));
        }

        public void Rollback()
        {
            var list = get(editor);
            list.Clear();
            foreach (var item in _order)
                list.Add(_touched.GetValueOrDefault(item)?.Materialize<T>(editor) ?? item);
        }

        public HistoryChange? Finish()
        {
            var list = get(editor);
            var before = _touched.Values.OfType<AssetSlot>().OrderBy(slot => slot.Index).ToArray();
            var after = new List<AssetSlot>();
            for (int index = 0; index < list.Count; index++)
            {
                var item = list[index];
                if (!_touched.ContainsKey(item)) continue;
                if (item is MotionAsset motion) StepAlwaysSteppedChannels(motion);
                if (item is EmojiAsset emoji) StepAlwaysSteppedChannels(emoji.Timeline);
                after.Add(AssetSlot.Read(editor, index, item));
            }

            if (list.Count - after.Count != _order.Length - before.Length)
                throw new InvalidOperationException("기록하지 않은 자산 추가 또는 삭제가 있습니다.");

            if (before.Length == after.Count && before.Zip(after).All(pair => pair.First.SameValue(pair.Second)))
            {
                // 같은 내용으로 가져오기 교체 시 이전 키 이력이 계속 같은 대상을 가리킨다.
                foreach (var slot in before) slot.Bind(editor, list[slot.Index]);
                return null;
            }
            return new ListChange<T>(get, list.Count, after.ToArray(), before);
        }
    }
}
