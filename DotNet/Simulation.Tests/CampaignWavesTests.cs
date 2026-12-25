using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Grimbel.Simulation;
using Xunit;
using static Grimbel.Simulation.CampaignProgress;

public sealed class CampaignWavesTests
{
    static readonly JsonSerializerOptions Fields = new() { IncludeFields = true };
    static WaveGround Map() => new(new LastGap());
    static CampaignWaves Start(string mission, WaveGround map, int life = 1000, int hold = 15)
        => new(new WavePlan(mission,WaveLevel.Baumeister,1222,1,3,hold),map,2,life) { Paused=false };

    static void Run(CampaignWaves game, long ticks, int workers = 2)
    {
        for (long i=0;i<ticks;i++) game.Step(workers);
    }

    [Theory]
    [InlineData(0,1,130,75)]
    [InlineData(0,2,130,75)]
    [InlineData(1,1,100,100)]
    [InlineData(1,2,100,100)]
    [InlineData(2,1,80,130)]
    [InlineData(2,2,80,130)]
    public void ReplayEveryStepAfterSave(int level, int players, int stock, int percent)
    {
        foreach (string mission in new[]{Blubbern, Mill, Finale})
        {
            var plan = new WavePlan(mission,(WaveLevel)level,42,players);
            int capacity=players*2;
            Assert.Equal(stock,plan.Supply(100));
            Assert.Equal(percent,plan.EnemyPercent);
            var first = new CampaignWaves(plan,Map(),capacity,1000){ Paused=false };
            Run(first,first.Start+7,capacity);
            var json = JsonSerializer.Serialize(first.Capture(),Fields);
            var second = CampaignWaves.Restore(JsonSerializer.Deserialize<WaveSave>(json,Fields)!,Map());
            for(int i=0;i<2400;i++)
            {
                first.Paused=second.Paused=i>=50 && i<100;
                _=plan.Preview(first.Wave,capacity);
                first.Step(capacity);
                second.Step(capacity);
                Assert.Equal(first.Tick,second.Tick);
                Assert.Equal(first.Life,second.Life);
                Assert.Equal(first.Wave,second.Wave);
                Assert.Equal(first.State,second.State);
                Assert.Equal(first.Units,second.Units);
                Assert.Equal(first.Groups,second.Groups);
                for (int j=0;j<first.Groups.Count;j++) Assert.Equal(first.Queue(j),second.Queue(j));
            }
            Assert.Equal(JsonSerializer.Serialize(first.Capture(),Fields),JsonSerializer.Serialize(second.Capture(),Fields));
        }
    }

