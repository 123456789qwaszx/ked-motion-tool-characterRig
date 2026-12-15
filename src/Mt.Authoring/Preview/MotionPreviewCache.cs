using System.Runtime.CompilerServices;
using Ked.Presentation.Core;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Rig;

namespace Mt.Authoring.Preview;

/// <summary>같은 이모지에서 변환한 수명 재생용 정의와 전체 타임라인.</summary>
public readonly record struct EmojiPreviewSource(EmojiRigFrame Frame, EmojiDefinition? Definition, EmojiClip? Timeline, string? Why);

/// <summary>한 뷰포트가 보는 모션과 이모지의 변환 결과만 재사용한다. 포즈, 뮤트, 재생 시각은 매번 새로 적용한다.</summary>
public sealed class MotionPreviewCache(MotionEditor editor)
{
    private sealed record Converted(long Version, MotionClip Clip);
    private readonly ConditionalWeakTable<MotionAsset, Converted> _clips = new();
    internal int ConversionCount { get; private set; }

    public TangentPreview? Preview { get; private set; }
    private MotionClip? _previewClip;
    private (EmojiAsset Asset, long Version, EmojiPreviewSource Source)? _emoji;

    public void SetPreview(TangentPreview? preview)
    {
        Preview = preview;
        _previewClip = null;
        _emoji = null;
    }

    private bool CanReuseConversions() => !editor.IsEditing && !editor.IsRestoring;

    public EmojiPreviewSource GetEmoji(EmojiAsset emoji, EmojiRigFrame frame)
    {
        bool reuse = CanReuseConversions();
        long version = editor.VersionOf(emoji.Timeline);
        if (reuse && _emoji is { } cached && cached.Version == version && ReferenceEquals(cached.Asset, emoji)
            && ReferenceEquals(cached.Source.Frame.Dto, frame.Dto))
            return cached.Source;

        var input = Preview is { } preview && ReferenceEquals(preview.Source, emoji.Timeline)
            ? emoji.WithTimeline(preview.Motion) : emoji;
        var definition = EmojiPreview.Definition(input, frame, out string? why);
        var source = new EmojiPreviewSource(frame, definition, EmojiPreview.Timeline(input, frame), why);
        if (reuse) _emoji = (emoji, version, source);
        return source;
    }

    internal MotionClip Get(MotionAsset motion)
    {
        bool reuse = CanReuseConversions();
        // 같은 그래프를 쓰는 반복 블록과 잔상도 이 포인터 위치에서 변환한 결과를 함께 읽는다.
        if (Preview is { } preview && ReferenceEquals(preview.Source, motion))
            return _previewClip ??= MotionAssetCodec.ToClip(preview.Motion, skipEmojiOnly: true);

        if (!reuse)
            return MotionAssetCodec.ToClip(motion, skipEmojiOnly: true);

        long version = editor.VersionOf(motion);
        if (!_clips.TryGetValue(motion, out var converted) || converted.Version != version)
        {
            converted = new(version, MotionAssetCodec.ToClip(motion, skipEmojiOnly: true));
            _clips.AddOrUpdate(motion, converted);
            ConversionCount++;
        }
        return converted.Clip;
    }
}
