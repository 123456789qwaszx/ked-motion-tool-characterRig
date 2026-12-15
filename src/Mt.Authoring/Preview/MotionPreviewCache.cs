using Ked.Presentation.Core;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.Authoring.Preview;

/// <summary>한 뷰포트가 보는 모션의 변환 결과만 재사용한다. 포즈, 뮤트, 재생 시각은 매번 새로 적용한다.</summary>
public sealed class MotionPreviewCache(MotionEditor editor)
{
    private readonly Dictionary<MotionAsset, MotionClip> _clips = new();
    private long _revision = editor.Revision;
    private MotionDocument _document = editor.Document;

    public TangentPreview? Preview { get; private set; }
    private MotionClip? _previewClip;

    public void SetPreview(TangentPreview? preview)
    {
        Preview = preview;
        _previewClip = null;
    }

    internal MotionClip Get(MotionAsset motion)
    {
        // 알림을 먼저 받은 패널도 새 값을 읽어야 한다. 취소하면 같은 Revision에 다른 문서가 올 수 있다.
        if (_revision != editor.Revision || !ReferenceEquals(_document, editor.Document))
        {
            _clips.Clear();
            _revision = editor.Revision;
            _document = editor.Document;
        }

        // 같은 그래프를 쓰는 반복 블록과 잔상도 이 포인터 위치에서 변환한 결과를 함께 읽는다.
        if (Preview is { } preview && ReferenceEquals(preview.Source, motion))
            return _previewClip ??= MotionAssetCodec.ToClip(preview.Motion, skipEmojiOnly: true);

        // 묶음 편집과 트윈 드래그는 확정 전까지 Revision이 그대로다.
        if (editor.IsEditing || editor.IsRestoring)
            return MotionAssetCodec.ToClip(motion, skipEmojiOnly: true);

        if (!_clips.TryGetValue(motion, out MotionClip? clip))
        {
            clip = MotionAssetCodec.ToClip(motion, skipEmojiOnly: true);
            _clips.Add(motion, clip);
        }

        return clip;
    }
}
