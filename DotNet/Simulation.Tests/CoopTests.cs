using System.Linq;
using System.Text.Json;
using Xunit;
using static Grimbel.Simulation.CoopOrders;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation.Tests;

public class CoopTests
{
    private static readonly Materials Stock = new(6, 2);
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private GameSimulation game = GameSimulation.CreateMission(758, Stock);
    private ConstructionSnapshot Board => Project(game.Capture());
    private OrderResult Add(string author, WorkKind kind, params int[] cells) =>
        Submit(game, "a", author, new CoopRequest { Epoch = "a", Action = WorkAction.Add, Kind = kind, Cells = cells });
    private OrderResult Change(string author, WorkAction action, string epoch = "a") =>
        Submit(game, "a", author, new CoopRequest { Epoch = epoch, OrderId = 1, Action = action });
    private string Save() => JsonSerializer.Serialize(game.Capture(), Json);
    private void Load(string data) => game = GameSimulation.Restore(
        JsonSerializer.Deserialize<SimulationSnapshot>(data, Json), LastGapMission.Version);

    [Fact]
    public void SeparatePartnerPaysForTowerAndDefendsSameCauldronAfterLoading()
    {
        game = GameSimulation.CreateMission(758, Stock, new MissionRules { BuildSeconds = 180 }, separate: true);
        Assert.Equal(OrderResult.Accepted, Add(Host, WorkKind.Wall, Gap));
        var partner = new CoopPartner(PartnerStrength.Strong, PartnerStyle.Defend);
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration * 29);
        Assert.Equal(Stock, Board.AllyFree);
        partner.Plan(game, "a");
        Assert.Equal(default, Board.AllyFree);
        Assert.Equal(Partner, Owner(game.Capture(), 2));
        game.Advance(SimulationTime.StepDuration * 300);
        Load(Save());
        game.Advance(SimulationTime.StepDuration * 500);
        Assert.True(game.Construction.IsWall(Gap));
        Assert.True(game.Construction.TowerUpgraded);
        Assert.All(Board.Sections, section => Assert.Equal(Stock, section.Used));
        Assert.Equal(default, Board.Free);
        Assert.Equal(default, Board.AllyFree);
        game.Advance(System.TimeSpan.FromMinutes(5));
        Assert.Equal(MissionPhase.Victory, game.Mission.Phase);
    }

    [Theory]
    [InlineData(Guest, Host, WorkKind.Wall, Gap, OrderResult.Occupied)]
    [InlineData(Host, Guest, WorkKind.Wall, Gap, OrderResult.Occupied)]
    [InlineData(Guest, Host, WorkKind.TowerUpgrade, Tower, OrderResult.Insufficient)]
    [InlineData(Host, Guest, WorkKind.TowerUpgrade, Tower, OrderResult.Insufficient)]
    public void SameStepHasOneReservationAndOnePayment(string first, string second, WorkKind kind,
        int cell, OrderResult expected)
    {
        Assert.Equal(OrderResult.Accepted, Add(first, WorkKind.Wall, Gap));
        var pending = Save();
        Assert.Equal(expected, Add(second, kind, cell));
        Assert.Equal(pending, Save());
        Load(pending);
        Assert.Equal(first, Owner(game.Capture(), 1));
        Assert.Equal(0, game.Step);
        Assert.Equal(default, Board.Free);
        Assert.Equal(Stock, Assert.Single(Board.Sections).Reserved);
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration * 210);
        var saved = Save();
        var job = Assert.Single(Board.Sections);
        Assert.InRange(job.Progress, 1, 599);
        Assert.Equal(Stock, job.Reserved + job.Used);
        Assert.Equal(OrderResult.NotOwner, Change(second, WorkAction.Cancel));
        Assert.Equal(OrderResult.Stale, Change(first, WorkAction.Cancel, "old"));
        Assert.Equal(saved, Save());
        game.Advance(SimulationTime.StepDuration * 210);
        var final = Save();
        Load(saved);
        game.Advance(SimulationTime.StepDuration * 210);
        Assert.Equal(final, Save());
        Assert.Equal(first, Assert.Single(game.Mission.Capture().Commands).Author);
        Assert.Equal(Stock, Assert.Single(Board.Sections).Used);
        Assert.Equal(default, Board.Sections[0].Reserved);
        Assert.Equal(default, Board.Free);
        Assert.True(game.Construction.IsWall(Gap));
    }

    [Fact]
    public void CancellationReleasesExactlyOnceBeforeStart()
    {
        Assert.Equal(OrderResult.Accepted, Add(Guest, WorkKind.Wall, Gap));
        Assert.Equal(OrderResult.Accepted, Change(Guest, WorkAction.Pause));
        Assert.Equal(Stock, Assert.Single(Board.Sections).Reserved);
        Assert.Equal(OrderResult.Accepted, Change(Guest, WorkAction.Cancel));
        Assert.Equal(OrderResult.Invalid, Change(Guest, WorkAction.Cancel));
        Assert.Equal(Stock, Board.Free);
        Assert.Equal(OrderResult.Accepted, Add(Host, WorkKind.TowerUpgrade, Tower));
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration);
        Assert.Equal(default, Board.Free);
        Assert.Equal(Host, Owner(game.Capture(), 2));
        Assert.Equal(Stock, Board.Sections[1].Reserved);
        Assert.Equal(new[] { 0, 1, 2, 3 }, game.Mission.Capture().Commands.Select(c => c.Order));
    }

    [Fact]
    public void InvalidOrOverlappingStrokeNeverLeavesPartialWork()
    {
        Assert.Equal(OrderResult.Invalid, Add(Guest, WorkKind.Delivery, Gap));
        Assert.Equal(OrderResult.Invalid, Add(Guest, WorkKind.Trench, Gap, Goal));
        Assert.Equal(OrderResult.Invalid, Add(Guest, WorkKind.Wall, -1));
        Assert.Equal(OrderResult.Invalid, Add(Guest, WorkKind.Trench, Gap, Gap));
        Assert.Empty(game.Capture().Pending);
        Assert.Equal(OrderResult.Accepted, Add(Host, WorkKind.Trench, Gap, Gap + 1));
        Assert.Equal(OrderResult.Occupied, Add(Guest, WorkKind.Trench, Gap - 1, Gap));
        Assert.Equal(2, game.Capture().Pending.Length);
        Assert.Equal(Stock, Board.Free);
    }
}
