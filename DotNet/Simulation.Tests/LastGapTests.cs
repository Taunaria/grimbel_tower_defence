using System;
using System.IO;
using Xunit;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation.Tests;

public class LastGapTests
{
    [Fact]
    public void BothRoadsReachGoalAndSitesHaveAccess()
    {
        var map = new LastGap();
        foreach (var corners in new[]
        {
            new[] { Entrance, Gap, Goal },
            new[] { Entrance, Cell(4,7), Cell(4,2), Cell(17,2), Cell(17,7), Goal }
        })
        {
            int from = Entrance;
            foreach (int end in corners)
            {
                int step = Math.Sign(end - from) * (end % Width == from % Width ? Width : 1);
                while (from != end)
                {
                    Assert.True(Road(from));
                    Assert.True(map.TravelCost(from, from + step) > 0);
                    from += step;
                }
            }
        }
        foreach (var cell in new[] { Goal, Cell(19,10), Cell(12,4) })
        {
            Assert.NotEqual(Plot.None, Site(cell));
            Assert.True(map.TravelCost(cell - 1, cell) > 0);
            Assert.False(map.Plan(cell, Earthwork.Cut));
        }
        Assert.Equal(-1, map.TravelCost(Gap, Gap + Width));
        Assert.Equal(-1, map.TravelCost(Cell(12,11), Cell(13,11)));
        Assert.Equal(-1, map.TravelCost(Width - 1, Width));
    }

    [Fact]
    public void AlternateRouteCannotBeSealedByEarthworks()
    {
        var map = new LastGap();
        int bypass = Cell(9,2);
        Assert.True(map.Plan(bypass, Earthwork.Trench));
        Assert.True(map.Complete(bypass));
        Assert.False(map.Plan(bypass, Earthwork.Cut));
        Assert.False(map.Plan(bypass + 1, Earthwork.Fill));
        Assert.True(map.TravelCost(bypass, bypass + 1) > 0);
    }

    [Fact]
    public void OnlyCompletedWorkChangesCostsAndCancelPreservesIt()
    {
        var map = new LastGap();
        int old = map.TravelCost(Gap - 1, Gap);
        Assert.True(map.Plan(Gap, Earthwork.Trench));
        Assert.True(map.Plan(Gap + 1, Earthwork.Cut));
        Assert.False(map.Plan(Gap, Earthwork.Fill));
        Assert.False(map.Complete(Gap + 1));
        Assert.Equal(old, map.TravelCost(Gap - 1, Gap));
        Assert.Equal(0, map.Revision);
        Assert.True(map.Complete(Gap));
        map.Cancel();
        Assert.True(map.TravelCost(Gap - 1, Gap) > old);
        Assert.Equal(3, map.Height(Gap));
        Assert.Equal(6, map.Height(Gap + 1));
        Assert.Equal(1, map.Revision);
        Assert.Equal(0, map.Remaining);
    }

    [Fact]
    public void PondFillsConnectedTrenchesOnlyWhenTheShoreIsOpen()
    {
        var map = new LastGap();
        int shore = Cell(15,8), bend = Cell(14,8), end = Cell(14,7);
        Assert.True(map.HasPondWater(Cell(15,9)));
        foreach (int i in new[] { end, bend, shore })
            Assert.True(map.Plan(i, Earthwork.Trench));
        Assert.True(map.Complete(end));
        Assert.True(map.Complete(bend));
        Assert.False(map.HasPondWater(shore));
        Assert.False(map.HasPondWater(bend)); // Only diagonal contact with the pond.
        Assert.False(map.HasPondWater(end));
        int cost = map.TravelCost(bend, end);
        Assert.Equal(10 + 18, cost); // Road plus the existing shallow trench penalty.

        var cancelled = Load(map.Save());
        Assert.Equal(shore, cancelled.Next);
        Assert.False(cancelled.HasPondWater(bend));
        cancelled.Cancel();
        Assert.False(cancelled.Complete(shore));
        Assert.True(cancelled.IsTrench(bend));
        Assert.False(Load(cancelled.Save()).HasPondWater(end));

        Assert.True(map.Complete(shore));
        Assert.True(map.HasPondWater(shore));
        Assert.True(map.HasPondWater(bend));
        Assert.True(map.HasPondWater(end));
        Assert.Equal(cost, map.TravelCost(bend, end));
        var loaded = Load(map.Save());
        Assert.True(loaded.HasPondWater(end));
        Assert.True(loaded.Plan(bend, Earthwork.Fill));
        Assert.True(loaded.Complete(bend));
        Assert.False(loaded.HasPondWater(end));
        Assert.True(loaded.HasPondWater(shore));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EitherBuildOrderFillsBothBranchesButNotAnIsolatedTrench(bool shoreFirst)
    {
        int shore = Cell(15,8), bend = Cell(14,8), west = Cell(13,8), south = Cell(14,7);
        int isolated = Cell(12,7);
        var map = new LastGap();
        var order = shoreFirst ? new[] { shore, bend, west, south } : new[] { south, west, bend, shore };
        Assert.True(map.Plan(isolated, Earthwork.Trench));
        Assert.True(map.Complete(isolated));
        foreach (int i in order) Assert.True(map.Plan(i, Earthwork.Trench));
        foreach (int i in order)
        {
            Assert.True(map.Complete(i));
            foreach (int cell in order)
                Assert.Equal(map.IsTrench(shore) && map.IsTrench(cell), map.HasPondWater(cell));
            Assert.False(map.HasPondWater(isolated));
        }
        var loaded = Load(map.Save());
        Assert.All(order, cell => Assert.True(loaded.HasPondWater(cell)));
        Assert.False(loaded.HasPondWater(isolated));
    }

    [Fact]
    public void PondWaterStopsAtRaisedTrenchBed()
    {
        var map = new LastGap();
        foreach (int x in new[] { 12, 11, 10, 9 })
        {
            int cell = Cell(x,11);
            Assert.True(map.Plan(cell, Earthwork.Trench));
            Assert.True(map.Complete(cell));
            Assert.Equal(x != 9, map.HasPondWater(cell));
        }
    }

    [Fact]
    public void SaveOnSlopeAndContinueFromSameSurface()
    {
        var map = new LastGap();
        int slope = Cell(8,11);
        Assert.True(map.TravelCost(slope, slope + 1) < 0);
        Assert.True(map.Plan(slope, Earthwork.Cut));
        Assert.True(map.Plan(slope + 1, Earthwork.Fill));
        Assert.True(map.Plan(Gap, Earthwork.Trench));
        Assert.True(map.Complete(slope));
        Assert.True(map.TravelCost(slope, slope + 1) > 0);
        var bytes = map.Save();
        var copy = Load(bytes);
        Assert.Throws<EndOfStreamException>(() => Load(bytes[..^1]));
        for (int i = 0; i < Count; i++)
        {
            Assert.Equal(map.Height(i), copy.Height(i));
            Assert.Equal(map.Planned(i), copy.Planned(i));
            foreach (int d in new[] { -1, 1, -Width, Width })
                Assert.Equal(map.TravelCost(i, i+d), copy.TravelCost(i, i+d));
        }
        foreach (int cell in new[] { slope + 1, Gap })
        {
            Assert.True(map.Complete(cell));
            Assert.True(copy.Complete(cell));
        }
        Assert.Equal(map.Save(), copy.Save());
        Assert.Equal(11, copy.Height(slope + 1)); // Initial 9 plus one fill of 2.
    }
}
