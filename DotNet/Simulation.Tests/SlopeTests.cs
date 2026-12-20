using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation.Tests;

public class SlopeTests
{
    private sealed class Terrain : ISlopeOrders
    {
        public readonly Dictionary<int, SoilProfile> Profiles = new();
        public readonly Dictionary<int, SoilProfile> Targets = new();
        public SoilProfile Current(int cell) => Profiles.GetValueOrDefault(cell, new SoilProfile(6));
        public SoilProfile Target(int id, int cell) => Targets[cell];
        public bool TryConfirm(int id, int cell, out int height, out bool trench)
        {
            Profiles[cell] = Target(id, cell);
            height = Profiles[cell].Height;
            trench = height <= 3;
            return true;
        }
        public void Cancel(int id) { }
    }

    private readonly Terrain ground = new();
    private readonly GameSimulation game;
    private static readonly int High = Cell(14,6), Foot = High-1;
    private int sequence;
    public SlopeTests()
    {
        game = GameSimulation.CreateMission(758, new Materials(6,2), earth:ground);
        game.Paused = false;
    }

    private void Send(WorkCommand command) => game.Schedule(new PlanCommand
    {
        Step = game.Step + 1, Order = ++sequence, Author = "Spieler", Settlement = "Dorf", Work = command
    });

    private void Change(int id, WorkAction action) => Send(new WorkCommand { OrderId = id, Action = action });
    private void Tick(int steps = 1) => game.Advance(SimulationTime.StepDuration * steps);
    private WorkSection Job(int id) => game.Construction.Capture().Sections.Single(s => s.Order.OrderId == id);
    private void Build(int id, int cell, int height)
    {
        ground.Targets[cell] = new SoilProfile(height);
        Send(new WorkCommand { OrderId = id, Kind = WorkKind.Terrain, Cell = cell, WorkSteps = 8, Action = WorkAction.Add });
    }

    [Theory]
    [InlineData(Slopes.Soil,749,true)]
    [InlineData(Slopes.Soil,750,true)]
    [InlineData(Slopes.Soil,751,false)]
    [InlineData(Slopes.Fill,1499,true)]
    [InlineData(Slopes.Fill,1500,true)]
    [InlineData(Slopes.Fill,1501,false)]
    public void ExactLimits(int limit, int rise, bool allowed) =>
        Assert.Equal(allowed, Slopes.Fits(rise, 1000, limit));

    [Theory]
    [InlineData(2,false,true)]
    [InlineData(3,false,true)]
    [InlineData(4,false,false)]
    [InlineData(5,true,true)]
    [InlineData(6,true,true)]
    [InlineData(7,true,false)]
    public void MissionProfiles(int rise, bool fill, bool allowed)
    {
        var target = new SoilProfile(6+rise, fill ? (1 << (6+rise)) - (1 << 6) : 0);
        Assert.Equal(allowed, game.Construction.SlopeBlock(High,target) == null);
        Assert.Equal(Slopes.Soil, new SoilProfile(10,1 << 9).LimitAbove(6));
    }

    [Fact]
    public void IndependentSectionFinishesBeforePausedSupportAcrossTileSeam()
    {
        ground.Profiles[Foot] = new SoilProfile(3);
        Build(1,High,8);
        Build(1,High+1,8);
        Send(Slopes.Support(2,High,Foot));
        Change(2,WorkAction.Pause);
        Tick(70);
        Assert.Equal(6,ground.Current(High).Height);
        Assert.Equal(8,ground.Current(High+1).Height);
        Assert.Equal(6,game.Construction.Free.Stone);
        Change(2,WorkAction.Resume);
        for(int i=0;i<80 && Job(2).State!=WorkState.Done;i++)
        {
            Assert.Equal(6,ground.Current(High).Height);
            Tick();
        }
        Assert.Equal(WorkState.Done,Job(2).State);
        Tick(60);
        Assert.Equal(8,ground.Current(High).Height);
        Assert.Equal(4,game.Construction.Free.Stone);
        Change(1,WorkAction.Cancel);
        Tick();
        Assert.Equal(8,ground.Current(High+1).Height);
    }

