using System;
using System.IO;
using System.Linq;
using Xunit;
using Xunit.Abstractions;
using static Grimbel.Simulation.LastGap;
using static Grimbel.Simulation.SurfaceWater;

namespace Grimbel.Simulation.Tests;

public class WadingTests(ITestOutputHelper log)
{
    sealed class Ground : IWaterGround
    {
        public int HeightAt(int x, int z) => 3;
        public bool TryConfirm(int id, int cell, out int height, out bool trench)
        {
            height = 3;
            trench = true;
            return true;
        }
        public void Cancel(int id) { }
    }

    static int Centre(int cell) => First(cell) + Columns + 1;
    static GameSimulation New() => GameSimulation.CreateMission(758, new Materials(6, 2),
        new MissionRules { BuildSeconds = 1, RecoverySeconds = 1 }, earth: new Ground());

    // Isolate thresholds from inflow speed. Use the G9 sparse column reader
    // with an exactly balanced volume. Each pocket lies below its dry rim.
    static GameSimulation LoadWater(SimulationSnapshot state, int depth, params int[] probes)
    {
        var map = Load(state.Construction.Map);
        map.Water = new SurfaceWater(map);
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write((long)probes.Length * depth);
        writer.Write(0L);
        writer.Write(0L);
        foreach (int i in probes.Order())
        {
            writer.Write((ushort)i);
            writer.Write((byte)3);
            writer.Write(depth);
        }
        writer.Write(ushort.MaxValue);
        buffer.Position = 0;
        map.Water.Read(new BinaryReader(buffer));
        state.Construction.Map = map.Save();
        return GameSimulation.Restore(state, LastGapMission.Version, new Ground());
    }

    [Theory]
    [InlineData(150000, 300000)]
    [InlineData(100000, 200000)]
    public void SameForkBothDirectionsForAllProfiles(int shallow, int limit)
    {
        var saved = New().Capture();
        saved.Mission.Rules.Wading.Shallow = shallow;
        saved.Mission.Rules.Wading.Limit = limit;
        int wet = Cell(5, 7);
        foreach (var (depth, extra) in new[] {
            (0,0), (499,0), (500,10), (501,10), (shallow-1,10), (shallow,10),
            (shallow+1,30), (limit-1,30), (limit,30), (limit+1,-1), (500000,-1), (0,0) })
        {
            var board = LoadWater(saved, depth, Centre(wet)).Construction;
            foreach (int sign in new[] { 1, -1 })
            {
                int start = wet-sign, target = wet+sign;
                Assert.Equal(extra < 0 ? -1 : 10+extra, board.TravelCost(start, wet));
                Assert.Equal(board.TravelCost(start, wet), board.ClimbCost(start, wet));
                var worker = new WorkRoutes(board, new WorkCommand { Kind = WorkKind.Delivery, Cell = target });
                var walker = new WorkRoutes(board, false, target);
                var climber = new WorkRoutes(board, true, target);
                foreach (var tree in new[] { worker, walker, climber })
                {
                    Assert.Equal(extra is 0 or 10, tree.Next(start) == wet);
                    Assert.Equal(extra is 0 or 10 ? 20+2*extra : 68, tree.Distance(start));
                }
                log.WriteLine($"depth={depth} from={start} via(worker/walker/climber)={worker.Next(start)}/{walker.Next(start)}/{climber.Next(start)} cost={worker.Distance(start)}");
            }
        }
    }

    [Fact]
    public void DeepBorderBlocksBothDirectionsButNotAnOffAxisCorner()
    {
        int a = Cell(5, 7), b = a + 1;
        foreach (int probe in new[] { Centre(a)+1, Centre(b)-1 })
        {
            var board = LoadWater(New().Capture(), 300001, probe).Construction;
            Assert.Equal(-1, board.ExitCost(a,b));
            Assert.Equal(-1, board.ClimbCost(b,a));
        }
        var corner = LoadWater(New().Capture(), 300001, First(a)).Construction;
        Assert.Equal(10, corner.TravelCost(a,b));
    }

