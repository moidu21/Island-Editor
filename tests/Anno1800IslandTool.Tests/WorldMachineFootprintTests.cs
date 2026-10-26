using System.Numerics;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;

public class WorldMachineFootprintTests
{
    [Fact]
    public void ClipsOceanCornersAndKeepsCoastalMarginWithoutChangingVertices()
    {
        Vector3[] points = [new(0, 0, 0), new(80, 0, 0), new(40, 40, 80)];
        var original = points.ToArray();
        var mask = WorldMachineFootprint.Build(points, [(0, 1, 2)], Vector3.Zero, 80, 20, new Int2(10, 10));
        Assert.False(mask[0]); // Submerged corner must not activate the complete source square.
        Assert.False(mask[2 * 10 + 5]);
        Assert.True(mask[4 * 10 + 5]); // Margin immediately below the clipped coastline.
        Assert.True(mask[8 * 10 + 5]);
        Assert.Equal(original, points);
    }

    [Fact]
    public void DetectsSmallIsletEvenWhenNoCellCenterHitsIt()
    {
        Vector3[] points = [new(32.1f, 21, 32.1f), new(32.2f, 21, 32.1f), new(32.1f, 21, 32.2f)];
        var mask = WorldMachineFootprint.Build(points, [(0, 1, 2)], Vector3.Zero, 80, 20, new Int2(10, 10));
        Assert.Equal(9, mask.Count(v => v));
        Assert.True(mask[4 * 10 + 4]);
        Assert.False(mask[0]);
    }

    [Fact]
    public void RejectsFullySubmergedTerrain()
        => Assert.Throws<InvalidDataException>(() => WorldMachineFootprint.Build(
            [new(0, 19, 0), new(80, 19, 0), new(0, 19, 80)], [(0, 1, 2)], Vector3.Zero, 80, 20, new Int2(10, 10)));
}
