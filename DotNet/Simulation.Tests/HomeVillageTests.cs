using System;
using System.IO;
using System.Text.Json;
using Xunit;
using static Grimbel.Simulation.CoopOrders;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation.Tests;

public class HomeVillageTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private static string Snapshot(GameSimulation game) => JsonSerializer.Serialize(game.Capture(), Json);
    private static HomeVillage RoundTrip(HomeVillage save) =>
        JsonSerializer.Deserialize<HomeVillage>(JsonSerializer.Serialize(save, Json), Json);

    private static void Build(GameSimulation game, WorkKind kind, int cell)
    {
        Assert.Equal(OrderResult.Accepted, Submit(game, "a", Host,
            new CoopRequest { Epoch = "a", Action = WorkAction.Add, Kind = kind, Cells = new[] { cell } }));
    }

    private static void Run(GameSimulation game, int steps)
    {
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration * steps);
    }

    [Fact]
    public void VisitCannotWriteEvenThroughDirectCommandsAndReload()
    {
        var home = HomeVillage.Create();
        Build(home, WorkKind.Wall, Cell(16, 8));
        home = RoundTrip(HomeVillage.Capture(home, Array.Empty<string>())).Restore();
        string before = Snapshot(home);
        foreach (var action in new[] { WorkAction.Add, WorkAction.Cancel, WorkAction.Pause,
                     WorkAction.Resume, WorkAction.Prioritize, WorkAction.Shares })
        foreach (var kind in new[] { WorkKind.Trench, WorkKind.Wall })
        {
            var request = new CoopRequest { Epoch = "b", Action = action, Kind = kind,
                Cells = new[] { Cell(17, 8) }, OrderId = 1 };
            Assert.Equal(OrderResult.ReadOnly, Submit(home, "b", Guest, request));
            var work = WorkCommand.Build(2, kind, Cell(17, 8));
            work.Action = action;
            work.Terrain = 100;
            Assert.Throws<ArgumentException>(() => home.Schedule(new PlanCommand
                { Author = Guest, Settlement = "Dorf", Step = 1, Order = 1, Work = work }));
            Assert.Equal(before, Snapshot(home));
        }
        Build(home, WorkKind.Wall, Cell(17, 8));
        Assert.Equal(2, home.Capture().Pending.Length);
        var bad = home.Capture();
        bad.Pending[0].Author = Guest;
        Assert.Throws<InvalidDataException>(() => GameSimulation.Restore(bad, HomeVillage.Rules));
    }

    [Fact]
    public void MissionDoesNotSpendVillageStockAndOnlyAwardsOneSeal()
    {
        var home = HomeVillage.Create();
        Build(home, WorkKind.Trench, Cell(14, 7));
        Build(home, WorkKind.Wall, Cell(16, 8));
        Run(home, 1000);
        Assert.True(home.Construction.IsWall(Cell(16, 8)));
        Assert.True(home.Construction.IsTrench(Cell(14, 7)));
        Build(home, WorkKind.TowerUpgrade, Tower);
        Run(home, 120);
        var before = Snapshot(home);
        var mission = GameSimulation.CreateMission(758, new Materials(6, 2));
        Assert.False(mission.Construction.IsTrench(Cell(14, 7)));
        Assert.False(mission.Construction.IsWall(Cell(16, 8)));
        Assert.Empty(HomeVillage.Capture(home, Array.Empty<string>(), mission).Seals);
        Build(mission, WorkKind.Wall, Gap);
        Run(mission, 1200);
        Assert.Equal(MissionPhase.Victory, mission.Mission.Phase);
        var save = RoundTrip(HomeVillage.Capture(home, Array.Empty<string>(), mission));
        Assert.Equal(Id, Assert.Single(save.Seals));
        var again = RoundTrip(HomeVillage.Capture(save.Restore(), save.Seals, mission));
        Assert.Equal(Id, Assert.Single(again.Seals));
        var restored = again.Restore();
        Assert.Equal(before, Snapshot(restored));
        Assert.False(restored.Construction.IsWall(Gap));
        Run(home, 800);
        Run(restored, 800);
        Assert.Equal(Snapshot(home), Snapshot(restored));
        Assert.True(restored.Construction.TowerUpgraded);
        Assert.Equal(new Materials(48, 16), restored.Construction.Free);
    }

    [Fact]
    public void LossAndInvalidSaveNeverReplaceVillage()
    {
        var home = HomeVillage.Create();
        var mission = GameSimulation.CreateMission(758, new Materials(6, 2));
        Run(mission, 1200);
        Assert.Equal(MissionPhase.Defeat, mission.Mission.Phase);
        var save = HomeVillage.Capture(home, Array.Empty<string>(), mission);
        Assert.Empty(save.Seals);
        save.Village = mission.Capture();
        Assert.Throws<InvalidDataException>(() => save.Restore());
        Assert.Throws<ArgumentException>(() => HomeVillage.Capture(mission, save.Seals));
    }
}
