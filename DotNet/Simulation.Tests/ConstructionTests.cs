using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation.Tests;

public class ConstructionTests
{
    private const string Rules = "construction-1";
    private const int Home = Construction.Home;
    private static readonly int Tower = Cell(12, 4);
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static GameSimulation Game() => GameSimulation.CreateLastGap(Rules, 756, new Materials(6, 2));

    private static WorkCommand Add(int id, WorkKind kind, int cell, int steps = 20,
        int stone = 0, int wood = 0, int priority = 0, bool urgent = false) => new()
    {
        Action = WorkAction.Add, OrderId = id, Kind = kind, Cell = cell, WorkSteps = steps,
        Cost = new Materials(stone, wood), Priority = priority, Urgent = urgent
    };

    private static WorkCommand Change(WorkAction action, int id) => new() { Action = action, OrderId = id };
    private static WorkCommand Access(int cell, bool open) =>
        new() { Action = open ? WorkAction.Open : WorkAction.Block, Cell = cell };

    private static void Schedule(GameSimulation game, WorkCommand work, int order = 0, int after = 1) =>
        game.Schedule(new PlanCommand
        {
            Step = game.Step + after, Order = order, Settlement = "Dorf", Author = "Ada", Work = work
        });

    private static ConstructionSnapshot Tick(GameSimulation game, params WorkCommand[] changes)
    {
        for (int i = 0; i < changes.Length; i++) Schedule(game, changes[i], i);
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration);
        return game.Construction.Capture();
    }

    private static ConstructionSnapshot Until(GameSimulation game, Func<ConstructionSnapshot, bool> condition)
    {
        for (int i = 0; i < 500; i++)
        {
            var state = Tick(game);
            if (condition(state)) return state;
        }
        throw new Xunit.Sdk.XunitException($"No match at step {game.Step}: {Save(game)}");
    }

    private static string Save(GameSimulation game) => JsonSerializer.Serialize(game.Capture(), Json);
    private static GameSimulation Reload(GameSimulation game) =>
        GameSimulation.Restore(JsonSerializer.Deserialize<SimulationSnapshot>(Save(game), Json), Rules);

    [Fact]
    public void PauseAndWalkPrecedeWorkAndOnlyTheLastStepClosesTheGap()
    {
        var game = Game();
        Schedule(game, Add(1, WorkKind.Wall, Gap, steps: 5, stone: 3));
        Assert.Empty(game.Advance(TimeSpan.FromMinutes(1)));
        Assert.Empty(game.Construction.Capture().Sections);
        var first = Tick(game);
        Assert.Equal(WorkState.Walking, first.Sections[0].State);
        Assert.All(first.Workers, w => Assert.Equal(0, w.Section));
        var arrived = Until(game, s => s.Sections[0].State == WorkState.Working);
        Assert.Equal(0, arrived.Sections[0].Progress);
        Assert.All(arrived.Workers, w => Assert.Equal(1, Math.Abs(w.Cell - Gap)));
        Tick(game);
        Assert.Equal(4, Tick(game).Sections[0].Progress);
        Assert.True(game.Construction.TravelCost(Gap - 1, Gap) > 0);
        var end = Tick(game);
        Assert.Equal(-1, game.Construction.TravelCost(Gap - 1, Gap));
        Assert.Equal(WorkState.Done, end.Sections[0].State);
        Assert.Equal(new Materials(3), end.Sections[0].Used);
        Assert.All(end.Workers, w => Assert.Equal(-1, w.Section));
        Assert.True(Reload(game).Construction.IsWall(Gap));
    }

    [Fact]
    public void EqualRequestsFollowScheduledOrderAndHelpersReserveOnlyOnce()
    {
        var game = Game();
        Schedule(game, Add(2, WorkKind.Wall, Home + 1, stone: 6), order: 2);
        Schedule(game, Add(1, WorkKind.Wall, Home - 1, stone: 6), order: 1);
        var first = Tick(game);
        Assert.Equal(1, first.Sections[0].Order.OrderId);
        Assert.Equal(new Materials(6), first.Sections[0].Reserved);
        Assert.Equal(WorkState.MissingMaterials, first.Sections[1].State);
        Assert.Equal(new Materials(0, 2), first.Free);
        var next = Tick(game, Change(WorkAction.Cancel, 1), Change(WorkAction.Cancel, 1));
        Assert.Equal(new Materials(6), next.Sections[1].Reserved);
        Assert.Equal(new Materials(0, 2), next.Free);
    }

    private static GameSimulation PartBuiltTower()
    {
        var game = Game();
        Schedule(game, Add(1, WorkKind.TowerUpgrade, Tower, steps: 6, stone: 6, priority: 2));
        var state = Until(game, s => s.Sections[0].Progress > 0);
        Assert.Equal(2, state.Sections[0].Progress);
        Assert.Equal(new Materials(4), state.Sections[0].Reserved);
        return game;
    }

    [Fact]
    public void UrgentTransferSurvivesLoadingAndRepeatedCancellation()
    {
        var game = PartBuiltTower();
        var moved = Tick(game, Add(2, WorkKind.Wall, Gap, stone: 3, priority: 3, urgent: true));
        Assert.Equal(2, moved.Sections[0].Progress);
        Assert.Equal(new Materials(2), moved.Sections[0].Used);
        Assert.Equal(new Materials(1), moved.Sections[0].Reserved);
        Assert.Equal(WorkState.MissingMaterials, moved.Sections[0].State);
        Assert.Equal(new Materials(3), moved.Sections[1].Reserved);
        var resume = Reload(game);
        foreach (var run in new[] { Reload(game), game })
        {
            var one = Tick(run, Change(WorkAction.Cancel, 1), Change(WorkAction.Cancel, 1));
            Assert.Equal(new Materials(1, 2), one.Free);
            Assert.Equal(new Materials(3), one.Sections[1].Reserved);
            var four = Tick(run, Change(WorkAction.Cancel, 2), Change(WorkAction.Cancel, 2));
            Assert.Equal(new Materials(4, 2), four.Free);
            Assert.Equal(new Materials(2), four.Sections[0].Used);
        }
        Tick(resume, Change(WorkAction.Cancel, 2));
        var done = Until(resume, s => s.Sections[0].State == WorkState.Done);
        Assert.Equal(new Materials(6), done.Sections[0].Used);
        Assert.True(resume.Construction.TowerUpgraded);
    }

    [Theory]
    [InlineData(2, 3, 0, true)]
    [InlineData(1, 3, 0, true)]
    [InlineData(3, 5, 0, true)]
    [InlineData(3, 3, 3, true)]
    [InlineData(3, 3, 0, false)]
    public void OnlyUrgentStrictlyHigherAndFullyFundedSectionsCanTakeStock(
        int priority, int stone, int wood, bool urgent)
    {
        var game = PartBuiltTower();
        var state = Tick(game, Change(WorkAction.Pause, 1),
            Add(2, WorkKind.Wall, Gap, stone: stone, wood: wood, priority: priority, urgent: urgent));
        Assert.Equal(new Materials(4), state.Sections[0].Reserved);
        Assert.Equal(new Materials(0, 2), state.Free);
        Assert.Equal(default, state.Sections[1].Reserved);
        Assert.Equal(WorkState.MissingMaterials, state.Sections[1].State);
    }

    [Fact]
    public void ZeroShareStopsUrgentAssignmentBeforeAnyTransfer()
    {
        var game = PartBuiltTower();
        var state = Tick(game, new WorkCommand { Action = WorkAction.Shares, Terrain = 100 },
            Add(2, WorkKind.Wall, Gap, stone: 3, priority: 3, urgent: true));
        Assert.All(state.Sections, s => Assert.Equal(WorkState.Disabled, s.State));
        Assert.All(state.Workers, w => Assert.Equal(-1, w.Section));
        Assert.Equal(new Materials(4), state.Sections[0].Reserved);
        Assert.Throws<ArgumentException>(() => Schedule(game, new WorkCommand { Action = WorkAction.Shares, Terrain = 99 }));
    }

    [Fact]
    public void OrdinaryPriorityWaitsForBoundaryUrgencyInterruptsAndPauseRetainsWork()
    {
        var game = Game();
        Tick(game, Add(1, WorkKind.Wall, Home - 1), Add(2, WorkKind.Wall, Home + 1));
        var priority = new WorkCommand { Action = WorkAction.Prioritize, OrderId = 2, Priority = 5 };
        var first = Tick(game, priority);
        Assert.Equal(4, first.Sections[0].Progress);
        priority.Urgent = true;
        var switched = Tick(game, priority);
        Assert.Equal(4, switched.Sections[0].Progress);
        Assert.Equal(2, switched.Sections[1].Progress);
        var paused = Tick(game, Change(WorkAction.Pause, 2));
        Assert.Equal(6, paused.Sections[0].Progress);
        Assert.Equal(WorkState.Paused, paused.Sections[1].State);
        Assert.Equal(4, Tick(game, Change(WorkAction.Resume, 2)).Sections[1].Progress);
    }

    [Fact]
    public void BlockedSectionsDoNotHoldWorkersAndCompletedTrenchesSurviveGroupCancellation()
    {
        var game = Game();
        var first = Tick(game, Access(Home - 1, false),
            Add(1, WorkKind.Trench, Home - 1, steps: 4), Add(1, WorkKind.Trench, Home + 1, steps: 4));
        Assert.Equal(WorkState.NoAccess, first.Sections[0].State);
        Assert.False(game.Construction.IsTrench(Home + 1));
        Tick(game);
        Assert.True(game.Construction.IsTrench(Home + 1));
        Assert.Equal(2, Tick(game, Access(Home - 1, true)).Sections[0].Progress);
        var copy = Reload(game);
        Tick(copy, Change(WorkAction.Cancel, 1));
        Assert.False(copy.Construction.IsTrench(Home - 1));
        Assert.True(copy.Construction.IsTrench(Home + 1));
        Assert.True(copy.Construction.TravelCost(Home, Home + 1) > new LastGap().TravelCost(Home, Home + 1));
    }

    [Fact]
    public void TwoWorkersCoverThreeSharesByWorkTime()
    {
        var game = Game();
        int order = 0;
        for (int x = 1; x <= 16; x++)
        {
            Schedule(game, Add(x, WorkKind.Delivery, Home, 4), order++);
            Schedule(game, Add(100 + x, WorkKind.Trench, Cell(x, 1), 4), order++);
            Schedule(game, Add(200 + x, WorkKind.Wall, Cell(x, 14), 4), order++);
        }
        var state = Until(game, s => s.Sections.Sum(a => a.Progress) >= 80);
        int Work(WorkKind kind) => state.Sections.Where(s => s.Order.Kind == kind).Sum(s => s.Progress);
        Assert.InRange(Work(WorkKind.Delivery), 28, 36);
        Assert.InRange(Work(WorkKind.Trench), 20, 28);
        Assert.InRange(Work(WorkKind.Wall), 20, 28);
    }

    [Fact]
    public void SaveInTransitAndAtWorkPreservesOrderedCommandsAndEverySubsequentStep()
    {
        var game = Game();
        Schedule(game, Add(1, WorkKind.TowerUpgrade, Tower, 30, 2));
        Schedule(game, Add(1, WorkKind.TowerUpgrade, Tower, 30, 3), order: 1);
        Schedule(game, Change(WorkAction.Pause, 1), after: 12);
        Schedule(game, Change(WorkAction.Resume, 1), after: 15);
        var start = Tick(game);
        Assert.True(start.Workers[0].TravelLeft > 0);
        var walkCopy = Reload(game);
        GameSimulation buildCopy = null;
        for (int i = 0; i < 150; i++)
        {
            var state = Tick(game);
            Tick(walkCopy);
            Assert.Equal(Save(game), Save(walkCopy));
            if (buildCopy != null)
            {
                Tick(buildCopy);
                Assert.Equal(Save(game), Save(buildCopy));
            }
            else if (state.Sections[0].Progress > 0) buildCopy = Reload(game);
            if (state.Sections[1].State != WorkState.Done) Assert.False(game.Construction.TowerUpgraded);
        }
        Assert.NotNull(buildCopy);
        Assert.True(game.Construction.TowerUpgraded);
        Assert.Equal(new Materials(1, 2), game.Construction.Free);
    }

    [Fact]
    public void DetourWhileWalkingAndWaitForAccessWithoutLosingProgress()
    {
        var game = Game();
        var start = Tick(game, Add(1, WorkKind.Wall, Gap, steps: 10, stone: 5));
        int closed = start.Workers[0].NextCell;
        var detour = Tick(game, Access(closed, false));
        Assert.All(detour.Workers, w => Assert.NotEqual(closed, w.NextCell));
        Assert.Equal(0, detour.Sections[0].Progress);
        var built = Until(game, s => s.Sections[0].Progress > 0);
        var blocked = Tick(game, Access(Gap, false), Add(2, WorkKind.Delivery, Home));
        Assert.Equal(WorkState.NoAccess, blocked.Sections[0].State);
        Assert.All(blocked.Workers, w => Assert.Equal(1, w.Section));
        Assert.Equal(built.Sections[0].Progress, blocked.Sections[0].Progress);
        Assert.Equal(built.Sections[0].Reserved, blocked.Sections[0].Reserved);
        var copy = Reload(game);
        Tick(copy, Access(Gap, true), Change(WorkAction.Cancel, 2));
        var end = Until(copy, s => s.Sections[0].State == WorkState.Done);
        Assert.Equal(new Materials(1, 2), end.Free);
    }

    [Fact]
    public void BatchedStepsReportEachWallSectionOnceIncludingAfterReload()
    {
        var game = Game();
        Schedule(game, Add(1, WorkKind.Wall, Home - 1, 4, 1));
        Schedule(game, Add(1, WorkKind.Wall, Home + 1, 4, 1), order: 1);
        Tick(game);
        var copy = Reload(game);
        foreach (var run in new[] { game, copy })
        {
            var events = run.Advance(TimeSpan.FromMilliseconds(400));
            Assert.Equal(new long[] { 2, 4 }, events.Where(e => e.CompletedSections.Count > 0).Select(e => e.Step));
            Assert.Equal(new[] { 0, 1 }, events.SelectMany(e => e.CompletedSections));
            Assert.True(run.Construction.IsWall(Home - 1));
            Assert.True(run.Construction.IsWall(Home + 1));
            Assert.Equal(new Materials(4, 2), run.Construction.Free);
        }
    }

    [Fact]
    public void InvalidReservationsAreRejectedAndSnapshotsAreIndependent()
    {
        var game = PartBuiltTower();
        var saved = game.Capture();
        var copy = GameSimulation.Restore(saved, Rules);
        saved.Construction.Sections[0].Reserved = new Materials(3);
        Assert.Throws<InvalidDataException>(() => GameSimulation.Restore(saved, Rules));
        Assert.Equal(new Materials(4), copy.Construction.Capture().Sections[0].Reserved);
        Assert.Equal(Save(game), Save(copy));
    }
}
