using Ked.Presentation.Core;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;

namespace Mt.Authoring.Tests;

public class MotionTransformsTests
{
    private static readonly CurveRef X = new("body", ChannelKind.Position, Axis.X);
    [Fact]
    public void CueSamplesRuntimeLengthStrengthFlipAndRestore()
    {
        var template = Mt.Authoring.Rig.RigSchemaFile.Load(Fixtures.PathOf("rig-schemas.json")).BuildTree("character");
        const string node = "CharacterPortrait_Track_Move";
        var motion = Fixtures.NodBowDocument().Find("nod")!;
        var play = new MotionPlay(MotionChannelMode.Relative, length: 2, strength: .5f, flip: true);
        var channel = motion.Channels.Single(c => c.Node == node);
        channel.X = channel.Y;
        var middle = MotionPreview.Pose(template, motion, .6, play).GetState(node);
        Assert.Equal(9f, middle.AnchoredPosition.X, 4);
        Assert.Equal(-9f, middle.AnchoredPosition.Y, 4);
        Assert.Equal(0f, MotionPreview.Pose(template, motion, 1.3, play).GetState(node).AnchoredPosition.Y, 4);
    }

    private static MotionEditor Editor()
    {
        var editor = new MotionEditor(new MotionDocument());
        var motion = editor.AddMotion("test", "character", 1);
        motion.Channels.Add(new ChannelAsset { Node = "body", Kind = ChannelKind.Position, X = new ComponentCurve
        {
            Keys = [new() { T = 0, V = 0 }, new() { T = .2f, V = 2, InTangent = 4, OutTangent = 3, Broken = true }, new() { T = 1, V = 0 }]
        } });
        return editor;
    }

    [Fact]
    public void ReverseSwapsAndNegatesTangentsAndCanUndo()
    {
        var editor = Editor();
        var revision = editor.Revision;
        var selected = editor.TransformKeys("test", [new(X, 0), new(X, 1), new(X, 2)], KeyOperation.Reverse);
        var key = X.Resolve(editor.Document.Find("test")!)!.Keys[1];
        Assert.Equal((.8f, -3f, -4f), (key.T, key.InTangent, key.OutTangent));
        Assert.Equal(3, selected.Count);
        Assert.Equal(revision + 1, editor.Revision);
        editor.Undo();
        Assert.Equal(.2f, X.Resolve(editor.Document.Find("test")!)!.Keys[1].T);
    }

    [Fact]
    public void UniformSpacingPreservesEndpointsAndRejectsCollisions()
    {
        var editor = Editor();
        var keys = X.Resolve(editor.Document.Find("test")!)!.Keys;
        keys.Insert(2, new() { T = .5f, V = 9 });
        var before = editor.Revision;
        Assert.Throws<InvalidOperationException>(() =>
            editor.TransformKeys("test", [new(X, 0), new(X, 1), new(X, 3)], KeyOperation.EvenSpacing));
        Assert.Equal(before, editor.Revision);
        Assert.Equal(.2f, keys[1].T);
        keys.RemoveAt(2);
        editor.TransformKeys("test", [new(X, 0), new(X, 1), new(X, 2)], KeyOperation.EvenSpacing);
        Assert.Equal(new[] { 0f, .5f, 1f }, X.Resolve(editor.Document.Find("test")!)!.Keys.Select(k => k.T));
    }

    [Fact]
    public void RetimeAndMirrorPreserveCurveShape()
    {
        var editor = Editor();
        var orig = editor.Document.Find("test")!;
        var name = editor.DuplicateMotion("test", mirror: true);
        editor.Retime(name, 2);
        var mirrored = X.Resolve(editor.Document.Find(name)!)!.Keys[1];
        Assert.Equal((.4f, -2f, -2f, -1.5f), (mirrored.T, mirrored.V, mirrored.InTangent, mirrored.OutTangent));
        Assert.Equal(2f, X.Resolve(orig)!.Keys[1].V);
        Assert.Throws<InvalidOperationException>(() => editor.Retime(name, 0));
        Assert.Empty(MotionTransforms.SeamDifferences(orig));
        X.Resolve(orig)!.Keys[2].V = 4;
        Assert.Single(MotionTransforms.SeamDifferences(orig));
    }

    [Fact]
    public void AmplitudeUsesOneForScale()
    {
        var editor = Editor();
        var motion = editor.Document.Find("test")!;
        motion.Channels[0].Kind = ChannelKind.Scale;
        var scale = new CurveRef("body", ChannelKind.Scale, Axis.X);
        editor.TransformKeys("test", [new(scale, 1)], KeyOperation.Amplitude, .5f);
        Assert.Equal(1.5f, scale.Resolve(motion)!.Keys[1].V);
        Assert.Equal(2, scale.Resolve(motion)!.Keys[1].InTangent);
    }
}
