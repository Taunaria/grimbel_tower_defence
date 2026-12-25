using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;
using Xunit.Abstractions;
using static Grimbel.Simulation.LastGap;
using static Grimbel.Simulation.SurfaceWater;

namespace Grimbel.Simulation.Tests;

public class SurfaceWaterTests(ITestOutputHelper log)
{
    static readonly int Shore = Cell(15,8), Bend = Cell(14,8), End = Cell(14,7), Branch = Cell(13,8);
    static int Centre(int cell) => First(cell) + Columns + 1;

    sealed class Ground : IWaterGround
    {
        public readonly List<Func<int,int,int>> Steps = new();
        Func<int,int,int> current;
        public int HeightAt(int x, int z) => current(x%3,z%3);
        public bool TryConfirm(int id, int cell, out int height, out bool trench)
        {
            current = Steps[id-1];
            height = current(1,1);
            trench = height <= 3;
            return true;
        }
        public void Cancel(int id) { }
    }

    static GameSimulation Start(Ground ground) =>
        GameSimulation.CreateMission(758, new Materials(6,2), new MissionRules { BuildSeconds=300 }, earth:ground);

    [Fact]
    public void FinalWaterSnapshotIsPublishedOnceBeforeSleeping()
    {
        var game=Start(new Ground());
        var before=game.Construction.Capture().Map;
        game.Paused=false;
        game.Advance(SimulationTime.StepDuration);
        var asleep=game.Construction.Capture().Map;
        Assert.False(before.SequenceEqual(asleep));
        Assert.True(game.Construction.Water.Changed);
        game.Advance(SimulationTime.StepDuration);
        Assert.False(game.Construction.Water.Changed);
        Assert.Equal(asleep,game.Construction.Capture().Map);
    }

