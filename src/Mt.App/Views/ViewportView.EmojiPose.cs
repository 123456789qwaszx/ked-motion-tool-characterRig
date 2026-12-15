using Ked.Presentation.Core;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;
using Mt.Authoring.Rig;

namespace Mt.App.Views;

/// <summary>뷰포트가 그리는 이모지의 한 순간 — 씬의 트리(캐릭터 + 그 밑에 선 이모지) · 이모지 전체의 불투명도 · 리그마다 · 글.</summary>
internal sealed record EmojiFrameView(RectNodeTree Tree, float Alpha, IReadOnlyList<EmojiRigPose> Rigs, string Label, bool Visible, SceneObject? Host);

public sealed partial class ViewportView
{
    private EmojiRigFrame? _emojiFrame;

    private EmojiPreviewSource? EmojiSource()
    {
        if (_previewCache is null || ShownEmoji is not { } emoji) return null;
        if (_emojiFrame is null)
        {
            if (!EmojiRigFrame.TryRead(_rig ?? BuiltinTuning.RigSchemas, out var frame, out _))
                return new EmojiPreviewSource(EmojiRigFrame.Builtin, null, null, "리그 덤프에 이모지 리그가 없다");
            _emojiFrame = frame;
        }

        return _previewCache.GetEmoji(emoji, _emojiFrame);
    }

    /// <summary>이모지가 설 캐릭터 — 고른 오브젝트가 CharacterPortrait_DepthScale을 가졌으면 그것, 아니면 그런 첫 오브젝트. 없으면 null(무대 가운데).</summary>
    private SceneObject? EmojiHost(RectNodeTree tree)
    {
        if (SelectedObject is { } selected && tree.Contains(selected.KeyOf(HostNode)))
        {
            return selected;
        }

        return SceneObjects.FirstOrDefault(o => o.Visible && tree.Contains(o.KeyOf(HostNode)));
    }

    /// <summary>지금 시각의 이모지 — 씬 위에 세우고 값을 옮긴 것. 이모지를 보지 않으면 null.</summary>
    internal EmojiFrameView? EmojiNow()
    {
        if (ShownEmoji is not { } shown || EmojiSource() is not { } source)
        {
            return null;
        }

        EmojiAsset emoji = PreviewEmojiPlacement(shown);
        RectNodeTree tree = _template?.Clone() ?? new RectNodeTree(new RectSpace(_stageSize, Vec2.Half));
        SceneObject? host = EmojiHost(tree);
        // 인물이 있으면 그 캐릭터의 머리에 세운다(런타임의 로케이터 표 — 보기에만 읽는다). 없으면 무대 가운데.
        EmojiPreview.Attach(tree, emoji, source.Frame, EmojiKeyPrefix, host?.KeyOf(HostNode), _emojiFacingLeft, host is null ? null : _emojiLocators.Resolve(host.Character));

        EmojiClip? clip;
        float frame;
        string label;
        bool visible = true;

        if (_emojiLife)
        {
            if (source.Definition is not { } definition)
            {
                return new EmojiFrameView(tree, 1f, Array.Empty<EmojiRigPose>(), $"이모지 {emoji.Name} — 런타임이 읽지 못한다: {source.Why}", false, host);
            }

            EmojiMoment moment = LifeMoment(definition);
            clip = moment.Clip;
            frame = moment.Frame;
            visible = moment.Phase != EmojiPhase.Done;
            label = $"이모지 {emoji.Name} · 수명 — {PhaseLabel(moment.Phase)}{(clip is null ? "" : $" {clip.Name} {frame:0.#}/{clip.Length}fr")}";
        }
        else
        {
            clip = source.Timeline;
            frame = EmojiTimelineFrame(emoji);
            label = clip is null
                ? $"이모지 {emoji.Name} · 타임라인 — 런타임이 읽지 못한다: {source.Why}"
                : $"이모지 {emoji.Name} · 타임라인 {frame:0.#}/{emoji.LastFrame}fr";
        }

        (float alpha, IReadOnlyList<EmojiRigPose> rigs) = EmojiPreview.Apply(tree, EmojiKeyPrefix, emoji, source.Frame, clip, frame, source.Definition, _emojiFacingLeft, _emojiFlip);
        ApplyEmojiDrag(tree, emoji);

        string side = (!_emojiFacingLeft ? "" : emoji.FixedSide ? " · 왼쪽을 보는 인물(방향을 따르지 않는다)" : " · 왼쪽을 보는 인물 — 거울")
                      + (_emojiFlip ? " · 반대쪽(flip)" : "");
        return new EmojiFrameView(tree, alpha, rigs, label + (host is null ? " · 캐릭터가 없어 무대 가운데" : $" · {host.Id}의 발") + side, visible, host);
    }

    private EmojiAsset PreviewEmojiPlacement(EmojiAsset emoji)
    {
        // 기본값을 끄는 중이면 그 값만 바꾼 사본으로 세운다(문서는 놓을 때 바뀐다).
        if (_emojiManip is { Key: false, Moved: true } basing)
        {
            EmojiManipItem? whole = basing.Items.FirstOrDefault(i => i.Rig.Length == 0);
            emoji = new EmojiAsset
            {
                Name = emoji.Name,
                OffsetX = whole?.NowX ?? emoji.OffsetX,
                OffsetY = whole?.NowY ?? emoji.OffsetY,
                Timeline = emoji.Timeline, Spans = emoji.Spans, FixedSide = emoji.FixedSide,
                Rigs = emoji.Rigs.Select(r => basing.Items.FirstOrDefault(i => i.Rig == r.Name) is { } item
                    ? new EmojiRigAsset { Name = r.Name, Images = r.Images, PlaceX = item.NowX, PlaceY = item.NowY, Scale = item.NowSx, Rotation = item.NowRotation, Upright = r.Upright }
                    : r).ToList(),
            };
        }
        return emoji;
    }

    private void ApplyEmojiDrag(RectNodeTree tree, EmojiAsset emoji)
    {
        // 키를 끄는 중이면 그 노드들의 지금 값만 덮는다(키는 놓을 때 들어간다). 이모지 전체의 자리는 머리에서의 자리에 더한 것이다.
        if (_emojiManip is { Key: true, Moved: true } keying)
        {
            foreach (EmojiManipItem item in keying.Items)
            {
                if (!tree.Contains(item.Node))
                {
                    continue;
                }

                bool whole = item.Rig.Length == 0;
                RectNodeState state = tree.GetState(item.Node)
                    .WithAnchoredPosition(new Vec2((whole ? emoji.OffsetX : 0f) + item.NowX, (whole ? emoji.OffsetY : 0f) + item.NowY))
                    .WithLocalScale(new Vec3(item.NowSx, item.NowSy, 1f))
                    .WithLocalEuler(new Vec3(0f, 0f, item.NowRotation));
                tree.SetState(item.Node, state);
            }
        }
    }

    private static string PhaseLabel(EmojiPhase phase) => phase switch
    {
        EmojiPhase.Main => "한 번",
        EmojiPhase.In => "등장",
        EmojiPhase.Hold => "머묾",
        EmojiPhase.Out => "퇴장",
        _ => "끝 — 사라졌다",
    };
}