    [Fact]
    public void WrongPositionSideAndProtectedSiteDoNotSupportCut()
    {
        ground.Profiles[High] = new SoilProfile(8);
        Assert.Throws<ArgumentException>(()=>Send(Slopes.Support(5,Tower,Tower+1)));
        Assert.Throws<ArgumentException>(()=>Send(Slopes.Support(6,High,High+2)));
        Send(Slopes.Support(2,Foot,High));
        Send(Slopes.Support(3,High,High+1));
        Build(1,Foot,3);
        Tick(100);
        Assert.Equal(WorkState.Done,Job(2).State);
        Assert.Equal(WorkState.Done,Job(3).State);
        Assert.Equal(WorkState.NeedsSupport,Job(1).State);
        Assert.Equal(6,ground.Current(Foot).Height);
        Assert.Equal(WorkState.TooSteep,game.Construction.SlopeBlock(Tower+1,new SoilProfile(10)));
    }

    [Fact]
    public void CancelTwiceRefundsOnlyUnspentStone()
    {
        Send(Slopes.Support(1,High,Foot));
        for(int i=0;i<90;i++) { Tick(); if(Job(1).Used.Stone==1) break; }
        Assert.Equal(1,Job(1).Used.Stone);
        Change(1,WorkAction.Pause);
        Tick(10);
        Assert.Equal(WorkState.Paused,Job(1).State);
        Change(1,WorkAction.Cancel);
        Change(1,WorkAction.Cancel);
        Tick();
        Assert.Equal(5,game.Construction.Free.Stone);
        Assert.Equal(0,Job(1).Reserved.Stone);
        Assert.Equal(WorkState.Cancelled,Job(1).State);
    }

    [Fact]
    public void DismantleAndDamageKeepLoadedGroundSafe()
    {
        ground.Profiles[Foot] = new SoilProfile(3);
        Send(Slopes.Support(2,High,Foot));
        Build(1,High,8);
        Tick(100);
        Assert.Equal(8,ground.Current(High).Height);
        Change(2,WorkAction.Dismantle);
        Tick();
        Assert.False(Job(2).Removed);
        Assert.Equal(WorkState.TooSteep,game.Construction.SlopeBlock(High,new SoilProfile(10)));
        Assert.True(game.Construction.DamageSupport(2));
        Assert.True(Job(2).Remnant);
        Build(3,High,9);
        Tick(30);
        Assert.Equal(WorkState.NeedsSupport,Job(3).State);
        Send(Slopes.Support(4,High,Foot));
        Tick(100);
        Assert.True(Job(2).Removed);
        Assert.Equal(9,ground.Current(High).Height);
        Build(5,High,6);
        Tick(60);
        Change(4,WorkAction.Dismantle);
        Tick();
        Assert.True(Job(4).Removed);
        Assert.Equal(6,ground.Current(High).Height);
        Assert.Equal(2,game.Construction.Free.Stone);
    }

    [Fact]
    public void LosingAnUnloadedSupportStopsWorkBeforePublication()
    {
        ground.Profiles[Foot] = new SoilProfile(3);
        Send(Slopes.Support(1,High,Foot));
        Tick(80);
        Assert.Equal(WorkState.Done,Job(1).State);
        Build(2,High,8);
        for(int i=0;i<60;i++) { Tick(); if(Job(2).Progress>0) break; }
        Assert.InRange(Job(2).Progress,1,7);
        Change(1,WorkAction.Dismantle);
        Tick(40);
        Assert.True(Job(1).Removed);
        Assert.Equal(WorkState.NeedsSupport,Job(2).State);
        Assert.Equal(6,ground.Current(High).Height);
        Assert.Equal(4,game.Construction.Free.Stone);
    }

    [Fact]
    public void LoweringAfterDamageReleasesTheRemnantWithoutARefund()
    {
        ground.Profiles[Foot] = new SoilProfile(3);
        Send(Slopes.Support(1,High,Foot));
        Build(2,High,8);
        Tick(100);
        Assert.True(game.Construction.DamageSupport(1));
        Assert.True(Job(1).Remnant);
        Build(3,High,6);
        Tick(60);
        Assert.True(Job(1).Removed);
        Assert.False(game.Construction.DamageSupport(1));
        Assert.Equal(4,game.Construction.Free.Stone);
        Assert.Equal(WorkState.NeedsSupport,game.Construction.SlopeBlock(High,new SoilProfile(8)));
    }
}