    [Fact]
    public void FloodedOccupantCanLeaveButNoOneCanEnter()
    {
        int wet = Cell(6,7);
        var saved = New().Capture();
        saved.Construction.Workers[0].Cell = wet;
        var game = LoadWater(saved, 400000, Centre(wet), Centre(wet+1));
        var board = game.Construction;
        Assert.Equal(-1, board.TravelCost(wet,wet-1));
        Assert.True(board.ExitCost(wet,wet-1) > 0);
        Assert.Equal(-1, board.ExitCost(wet,wet+1));
        Assert.Equal(-1, board.ClimbCost(wet-1,wet));
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration);
        game = GameSimulation.Restore(game.Capture(), game.RuleVersion, new Ground());
        game.Advance(SimulationTime.StepDuration * 8);
        var worker = game.Construction.Capture().Workers[0];
        Assert.True(Slopes.Neighbours(wet, worker.Cell));
        Assert.False(game.Construction.Flooded(worker.Cell));
    }

    static SimulationSnapshot Approaching(int cell)
    {
        var game = New();
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration * 10);
        var saved = game.Capture();
        saved.Mission.Attackers[0].Cell = cell;
        return saved;
    }

    [Fact]
    public void LastTickReopeningResumesAttackOtherwiseRetreatSurvivesWaveChange()
    {
        int cell = Cell(5,7);
        int[] ring = { Centre(cell-1), Centre(cell+1), Centre(cell-Width), Centre(cell+Width) };
        var game = LoadWater(Approaching(cell), 400000, ring);
        game.Advance(SimulationTime.StepDuration * 99);
        var wait = Assert.Single(game.Mission.Capture().Attackers);
        Assert.Equal(99, wait.BlockedTicks);
        Assert.True(wait.Active);
        var open = LoadWater(game.Capture(), 0);
        open.Advance(SimulationTime.StepDuration);
        var walking = Assert.Single(open.Mission.Capture().Attackers);
        Assert.Equal(cell+1, walking.NextCell);
        Assert.Equal(0, walking.BlockedTicks);
        game.Advance(SimulationTime.StepDuration);
        Assert.Equal(MissionPhase.Recovery, game.Mission.Phase);
        Assert.True(game.Mission.ReturnBlocked);
        game.Advance(SimulationTime.StepDuration * 10);
        Assert.Equal(2, game.Mission.Wave);
        var state = game.Capture();
        Assert.Equal(3, state.Mission.Attackers.Length);
        Assert.Equal(cell, state.Mission.Attackers[2].Cell);
        Assert.True(state.Mission.Attackers[2].OnMap);
        game = LoadWater(state, 0);
        game.Advance(SimulationTime.StepDuration * 20);
        var returned = game.Mission.Capture().Attackers[2];
        Assert.Equal(Entrance, returned.Cell);
        Assert.True(returned.Returned);
        Assert.False(returned.Struck);
        Assert.Equal(3, game.Mission.Cauldron);
    }

    [Fact]
    public void BankWorkCanCloseAWetSiteButNeedsAReachableStand()
    {
        var saved = New().Capture();
        saved.Construction.Workers[0].Cell = Gap+1;
        var game = LoadWater(saved, 400000, Centre(Gap));
        var order = WorkCommand.Build(1, WorkKind.Wall, Gap);
        order.WorkSteps = 20;
        game.Schedule(new PlanCommand { Step = 1, Author = "Test", Settlement = "Dorf", Work = order });
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration * 8);
        var before = Assert.Single(game.Construction.Capture().Sections);
        Assert.Equal(8, before.Progress);
        Assert.Equal(2, before.Used.Stone);
        Assert.Equal(4, before.Reserved.Stone);

        game = LoadWater(game.Capture(), 400000, Centre(Gap), Centre(Gap+1), Centre(Gap-1));
        var preview = EarthForecast.Run(GameSimulation.Restore(game.Capture(),game.RuleVersion,new Ground()),1);
        Assert.Contains(Gap,preview.NoAccess);
        Assert.Contains(Gap,preview.Sites);
        Assert.True(preview.Incomplete);
        game.Advance(SimulationTime.StepDuration * 5);
        var paused = Assert.Single(game.Construction.Capture().Sections);
        Assert.Equal(WorkState.NoAccess, paused.State);
        Assert.Equal(before.Progress, paused.Progress);
        Assert.Equal(before.Reserved, paused.Reserved);

        game = LoadWater(game.Capture(), 400000, Centre(Gap));
        game.Advance(SimulationTime.StepDuration * 30);
        var done = Assert.Single(game.Construction.Capture().Sections);
        Assert.Equal(WorkState.Done, done.State);
        Assert.Equal(order.Cost, done.Used);
        Assert.Equal(default, done.Reserved);
        Assert.Equal(default, game.Construction.Free);
    }

    [Fact]
    public void ClosedSitePreservesWorkAndStockWhileOtherWorkRuns()
    {
        int site = Construction.Home-1;
        var game = New();
        void Add(int id, int cell, int steps) => game.Schedule(new PlanCommand
        {
            Step = game.Step + 1, Author = "Test", Settlement = "Dorf", Order = id,
            Work = new WorkCommand { Action = WorkAction.Add, OrderId = id,
                Kind = WorkKind.Delivery, Cell = cell, WorkSteps = steps }
        });
        Add(1, site, 30);
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration * 8);
        var before = game.Construction.Capture();
        Assert.True(before.Sections[0].Progress > 0);
        game = LoadWater(game.Capture(), 400000, Centre(site));
        Add(2, Construction.Home, 4);
        game.Advance(SimulationTime.StepDuration * 10);
        var blocked = game.Construction.Capture();
        Assert.Equal(WorkState.NoAccess, blocked.Sections[0].State);
        Assert.Equal(before.Sections[0].Progress, blocked.Sections[0].Progress);
        Assert.Equal(WorkState.Done, blocked.Sections[1].State);
        game = LoadWater(game.Capture(), 0);
        game.Advance(SimulationTime.StepDuration * 30);
        var end = game.Construction.Capture();
        Assert.Equal(WorkState.Done, end.Sections[0].State);
        Assert.Equal(before.Free, end.Free);
    }
}
