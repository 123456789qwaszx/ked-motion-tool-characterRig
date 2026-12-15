using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.Authoring.Editing;

public sealed partial class MotionEditor
{
    public string DuplicateMotion(string name, bool mirror = false)
    {
        var source = RequireExported(name);
        var copy = MotionTransforms.Copy(source);
        if (mirror) MotionTransforms.MirrorCopy(copy);
        copy.Name = MotionNames.Unique(Document, MotionNames.Sanitize(name) + (mirror ? "_mirror" : "_copy"));
        Mutate(MotionChangeKind.Structure, copy, () => Document.Motions.Insert(Document.Motions.IndexOf(source) + 1, copy));
        return copy.Name;
    }

    public void Retime(string name, float duration)
    {
        var source = RequireExported(name);
        if (source.Duration == duration) return;
        var copy = MotionTransforms.Retime(source, duration);
        Mutate(MotionChangeKind.Metadata, source, () =>
        {
            source.Duration = copy.Duration;
            source.Channels = copy.Channels;
        });
    }

    public List<KeyRef> TransformKeys(string name, IReadOnlyList<KeyRef> selection, KeyOperation op, float factor = 1)
    {
        var edits = MotionTransforms.Transform(RequireExported(name), selection, op, factor, out var moved);
        SetKeysMany(name, edits);
        return moved;
    }
}
