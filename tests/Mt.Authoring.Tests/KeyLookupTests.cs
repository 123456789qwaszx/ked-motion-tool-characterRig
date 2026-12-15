using Ked.Presentation.Core;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.Authoring.Tests;

public sealed class KeyLookupTests
{
    [Fact]
    public void LookupMatchesFirstLinearHitAtBothToleranceBoundaries()
    {
        const float e = MotionRules.Tolerance;
        Assert.Equal(-1, KeyOps.IndexAt([], 0));
        var keys = new List<KeyAsset>();
        foreach (float t in new[] { 0f, 1.5f * e, 1f, 1f, 1.1f, 120f, 300f })
            keys.Add(new KeyAsset { T = t });

        Assert.Equal(0, KeyOps.IndexAt(keys, .9f * e));
        Assert.Equal(0, KeyOps.IndexAt(keys, -e));
        Assert.Equal(-1, KeyOps.IndexAt(keys, MathF.BitDecrement(-e)));
        foreach (var key in keys)
        {
            foreach (float edge in new[] { key.T - e, key.T, key.T + e })
            {
                foreach (float t in new[] { MathF.BitDecrement(edge), edge, MathF.BitIncrement(edge) })
                {
                    int expected = keys.FindIndex(k => Math.Abs(k.T - t) <= e);
                    Assert.Equal(expected, KeyOps.IndexAt(keys, t));
                }
            }
        }
    }

    [Fact]
    public void ReselectionResolvesReorderedTargetsAndIgnoresMissingKeysInOneNotification()
    {
        var motion = new MotionAsset();
        var y = new CurveRef("body", ChannelKind.Position, Axis.Y);
        var x = y with { Axis = Axis.X };
        var missing = y with { Node = "other" };
        motion.Channels.Add(new ChannelAsset
        {
            Node = y.Node, Kind = y.Kind,
            X = new ComponentCurve { Keys = [new() { T = .1f }] },
            Y = new ComponentCurve { Keys = [new() { T = 0 }, new() { T = .2f }, new() { T = .5f }] }
        });
        var selection = new KeySelection();
        int events = 0;
        selection.Changed += (_, _) => events++;
        selection.SetByTime(motion, [(y, .5f), (missing, 0), (x, .1f), (y, 0), (x, .3f), (y, .5f)]);
        Assert.Equal(3, selection.Count);
        Assert.Contains(new KeyRef(y, 2), selection);
        Assert.Contains(new KeyRef(y, 0), selection);
        Assert.Contains(new KeyRef(x, 0), selection);
        selection.SetByTime(motion, [(x, .1f), (y, 0), (y, .5f)]);
        Assert.Equal(1, events);
        selection.SetByTime(null, [(y, 0)]);
        Assert.Empty(selection);
        Assert.Equal(2, events);
    }
}