    static void Queue(GameSimulation game, Ground ground, int tick, int cell, int height = 3,
        Func<int,int,int> profile = null)
    {
        ground.Steps.Add(profile ?? ((_,_)=>height));
        int id = ground.Steps.Count;
        game.Schedule(new PlanCommand {
            Step=tick, Order=id, Author="Test", Settlement="Dorf",
            Work=new WorkCommand { Action=WorkAction.Add, Kind=WorkKind.Terrain,
                Cell=cell, OrderId=id, WorkSteps=2 }
        });
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(5, false)]
    public void ForecastMatchesBothCheckpointsWithoutAdvancingOriginal(int height, bool inlet)
    {
        var ground = new Ground();
        var game = Start(ground);
        Queue(game,ground,1,End);
        Queue(game,ground,55,Bend);
        Queue(game,ground,110,Branch);
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration*164);
        game.Paused = true;
        Queue(game,ground,165,Shore,height);
        var saved = game.Capture();
        var isolated = new Ground();
        isolated.Steps.AddRange(ground.Steps);
        var copy = GameSimulation.Restore(saved,game.RuleVersion,isolated);
        var result = EarthForecast.Run(copy,4);
        Assert.True(game.Paused);
        Assert.Equal(164,game.Step);
        Assert.Equal(saved.Construction.Map,game.Construction.Capture().Map);
        Assert.Single(game.Capture().Pending);
        Assert.Equal(inlet,result.Inlet);
        Assert.Equal(inlet,result.Wet.Contains(End));
        Assert.False(result.Incomplete);
        Assert.Equal(EarthForecast.FollowTicks,result.End-result.Opening);
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration*(result.Opening-game.Step));
        Assert.Equal(result.AtOpening.Map,game.Construction.Capture().Map);
        game.Advance(SimulationTime.StepDuration*EarthForecast.FollowTicks);
        Assert.Equal(result.Result.Map,game.Construction.Capture().Map);
        Assert.Equal(result.Result.Workers,game.Construction.Capture().Workers);
        Assert.All(result.Returns,path=>Assert.Equal(Construction.Home,path.Last()));
        foreach (var kind in new[]{AttackerKind.Walker,AttackerKind.Climber})
        {
            var path = result.After[(int)kind];
            Assert.Equal(Entrance,path.First());
            Assert.Equal(Goal,path.Last());
            for(int i=1;i<path.Length;i++) Assert.Equal(game.Mission.NextCell(path[i-1],kind),path[i]);
        }
    }

    [Fact]
    public void ExistingInflowDoesNotTurnAnUnrelatedCutIntoAnInlet()
    {
        var ground = new Ground();
        var game = Start(ground);
        Queue(game,ground,1,Bend);
        Queue(game,ground,55,Shore);
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration*100);
        Assert.True(game.Construction.Water.Inflow>0);
        Queue(game,ground,101,Cell(12,7));
        var result = EarthForecast.Run(game,3);
        Assert.False(result.Inlet);
        Assert.True(result.Opening>100);
        Assert.DoesNotContain(Cell(12,7),result.Wet);
    }

    // Sum actual stored columns independently of the external flow counters.
    static void Balance(SurfaceWater water)
    {
        long sum = 0;
        for (int i=0; i<Size; i++)
        {
            if (Pond(Cell(i%Columns/3,i/Columns/3))) continue;
            int amount = water.Level(i)-water.Bed(i);
            if (amount < 0) throw new InvalidDataException($"Negative depth at {i}");
            sum += amount;
        }
        Assert.Equal(water.Inflow-water.Return-water.Outflow,sum);
    }

    [Fact]
    public void BranchDamAndOutletMatchEveryTickAcrossFrameRatesAndReload()
    {
        int[] cells = { Shore, Bend, End, Branch, Outlet };
        var reference = new List<byte[]>();
        var currents = new List<int[]>();
        foreach (int fps in new[]{30,60})
        {
            var ground = new Ground();
            var game = Start(ground);
            Queue(game,ground,1,End);
            Queue(game,ground,55,Bend);
            Queue(game,ground,110,Branch);
            Queue(game,ground,165,Shore);
            Queue(game,ground,500,Shore,5);
            Queue(game,ground,650,Outlet);
            game.Paused=false;
            long previous=0, trapped=0, returned=0, supplied=0;
            long Basin(SurfaceWater water)
            {
                long sum=0;
                foreach (int cell in new[]{Bend,End,Branch})
                for (int z=0; z<3; z++)
                for (int x=0; x<3; x++)
                {
                    int i=First(cell)+z*Columns+x;
                    sum+=water.Level(i)-water.Bed(i);
                }
                return sum;
            }
            log.WriteLine("tick | supply return drain | shore bend end branch outlet (level µm, east/north flux)");
            for (int frame=1; frame<=fps*100; frame++)
            {
                long time=TimeSpan.TicksPerSecond*frame/fps;
                var steps=game.Advance(TimeSpan.FromTicks(time-previous));
                previous=time;
                if (steps.Count==0) continue;
                Assert.Single(steps);
                var w=game.Construction.Water;
                Balance(w);
                byte[] saved=game.Construction.Capture().Map;
                var flux=cells.Select(Centre).SelectMany(i=>new[]{w.East(i),w.North(i)}).ToArray();
                if (fps==30)
                {
                    reference.Add(saved);
                    currents.Add(flux);
                }
                else
                {
                    Assert.Equal(reference[(int)game.Step-1],saved);
                    Assert.Equal(currents[(int)game.Step-1],flux);
                }
                if (fps==30 && (game.Step%25==0 || steps[0].CompletedSections.Count>0))
                    log.WriteLine($"{game.Step} | {w.Inflow} {w.Return} {w.Outflow} | "+
                        string.Join(" ",cells.Select(Centre).Select(i=>$"{w.Level(i)}({w.East(i)}/{w.North(i)})")));
                if (steps[0].CompletedSections.Contains(3))
                {
                    Assert.True(w.Wet(Shore));
                    var workers = game.Construction.Capture().Workers;
                    log.WriteLine($"G10 opening tick={game.Step} banks={workers[0].Cell},{workers[1].Cell}");
                    Assert.All(workers, worker => Assert.True(worker.Cell == Shore-Width || worker.Cell == Shore+1));
                }
                if (game.Step >= 164)
                {
                    int from = End-1;
                    int cost = game.Construction.TravelCost(from, End);
                    int walker = game.Mission.NextCell(from, AttackerKind.Walker);
                    int climber = game.Mission.NextCell(from, AttackerKind.Climber);
                    Assert.True(walker >= 0 && climber >= 0);
                    if (cost < 0)
                    {
                        Assert.NotEqual(End, walker);
                        Assert.NotEqual(End, climber);
                    }
                    if (game.Step is 164 or 475 or 625 or 1000)
                    {
                        log.WriteLine($"G10 fps={fps} tick={game.Step} depth={w.Level(Centre(End))-w.Bed(Centre(End))} cost={cost} walker={walker} climber={climber}");
                        Assert.Equal(game.Step switch { 164 => 31, 475 => 61, 625 => -1, _ => 41 }, cost);
                        Assert.Equal(game.Step is 164 or 1000, walker == End);
                        Assert.Equal(game.Step is 164 or 1000, climber == End);
                    }
                }
                if (game.Step==164) Assert.Equal(0,w.Volume);
                if (game.Step==225)
                {
                    Assert.True(w.Inflow>0);
                    game.Paused=true;
                    Assert.Empty(game.Advance(TimeSpan.FromSeconds(5)));
                    Assert.Equal(saved,game.Construction.Capture().Map);
                    if (fps==60) game=GameSimulation.Restore(game.Capture(),game.RuleVersion,ground);
                    game.Paused=false;
                }
                if (game.Step==499)
                    foreach (int cell in cells.Take(4)) Assert.InRange(w.Level(Centre(cell)),Lake-5000,Lake);
                if (game.Step==600)
                {
                    Assert.False(w.Wet(Shore));
                    Assert.True(w.Return>0 && w.Wet(Branch) && w.Wet(End));
                    supplied=w.Inflow;
                    returned=w.Return;
                    trapped=Basin(w);
                    Assert.True(trapped>0);
                }
                if (game.Step==649)
                {
                    Assert.Equal(supplied,w.Inflow);
                    Assert.True(Basin(w)>=trapped);
                    Assert.Equal(0,w.Outflow);
                    Assert.True(w.Return>=returned);
                }
                if (game.Step==1000)
                {
                    Assert.True(w.Outflow>0 && w.Volume<trapped);
                    Assert.Equal(supplied,w.Inflow);
                    Assert.Equal(supplied-returned,w.Volume+w.Outflow+(w.Return-returned));
                }
            }
            Assert.Equal(1000,game.Step);
        }
    }

    [Fact]
    public void CrestBlocksDiagonalAndSeparatedBasinUntilLowered()
    {
        var ground=new Ground();
        var game=Start(ground);
        Queue(game,ground,1,Shore);
        Queue(game,ground,65,Bend,profile:(x,z)=>x==1 ? 5 : 3);
        Queue(game,ground,130,Branch);
        Queue(game,ground,190,Cell(12,7));
        Queue(game,ground,260,Bend,profile:(x,z)=>x==1 ? 4 : 3);
        game.Paused=false;
        var w=game.Construction.Water;
        game.Advance(SimulationTime.StepDuration*259);
        Assert.True(w.Wet(Shore) && w.Wet(Bend));
        Assert.Equal(5*Layer,w.Bed(Centre(Bend)));
        Assert.Equal(3*Layer,w.Level(Centre(Bend)-1));
        Assert.False(w.Wet(Branch));
        var loaded=Load(game.Construction.Capture().Map);
        Assert.Equal(3*Layer,loaded.Water.Bed(Centre(Bend)-1));
        Assert.Equal(5*Layer,loaded.Water.Bed(Centre(Bend)));
        game.Advance(SimulationTime.StepDuration*350);
        Assert.True(w.Wet(Branch));
        Assert.False(w.Wet(Cell(12,7)));
        Assert.True(w.Level(Centre(Bend))>4*Layer);
        Balance(w);
    }

    [Fact]
    public void MovingWaterKeepsFluxAndLegacyDepthsResumeAtTheSameTick()
    {
        var ground=new Ground();
        var game=Start(ground);
        Queue(game,ground,1,Bend);
        Queue(game,ground,55,Shore);
        game.Paused=false;
        while(game.Construction.Water.Inflow==0 && game.Step<150)
            game.Advance(SimulationTime.StepDuration);
        var water=game.Construction.Water;
        var state=game.Capture();
        var map=Load(state.Construction.Map);
        Assert.Contains(Enumerable.Range(0,Size),i=>water.East(i)!=0 || water.North(i)!=0);
        for(int i=0;i<Size;i++)
        {
            Assert.Equal(water.East(i),map.Water.East(i));
            Assert.Equal(water.North(i),map.Water.North(i));
        }
        state.Construction.Map=map.Save(legacyWater:true);
        var old=GameSimulation.Restore(state,game.RuleVersion,ground);
        for(int i=0;i<100;i++)
        {
            game.Advance(SimulationTime.StepDuration);
            old.Advance(SimulationTime.StepDuration);
            Assert.Equal(game.Construction.Capture().Map,old.Construction.Capture().Map);
        }
    }

    [Fact]
    public void RejectsUnbalancedWaterSave()
    {
        var game=Start(new Ground());
        byte[] bytes=game.Construction.Capture().Map;
        bytes[^26]=1;
        Assert.Throws<InvalidDataException>(()=>Load(bytes));
    }
}
