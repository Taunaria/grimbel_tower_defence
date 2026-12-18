using System.Linq;
using System.Text.Json;
using Xunit;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation.Tests;

public class WeatherTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static string Save(GameSimulation game) => JsonSerializer.Serialize(game.Capture(), Json);

    private static GameSimulation Load(GameSimulation game) =>
        GameSimulation.Restore(JsonSerializer.Deserialize<SimulationSnapshot>(Save(game), Json), game.RuleVersion);

    private static bool UsesIce(GameSimulation game, int worker)
    {
        int cell = game.Construction.Capture().Workers[worker].Cell;
        for (int n = 0; cell >= 0 && n < Count; n++)
        {
            if (cell == Gap) return true;
            cell = game.Construction.NextWorkCell(worker, cell);
        }
        Assert.Equal(-1, cell);
        return false;
    }

    [Fact]
    public void WeatherIsOptInAndCannotBeAppliedToAnUncutGap()
    {
        var dry = GameSimulation.CreateMission(764, new Materials(6, 2));
        dry.Paused = false;
        dry.Advance(SimulationTime.StepDuration * 51);
        Assert.Equal(Crossing.Dry, dry.Construction.CrossingState);
        Assert.False(dry.Construction.IsTrench(Gap));
        var invalid = dry.Capture();
        invalid.Mission.Rules.ThawStep = 51;
        Assert.Throws<System.IO.InvalidDataException>(() => GameSimulation.Restore(invalid, dry.RuleVersion));

        var trial = GameSimulation.CreateWeatherTrial();
        var request = new CoopRequest { Epoch = "test", Action = WorkAction.Add,
            Kind = WorkKind.Wall, Cells = new[] { Gap } };
        Assert.Equal(OrderResult.Invalid, CoopOrders.Submit(trial, "test", CoopOrders.Guest, request));
        Assert.Empty(CoopOrders.Project(trial.Capture()).Sections);
        Assert.Single(trial.Capture().Pending);
    }

    [Fact]
    public void BatchedTicksAndReloadKeepTheSameOrderThroughCompletion()
    {
        var direct = GameSimulation.CreateWeatherTrial();
        direct.Paused = false;
        var replay = Load(direct);
        direct.Advance(SimulationTime.StepDuration * 105);
        foreach (int ticks in new[] { 25, 25, 1, 54 })
        {
            replay.Advance(SimulationTime.StepDuration * ticks);
            replay = Load(replay);
        }
        Assert.Equal(Save(direct), Save(replay));
        var job = Assert.Single(replay.Construction.Capture().Sections);
        Assert.Equal(WorkState.Done, job.State);
        Assert.True(replay.Construction.IsTrench(job.Order.Cell));
        Assert.Equal(Crossing.Thawed, replay.Construction.CrossingState);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(51)]
    [InlineData(59)]
    [InlineData(61)]
    public void CrossingSurvivesLoadingAndReplansInTheSameTick(int thaw)
    {
        var game = GameSimulation.CreateWeatherTrial(thaw);
        Assert.Equal(Crossing.Water, game.Construction.CrossingState);
        Assert.True(game.Construction.IsTrench(Gap));
        Assert.Empty(game.Advance(SimulationTime.StepDuration));
        game.Paused = false;
        var replay = Load(game);
        for (int step = 1; step <= 145; step++)
        {
            if (step == MissionRules.FrostStep || step == thaw || step == thaw + 1)
                replay = Load(replay);
            game.Advance(SimulationTime.StepDuration);
            replay.Advance(SimulationTime.StepDuration);
            Assert.Equal(Save(game), Save(replay));
            var board = game.Construction;
            var state = board.Capture();
            bool ice = step >= MissionRules.FrostStep && step < thaw;
            Assert.Equal(ice, board.TravelCost(Gap-1, Gap) >= 0);
            Assert.Equal(ice, game.Mission.NextCell(Gap-1, AttackerKind.Walker) == Gap);
            Assert.Equal(ice, game.Mission.NextCell(Gap-1, AttackerKind.Climber) == Gap);
            if (step < 23) continue;
            var job = Assert.Single(state.Sections);
            Assert.Equal(1, job.Order.OrderId);
            Assert.Equal(new Materials(6, 2), state.Free);
            Assert.Equal(CoopOrders.Host, CoopOrders.Owner(game.Capture(), 1));
            Assert.Equal(2, state.Workers.Length);
            var enemy = Assert.Single(game.Mission.Capture().Attackers);
            if (step <= thaw + 6) Assert.True(enemy.Active);
            for (int i = 0; i < state.Workers.Length; i++)
            {
                var w = state.Workers[i];
                Assert.Equal(UsesIce(game, i), UsesIce(replay, i));
                if (step is 25 or 26 || step == 50 && thaw == 50)
                    Assert.Equal(ice, UsesIce(game, i));
                if (step == thaw - 1)
                {
                    if (thaw == 50) Assert.Equal(Gap, w.NextCell);
                    if (thaw == 51) Assert.Equal(Gap, w.Cell);
                    if (thaw == 59) Assert.Equal(Gap, enemy.NextCell);
                    if (thaw == 61) Assert.Equal(Gap, enemy.Cell);
                }
                if (step == thaw)
                {
                    Assert.Equal(0, w.Section);
                    Assert.NotEqual(Gap, w.NextCell);
                    Assert.NotEqual(Gap, enemy.NextCell);
                    if (thaw == 51) Assert.Equal(Gap-1, w.NextCell);
                    if (thaw == 61) Assert.Equal(Gap+1, enemy.NextCell);
                }
                if (step >= thaw + 5)
                {
                    Assert.NotEqual(Gap, w.Cell);
                    Assert.NotEqual(Gap, enemy.Cell);
                }
            }
        }
        Assert.True(game.Construction.Capture().Sections.Single().Progress > 0);
        Assert.Equal(Crossing.Water, game.RestartMission().Construction.CrossingState);
    }
}