    [Fact]
    public void PreviewUsesSeedAndFreezesTeamCapacity()
    {
        var plan = new WavePlan(Blubbern,WaveLevel.Baumeister,1,2);
        var game = new CampaignWaves(plan,Map(),2,99){ Paused=false };
        var announced=game.Groups.ToArray();
        Run(game,game.Start-1,6);
        Assert.Equal(announced,game.Groups);
        Assert.True(plan.Preview(1,6).Single().Count > announced.Single().Count);
        Assert.True(plan.Preview(2,2)[1].Offset>0);
        Assert.True(Enumerable.Range(1,5000).Select(s => new WavePlan(Blubbern,WaveLevel.Baumeister,
            (uint)s,2).Preview(2,2)[1].Offset).Distinct().Count()>1);
        Assert.All(plan.Preview(6,4),g=>Assert.Equal(0,g.Offset));
        Assert.Single(plan.Preview(6,4),g=>g.Role==Raider.Captain && g.Count==1);
        Assert.Equal(4,new WavePlan(Finale,WaveLevel.Baumeister,1,1).Preview(10,2).Select(g=>g.Side).Distinct().Count());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SameSideLastTickOrRepelled(bool reopen)
    {
        var map=Map();
        var game=Start(Blubbern,map);
        map.Close(LastGap.Entrance,true);
        Assert.Throws<ArgumentException>(()=>Start(Blubbern,map));
        Run(game,game.Start+98);
        Assert.Empty(game.Units);
        Assert.Equal(99,game.Queue(0).Blocked);
        game.Paused=true;
        Run(game,300);
        game=CampaignWaves.Restore(game.Capture(),map);
        Assert.Equal(99,game.Queue(0).Blocked);
        game.Paused=false;
        if (reopen) map.Close(LastGap.Entrance,false);
        game.Step(2);
        if (reopen)
        {
            Assert.Equal(LastGap.Entrance,Assert.Single(game.Units).Cell);
            Assert.Equal(0,game.Repelled);
        }
        else
        {
            Assert.Empty(game.Units);
            Assert.Equal(1,game.Repelled);
            Assert.Equal(2,game.Wave);
        }
    }

    [Fact]
    public void OneBlockedSideDoesNotCancelOtherGroupsOrBoss()
    {
        var map=Map();
        var game=Start(Finale,map);
        map.Close(map.Entrance(Approach.East),true);
        Run(game,game.Start+99);
        Assert.Equal(1,game.Repelled);
        Assert.Equal(BossPhase.Rocks,game.Phase);
        Assert.Equal(1,game.Wave);
        long due=game.Start+game.Groups[1].Offset;
        Run(game,due-game.Tick-1);
        Assert.Empty(game.Units);
        game.Step(2);
        Assert.Equal(due,game.Tick);
        Assert.Equal(Approach.South,Assert.Single(game.Units).Side);
    }

    [Fact]
    public void TrappedReturnerCannotHoldUpLaterWaves()
    {
        var map=Map();
        var game=Start(Blubbern,map);
        Run(game,game.Start+7);
        int trapped=game.Units[0].Cell;
        map.Close(trapped,true);
        Run(game,CampaignWaves.WaitLimit);
        Assert.True(game.Units[0].Returning);
        Run(game,400);
        Assert.Equal(2,game.Wave);
        Assert.Equal(trapped,game.Units[0].Cell);
        map.Close(trapped,false);
        Run(game,50);
        Assert.DoesNotContain(game.Units,u=>u.Id==1);
    }

    [Fact]
    public void StaggeredGroupKeepsWaveOpen()
    {
        var game=Start(Blubbern,Map());
        Run(game,game.Start+300);
        Assert.Equal(2,game.Wave);
        Run(game,game.Start-game.Tick+30);
        foreach (var u in game.Units.ToArray()) game.Hit(u.Id,10);
        game.Step(2);
        Assert.Equal(2,game.Wave);
        Assert.Equal(MissionPhase.Attack,game.State);
        Assert.True(game.Queue(1).Remaining>0);
        Run(game,game.Queue(1).Due-game.Tick);
        Assert.NotEmpty(game.Units);
    }

    [Fact]
    public void MovementProfilesAndMidEdgeReroute()
    {
        var map=Map();
        int shore=LastGap.Cell(15,14);
        Assert.True(LastGap.Pond(map.Next(Raider.Newt,shore,map.Goal,-1).cell));
        Assert.False(LastGap.Pond(map.Next(Raider.Foot,shore,map.Goal,-1).cell));
        int wall=LastGap.Cell(11,8);
        Assert.Equal(-1,map.Next(Raider.Foot,wall,map.Goal,-1).cell);
        Assert.True(map.Next(Raider.Climber,wall,map.Goal,-1).cell>=0);
        var game=Start(Blubbern,map);
        Run(game,game.Start+2);
        int next=game.Units[0].Next;
        map.Close(next,true);
        game.Step(2);
        Assert.NotEqual(next,game.Units[0].Next);
        Run(game,500);
        Assert.Equal(2,game.Wave);
    }

    [Fact]
    public void EndlessMillResetsAndEndsEvenInCombat()
    {
        var game=Start(Mill,Map(),hold:1);
        Run(game,game.Start+10L*game.Plan.Interval+2);
        Assert.Equal(11,game.Wave);
        for (int i=0;i<9;i++) game.Step(2,3);
        game.Step(2,2);
        Assert.Equal(0,game.FlowTicks);
        for (int i=0;i<10;i++) game.Step(2,3);
        Assert.NotEmpty(game.Units);
        Assert.Equal(MissionPhase.Victory,game.State);
        long end=game.Tick;
        Run(game,1000);
        Assert.Equal(end,game.Tick);
    }

    [Fact]
    public void LethalStrikeBeatsFlowAndFreezesClock()
    {
        var game=Start(Mill,Map(),1,1);
        for(int i=0;i<9;i++) game.Step(2,3);
        game.Step(2,3,externalDamage:1);
        Assert.Equal(MissionPhase.Defeat,game.State);
        Run(game,10);
        Assert.Equal(10,game.Tick);
    }

    [Fact]
    public void BossEventsOnceAndAllConditionsRequired()
    {
        var game=Start(Finale,Map());
        var phases=new List<(int,BossPhase)>();
        game.PhaseStarted+=phase=>phases.Add((game.Wave,phase));
        Run(game,game.Start+12L*game.Plan.Interval);
        Assert.Equal(new[]{(1,BossPhase.Rocks),(6,BossPhase.Breach),(10,BossPhase.Charge)},phases);
        Assert.False(game.Finished);
        game.Step(2,grummsFled:true);
        Assert.False(game.Finished);
        game.Step(2,filled:true);
        Assert.Equal(MissionPhase.Victory,game.State);
    }

    [Fact]
    public void VillageAndCaptain()
    {
        var game=Start(Blubbern,Map());
        Run(game,game.Start+5L*game.Plan.Interval);
        var captain=Assert.Single(game.Units,u=>u.Role==Raider.Captain);
        Assert.True(game.Hit(captain.Id,4));
        Assert.Equal(10,game.Units.Single(u=>u.Id==captain.Id).Health);
        Run(game,500);
        Assert.Equal(MissionPhase.Victory,game.State);
        var bad=game.Capture();
        bad.Version++;
        Assert.Throws<InvalidDataException>(()=>CampaignWaves.Restore(bad,Map()));
    }
}
