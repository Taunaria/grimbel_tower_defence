using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation.Tests;

public class MissionTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private static GameSimulation New(MissionRules rules = null) =>
        GameSimulation.CreateMission(758, new Materials(6, 2), rules);

    private static PlanCommand Build(WorkKind kind, long step = 1) => new()
    {
        Step = step, Author = "Ada", Settlement = "Dorf",
        Work = new WorkCommand
        {
            Action = WorkAction.Add, OrderId = 1, Kind = kind, Priority = 1,
            Cell = kind == WorkKind.TowerUpgrade ? Tower : Gap,
            WorkSteps = 600, Cost = new Materials(6, 2)
        }
    };

    private static StepCompleted[] Run(GameSimulation game, int steps = 1200)
    {
        game.Paused = false;
        return game.Advance(SimulationTime.StepDuration * steps).ToArray();
    }

    private static MissionStep Frame(StepCompleted step) => step.Mission.Value;
    private static string Save(GameSimulation game) => JsonSerializer.Serialize(game.Capture(), Json);
    private static GameSimulation Reload(GameSimulation game) =>
        GameSimulation.Restore(JsonSerializer.Deserialize<SimulationSnapshot>(Save(game), Json), game.RuleVersion);

    [Theory]
    [InlineData(45)]
    [InlineData(2)]
    public void PlanningDoesNotConsumeBuildTime(int seconds)
    {
        var rules = new MissionRules { BuildSeconds = seconds };
        var game = New(rules);
        rules.BuildSeconds = 1;
        game.Schedule(Build(WorkKind.Wall));
        Assert.Empty(game.Advance(TimeSpan.FromMinutes(2)));
        Assert.Equal(MissionPhase.Planning, game.Mission.Phase);
        Assert.Empty(game.Construction.Capture().Sections);
        Assert.Empty(game.Mission.Capture().Commands);
        Run(game, seconds * 10 - 1);
        Assert.Equal(MissionPhase.Building, game.Mission.Phase);
        var spawn = Frame(Assert.Single(Run(game, 1)));
        Assert.Equal(1, spawn.Wave);
        Assert.Equal(Entrance, Assert.Single(spawn.Attackers).Cell);
    }

    [Fact]
    public void SameWavesExposeRouteAndDamageDifferences()
    {
        var wall = New();
        var tower = New();
        Assert.Equal(Save(wall), Save(tower));
        wall.Schedule(Build(WorkKind.Wall));
        tower.Schedule(Build(WorkKind.TowerUpgrade));
        var detour = Run(wall);
        var direct = Run(tower);
        foreach (var run in new[] { detour, direct })
        {
            var built = Assert.Single(run, s => s.CompletedSections.Count > 0);
            Assert.True(built.Step < 450);
            var first = run.First(s => Frame(s).Wave == 1);
            Assert.Equal(450, first.Step);
            Assert.Equal(AttackerKind.Walker, Assert.Single(Frame(first).Attackers).Kind);
            var second = run.First(s => Frame(s).Wave == 2);
            Assert.Equal(50, second.Step - run.First(s => Frame(s).Phase == MissionPhase.Recovery).Step);
            Assert.Equal(new[] { AttackerKind.Walker, AttackerKind.Climber },
                Frame(second).Attackers.Select(a => a.Kind));
            Assert.Equal(MissionPhase.Victory, Frame(run.Last()).Phase);
            foreach (int wave in new[] { 1, 2 })
            {
                var last = run.First(s => Frame(s).Wave == wave && Frame(s).Phase != MissionPhase.Attack);
                var frames = run.Where(s => Frame(s).Wave == wave && s.Step <= last.Step).ToArray();
                output.WriteLine($"{(run == detour ? "Mauer" : "Turm")} fertig {built.Step}, " +
                    $"Welle {wave}, Schritte {frames[0].Step}–{last.Step}, " +
                    $"Schüsse {frames.Count(s => Frame(s).ShotTarget >= 0)}, Kessel {Frame(last).Cauldron}");
            }
        }
        Assert.Contains(detour, s => Frame(s).Attackers.FirstOrDefault().Cell == Cell(10, 2));
        Assert.DoesNotContain(detour, s => Frame(s).Attackers.FirstOrDefault().Cell == Gap);
        Assert.Contains(detour, s => Frame(s).Attackers.Any(a => a.Kind == AttackerKind.Climber && a.Cell == Gap));
        Assert.Contains(direct, s => Frame(s).Attackers.FirstOrDefault().Cell == Gap);
        Assert.True(tower.Construction.TowerUpgraded);
        Assert.Equal(2, wall.Mission.Cauldron);
        Assert.Equal(3, tower.Mission.Cauldron);
    }

    [Fact]
    public void ClosureCancelsAnEdgeAlreadyInProgressEvenAcrossLoad()
    {
        var game = New();
        // Step 495 reaches the cell immediately before the gap. Close it before entry.
        game.Schedule(Build(WorkKind.Wall, 498 - 326 + 1));
        Run(game, 497);
        var walker = Assert.Single(game.Mission.Capture().Attackers);
        Assert.Equal(Gap - 1, walker.Cell);
        Assert.Equal(Gap, walker.NextCell);
        Assert.True(walker.TravelSpent > 0);
        var loaded = Reload(game);
        var result = Assert.Single(Run(loaded, 1));
        Assert.Single(result.CompletedSections);
        var redirected = Assert.Single(Frame(result).Attackers);
        Assert.Equal(Gap - 1, redirected.Cell);
        Assert.NotEqual(Gap, redirected.NextCell);
        Assert.True(redirected.NextCell >= 0);
        Assert.DoesNotContain(Run(loaded), s => Frame(s).Attackers[0].Cell == Gap);
    }

    [Fact]
    public void WalkerReplansOnCompletionAtTheFork()
    {
        var calibration = New();
        calibration.Schedule(Build(WorkKind.Wall));
        long duration = Run(calibration, 450).Single(s => s.CompletedSections.Count > 0).Step;
        var game = New();
        // Reach x=4 after 15 movement steps. Finish as the next edge is selected.
        game.Schedule(Build(WorkKind.Wall, 466 - duration + 1));
        Run(game, 465);
        int fork = Cell(4, 7);
        Assert.Equal(fork, Assert.Single(game.Mission.Capture().Attackers).Cell);
        Assert.Equal(598, Assert.Single(game.Construction.Capture().Sections).Progress);
        Assert.True(game.Construction.TravelCost(Gap - 1, Gap) > 0);
        Assert.Equal(fork + 1, game.Mission.NextCell(fork, AttackerKind.Walker));
        var step = Assert.Single(Run(game, 1));
        Assert.Single(step.CompletedSections);
        Assert.Equal(-1, game.Construction.TravelCost(Gap - 1, Gap));
        Assert.Equal(fork - Width, Assert.Single(Frame(step).Attackers).NextCell);
        Assert.Equal(Gap, game.Mission.NextCell(Gap - 1, AttackerKind.Climber));
        Assert.Equal(fork + 1, game.Mission.NextCell(fork, AttackerKind.Climber));
    }

    [Fact]
    public void BypassCannotBeClosedByMissionCommands()
    {
        var game = New();
        var bad = Build(WorkKind.Wall);
        bad.Work.Cell = Cell(11, 2);
        Assert.Throws<ArgumentException>(() => game.Schedule(bad));
        bad.Work.Action = WorkAction.Block;
        Assert.Throws<ArgumentException>(() => game.Schedule(bad));
    }

    [Fact]
    public void PondConnectionSurvivesMissionReloadAndClearsOnRestart()
    {
        int end = Cell(14,7), bend = Cell(14,8), shore = Cell(15,8);
        var game = New();
        void Dig(int id, int cell) => game.Schedule(new PlanCommand
        {
            Step = game.Step + 1, Order = id, Author = "Ada", Settlement = "Dorf",
            Work = WorkCommand.Build(id, WorkKind.Trench, cell)
        });
        LastGap Terrain() => Load(game.Construction.Capture().Map);

        Dig(1, end);
        Dig(2, bend);
        Run(game, 200);
        Assert.True(Terrain().IsTrench(end) && Terrain().IsTrench(bend));
        Dig(3, shore);
        Run(game, 1);
        game = Reload(game);
        Assert.False(Terrain().HasPondWater(end));
        Run(game, 120);
        game = Reload(game);
        Assert.True(Terrain().HasPondWater(end));
        Assert.Equal(28, game.Construction.TravelCost(bend, end));
        game = game.RestartMission();
        Assert.False(Terrain().HasPondWater(end));
        Assert.False(Terrain().IsTrench(shore));
    }

    [Fact]
    public void OnlyCompletedTrenchSlowsTravel()
    {
        long Arrival(long? start)
        {
            var game = New();
            if (start.HasValue) game.Schedule(Build(WorkKind.Trench, start.Value));
            return Run(game).First(s => Frame(s).Attackers.FirstOrDefault().Cell == Gap).Step;
        }
        long normal = Arrival(null);
        Assert.Equal(normal, Arrival(440));
        Assert.True(Arrival(1) > normal);
    }

    [Fact]
    public void UpgradeChangesDamageOnlyAfterWorkFinishes()
    {
        int AfterFirstShot(long start)
        {
            var game = New();
            game.Schedule(Build(WorkKind.TowerUpgrade, start));
            return Frame(Run(game).First(s => Frame(s).ShotTarget == 0)).Attackers[0].Health;
        }
        Assert.Equal(4, AfterFirstShot(440));
        Assert.Equal(2, AfterFirstShot(1));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 2)]
    public void EntryIsHarmlessAndLethalStrikeEndsEvenABatchedAdvance(int health, int wave)
    {
        var game = New(new MissionRules { CauldronHealth = health });
        var trace = Run(game);
        var arrival = trace.First(s => Frame(s).Attackers.FirstOrDefault().Cell == Goal);
        Assert.Equal(health, Frame(arrival).Cauldron);
        Assert.False(Frame(arrival).Attackers[0].Struck);
        Assert.Equal(health - 1, Frame(trace[arrival.Step]).Cauldron);
        var last = Assert.Single(trace, s => Frame(s).Phase == MissionPhase.Defeat);
        Assert.Equal(wave, Frame(last).Wave);
        Assert.Equal(last.Step, game.Step);
        Assert.Equal(0, game.Mission.Cauldron);
        Assert.Empty(Run(game));
        Assert.Empty(Run(Reload(game)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RestartResetsEvenAfterLoadingAndRepeatsTheOutcome(bool defend)
    {
        var game = New();
        string initial = Save(game);
        if (defend) game.Schedule(Build(WorkKind.Wall));
        Run(game);
        Assert.Equal(defend ? MissionPhase.Victory : MissionPhase.Defeat, game.Mission.Phase);
        var again = Reload(game).RestartMission();
        Assert.Equal(initial, Save(again));
        foreach (var command in game.Mission.Capture().Commands) again.Schedule(command);
        Run(again);
        Assert.Equal(Save(game), Save(again));
    }

    [Fact]
    public void SaveDuringConstructionAndSecondWavePreservesEveryStepAndCommand()
    {
        var reference = New();
        var candidate = New();
        var commands = new[]
        {
            new PlanCommand { Step = 121, Order = 1, Author = "Bea", Settlement = "Dorf", Focus = "Turm" },
            Build(WorkKind.Wall),
            new PlanCommand { Step = 121, Author = "Ada", Settlement = "Dorf",
                Work = new WorkCommand { OrderId = 1, Action = WorkAction.Prioritize, Priority = 3 } }
        };
        foreach (var command in commands)
        {
            reference.Schedule(command);
            candidate.Schedule(command);
        }
        bool loadedInCombat = false;
        for (int step = 1; step <= 1200 && !reference.Mission.Finished; step++)
        {
            var expected = Run(reference, 1);
            var actual = Run(candidate, 1);
            var mission = candidate.Mission;
            if (step == 100)
            {
                var section = Assert.Single(candidate.Construction.Capture().Sections);
                Assert.True(section.Progress > 0 && section.Reserved.Stone > 0);
                Assert.Equal(2, candidate.Capture().Pending.Length);
                candidate = Reload(candidate);
            }
            if (!loadedInCombat && mission.Wave == 2 && mission.Capture().Cooldown > 0 &&
                mission.Capture().Attackers.Any(a => a.Active && a.TravelSpent > 0))
            {
                candidate = Reload(candidate);
                loadedInCombat = true;
            }
            var left = JsonSerializer.Serialize(new { events = expected, state = reference.Capture() }, Json);
            var right = JsonSerializer.Serialize(new { events = actual, state = candidate.Capture() }, Json);
            if (left != right)
                throw new XunitException($"Erste Abweichung in Schritt {step}, {Id}, {reference.RuleVersion}, " +
                    $"Startwert {reference.Seed}, Eingaben {JsonSerializer.Serialize(commands, Json)}\n" +
                    $"Soll {left}\nIst {right}");
        }
        Assert.True(loadedInCombat);
        Assert.Equal(MissionPhase.Victory, candidate.Mission.Phase);
        Assert.Equal(commands.OrderBy(c => c.Step).ThenBy(c => c.Order), candidate.Mission.Capture().Commands);
    }

    [Fact]
    public void InvalidWaveAndCorruptHistoryAreRejected()
    {
        var game = New();
        game.Schedule(Build(WorkKind.Wall));
        Run(game, 455);
        var state = game.Capture();
        state.Mission.Wave = 2;
        Assert.Throws<InvalidDataException>(() => GameSimulation.Restore(state, game.RuleVersion));
        state = game.Capture();
        state.Mission.Commands[0].Step = game.Step + 1;
        Assert.Throws<InvalidDataException>(() => GameSimulation.Restore(state, game.RuleVersion));
    }
}
