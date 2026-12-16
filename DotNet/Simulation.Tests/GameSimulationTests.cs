using System;
using System.IO;
using Xunit;

namespace Grimbel.Simulation.Tests;

public class GameSimulationTests
{
    private static PlanCommand Plan(long step, int order = 0, string author = "Ada") =>
        new() { Step = step, Order = order, Settlement = "Miefburg", Author = author, Focus = "Turm" };

    [Fact]
    public void PausedPlanningKeepsPartialTimeAndAppliesCommandsOnlyOnResume()
    {
        var game = new GameSimulation("map", "v1", 0);
        Assert.True(game.Paused);
        game.Paused = false;
        Assert.Empty(game.Advance(TimeSpan.FromMilliseconds(65)));
        game.Paused = true;
        game.Schedule(Plan(1));
        Assert.Empty(game.Advance(TimeSpan.FromHours(2)));
        Assert.False(game.TryGetPlan("Miefburg", out _));
        Assert.Equal(0, game.Step);
        Assert.Equal(0u, game.Capture().RandomState);

        game.Paused = false;
        Assert.Empty(game.Advance(TimeSpan.FromMilliseconds(34)));
        var first = Assert.Single(game.Advance(TimeSpan.FromMilliseconds(1)));
        Assert.Equal(1013904223u, first.RandomValue);
        Assert.Equal(Plan(1), Assert.Single(first.PlanChanges));
        Assert.True(game.TryGetPlan("Miefburg", out var applied));
        Assert.Equal(Plan(1), applied);
    }

    [Fact]
    public void MultipleStepsKeepGlobalOrderAcrossAuthorsAndIsolateSettlements()
    {
        var game = new GameSimulation("map", "v1", 1) { Paused = false };
        var other = Plan(3);
        other.Settlement = "Pilzdorf";
        game.Schedule(other);
        game.Schedule(Plan(1, 2));
        game.Schedule(Plan(1, 1, "KI"));
        var events = game.Advance(TimeSpan.FromMilliseconds(350));
        Assert.Equal(3, events.Count);
        Assert.Equal(1015568748u, events[0].RandomValue);
        Assert.Equal(new[] { Plan(1, 1, "KI"), Plan(1, 2) }, events[0].PlanChanges);
        Assert.Empty(events[1].PlanChanges);
        Assert.Equal(other, Assert.Single(events[2].PlanChanges));
        Assert.True(game.TryGetPlan("Miefburg", out var last));
        Assert.Equal(Plan(1, 2), last);
        Assert.True(game.TryGetPlan("Pilzdorf", out var separate));
        Assert.Equal(other, separate);
    }

    [Fact]
    public void RejectsInvalidCommandsAndDuplicateSlotsWithoutReplacingOriginal()
    {
        var game = new GameSimulation("map", "v1", 7) { Paused = false };
        game.Schedule(Plan(1));
        Assert.Throws<ArgumentException>(() => game.Schedule(Plan(1, 0, "KI")));
        Assert.Throws<ArgumentException>(() => game.Schedule(Plan(2, -1)));
        Assert.Throws<ArgumentException>(() => game.Schedule(Plan(2, 0, " ")));
        Assert.Throws<ArgumentOutOfRangeException>(() => game.Advance(TimeSpan.FromTicks(-1)));
        Assert.Equal(Plan(1), Assert.Single(Assert.Single(game.Advance(SimulationTime.StepDuration)).PlanChanges));
        Assert.Throws<ArgumentException>(() => game.Schedule(Plan(1)));
    }

    [Fact]
    public void SnapshotsAndRestoredGamesDoNotShareMutableData()
    {
        var game = new GameSimulation("map", "v1", 7) { Paused = false };
        game.Schedule(Plan(1));
        game.Schedule(Plan(2));
        game.Advance(SimulationTime.StepDuration);
        var saved = game.Capture();
        var copy = GameSimulation.Restore(saved, "v1");
        saved.Plans[0].Author = "changed";
        saved.Pending[0].Focus = "changed";
        foreach (var instance in new[] { game, copy })
        {
            Assert.False(instance.Paused);
            Assert.Equal(Plan(1), Assert.Single(instance.Capture().Plans));
            Assert.Equal(Plan(2), Assert.Single(instance.Capture().Pending));
        }
    }

    [Fact]
    public void RejectsIncompatibleAndInvalidSaves()
    {
        var saved = new GameSimulation("map", "v1", 7).Capture();
        Assert.Throws<InvalidDataException>(() => GameSimulation.Restore(saved, "v2"));
        saved.Version++;
        Assert.Throws<InvalidDataException>(() => GameSimulation.Restore(saved, "v1"));
        saved.Version--;
        saved.RemainingTicks = SimulationTime.StepDuration.Ticks;
        Assert.Throws<InvalidDataException>(() => GameSimulation.Restore(saved, "v1"));
        saved.RemainingTicks = 0;
        saved.Pending = new[] { Plan(1), Plan(1) };
        Assert.Throws<InvalidDataException>(() => GameSimulation.Restore(saved, "v1"));
        saved.Pending = Array.Empty<PlanCommand>();
        saved.Plans = new[] { Plan(1) };
        Assert.Throws<InvalidDataException>(() => GameSimulation.Restore(saved, "v1"));
    }
}
