using System.Globalization;
using System.Text.Json;
using Ked.Presentation.Core;
using Mt.Authoring.Model;
using Mt.Authoring.Rig;

namespace Mt.App.Services;

// Story Tools의 --preview= 는 임시 재생 조건이다. 씬 또는 저작본에 기록하지 않는다.
internal sealed record MotionCue(int Version, string Motion, string Slot, string? Character, string? Pose,
    string? Face, float? Depth, bool? Left, bool Absolute, bool Flip, float Length, float Strength)
{
    public MotionPlay Play => new(Absolute ? MotionChannelMode.Absolute : MotionChannelMode.Relative, Length, Strength, Flip);

    public static MotionCue? Decode(string? encoded, string? expected)
    {
        if (encoded is not { Length: > 0 and <= 12000 } || string.IsNullOrEmpty(expected)) return null;
        try
        {
            var cue = JsonSerializer.Deserialize<MotionCue>(Convert.FromBase64String(encoded));
            if (cue is not { Version: 1 } || cue.Motion != expected ||
                cue.Length is < MotionPlay.MinScale or > MotionPlay.MaxScale ||
                cue.Strength is < MotionPlay.MinScale or > MotionPlay.MaxScale ||
                (cue.Absolute && (cue.Flip || cue.Strength != 1))) return null;
            return cue;
        }
        catch (Exception ex) when (ex is JsonException or FormatException) { return null; }
    }

    public string? Picture(string? project)
    {
        static bool Segment(string? part) => !string.IsNullOrWhiteSpace(part) && part is not ("." or "..")
            && part.IndexOfAny(['/', '\\', ':']) < 0 && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        if (project == null || !Segment(Character) || !Segment(Pose) || !Segment(Face)) return null;
        string file = Path.Combine(project, "assets", "portraits", Character!, Pose!, Face + ".png");
        return File.Exists(file) ? file : null;
    }

    public void Apply(RectNodeTree template, SceneObject actor, DepthTuningFile? depth)
    {
        string key = actor.KeyOf("CharacterPortrait_Mirror");
        if (Left is { } left && template.Contains(key))
        {
            var state = template.GetState(key);
            var scale = state.LocalScale;
            template.SetState(key, state.WithLocalScale(new Vec3((left ? -1 : 1) * Math.Abs(scale.X), scale.Y, scale.Z)));
        }
        if (Depth is { } level && depth != null && NodeTargets.TrySetDepth(actor.Id, level.ToString(CultureInfo.InvariantCulture),
            false, depth.Level, out bool move, out var offset, out var size, out _))
        {
            if (move && template.Contains(actor.KeyOf(NodeTargets.DepthOffsetNodeId))) offset.ApplyTo(template);
            if (template.Contains(actor.KeyOf(NodeTargets.DepthScaleNodeId))) size.ApplyTo(template);
        }
    }
}
