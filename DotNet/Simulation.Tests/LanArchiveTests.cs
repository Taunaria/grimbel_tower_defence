using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Grimbel.Map;
using Grimbel.Simulation;
using Xunit;

namespace Grimbel.Tests;

// Use the same class as the other socket tests so xUnit serializes access to the LAN port.
public sealed partial class LanRoomTests
{
    sealed class Storage : IDisposable
    {
        public readonly string Root = Directory.CreateTempSubdirectory("gtd-lan-").FullName;
        public readonly LanRoom Room = new("test");
        public readonly GameSimulation Game = GameSimulation.CreateMission(758,new Materials(6,2));
        static readonly JsonSerializerOptions Json = new() { IncludeFields=true };
        public LanArchive Archive(string version="1", Action<Stream,byte[]> write=null) =>
            new(Path.Combine(Root,"Lan"),version,Room,s=>JsonSerializer.Serialize(s,Json),
                s=>JsonSerializer.Deserialize<LanSave>(s,Json),write);

        public Storage()
        {
            Room.Open();
            Assert.True(Room.ConfirmTeams(new LanLineup(LanTeam.Blue,computer:LanTeam.Blue,
                partner:new CoopPartner(PartnerStrength.Strong,PartnerStyle.Build)),Room.Revision,0));
            Room.Start();
        }

        public void Dispose()
        {
            Room.Dispose();
            Directory.Delete(Root,true);
        }
    }

    [Fact]
    public void RotationIsPerPartyAndDoesNotOverwriteManualOrSoloFiles()
    {
        using var s=new Storage();
        var archive=s.Archive();
        var solo=Path.Combine(s.Root,"home-1.json");
        File.WriteAllText(solo,"unverändert");
        var first=archive.Party;
        archive.Save(s.Game.Capture(),0,-1,SaveReason.Manual,"../Mauer");
        archive.Save(s.Game.Capture(),0,-1,SaveReason.Manual,"../Mauer");
        var manual=archive.Choices(out _).ToDictionary(e=>e.Path,e=>File.ReadAllBytes(e.Path));
        Assert.Equal(2,manual.Count);
        for (int p=0;p<2;p++)
        {
            if (p==1) archive.NewParty();
            for (int i=1;i<=6;i++)
            {
                var game=s.Game;
                game.Paused=false;
                game.Advance(SimulationTime.StepDuration);
                archive.Save(game.Capture(),i,-1,SaveReason.Wave|SaveReason.Interval);
                archive.Save(game.Capture(),i,-1,SaveReason.Exit);
            }
        }
        var entries=archive.Choices(out int skipped);
        Assert.Equal(0,skipped);
        Assert.Equal(12,entries.Length);
        Assert.Equal(Enumerable.Range(4,5).Select(i=>(long)i),entries.Where(e=>e.Party==first &&
            !manual.ContainsKey(e.Path)).Select(e=>e.Number).OrderBy(n=>n));
        Assert.Equal(5,entries.Count(e=>e.Party!=first));
        foreach (var file in manual) Assert.Equal(file.Value,File.ReadAllBytes(file.Key));
        Assert.Equal("unverändert",File.ReadAllText(solo));
    }

    [Fact]
    public void FailedRotationLeavesEveryVerifiedSlotAndBlocksControlChange()
    {
        using var s=new Storage();
        int fault=0;
        var archive=s.Archive(write:(stream,data)=>{
            stream.Write(data,0,fault==0 ? data.Length : data.Length/2);
            if (fault==1) throw new IOException("Disk full");
            if (fault==2) throw new OperationCanceledException();
        });
        for (int i=0;i<5;i++) archive.Save(s.Game.Capture(),i,-1,SaveReason.Wave);
        var original=archive.Choices(out _).ToDictionary(e=>e.Path,e=>File.ReadAllBytes(e.Path));
        Assert.Equal(5,original.Count);
        void Attempt() => archive.Save(s.Game.Capture(),5,-1,SaveReason.Control);
        fault=1;
        Assert.Throws<IOException>(Attempt);
        fault=2;
        Assert.Throws<OperationCanceledException>(Attempt);
        fault=3;
        Assert.Throws<InvalidDataException>(Attempt);
        foreach (var file in original) Assert.Equal(file.Value,File.ReadAllBytes(file.Key));
        Assert.Empty(Directory.GetFiles(s.Root,"*.tmp",SearchOption.AllDirectories));
        s.Room.BeforeLeave=()=>false;
        s.Room.Menu();
        Assert.True(s.Room.Started && s.Room.LeaveFailed);
        s.Room.BeforeLeave=()=>true;
        s.Room.Menu();
        Assert.False(s.Room.Started);
    }

    [Fact]
    public void BrokenAndIncompatibleSavesAreSkippedWithoutReplacingCurrentParty()
    {
        using var s=new Storage();
        var archive=s.Archive();
        archive.Save(s.Game.Capture(),0,-1,SaveReason.Interval);
        archive.Save(s.Game.Capture(),1,-1,SaveReason.Exit);
        var candidates=archive.Choices(out _);
        var last=candidates[0];
        File.WriteAllText(last.Path,"truncated");
        File.WriteAllText(last.Path+".tmp","unfinished");
        var restarted=s.Archive();
        string party=restarted.Party;
        Assert.Throws<InvalidDataException>(()=>restarted.Load(last,out _));
        Assert.Equal(party,restarted.Party);
        Assert.Empty(s.Archive("2").Choices(out int rejected));
        Assert.Equal(2,rejected);
        var fallback=Assert.Single(restarted.Choices(out int skipped));
        Assert.Equal(1,skipped);
        Assert.Equal(candidates[1].Id,restarted.Load(fallback,out _).Id);
        Assert.Equal(archive.Party,restarted.Party);
    }

    [Fact]
    public void OlderManualSaveResumesOnlyWithMatchingLineupAndRules()
    {
        using var s=new Storage();
        var archive=s.Archive();
        var roster=s.Room.Lineup;
        archive.Save(s.Game.Capture(),0,-1,SaveReason.Manual,"Plan");
        var plan=Assert.Single(archive.Choices(out _));
        for (int i=0;i<5;i++) archive.Save(s.Game.Capture(),i,-1,SaveReason.Wave);
        var oldest=archive.Choices(out _).Single(e=>e.Number==2);
        archive.Save(s.Game.Capture(),6,-1,SaveReason.Exit);
        Assert.Throws<InvalidDataException>(()=>archive.Load(oldest,out _));

        s.Room.Menu();
        s.Room.Open();
        Assert.True(s.Room.ConfirmTeams(new LanLineup(LanTeam.Blue,computer:LanTeam.Blue),s.Room.Revision,0));
        Assert.Empty(s.Archive().Choices(out _));
        Assert.True(s.Room.ConfirmTeams(roster,s.Room.Revision,0));
        Assert.True(s.Room.Confirm(new LanOptions(600),s.Room.Revision,0));
        Assert.Empty(s.Archive().Choices(out _));
        Assert.True(s.Room.Confirm(LanOptions.Default,s.Room.Revision,0));
        var restarted=s.Archive();
        restarted.Load(plan,out var game);
        Assert.Equal(0,game.Step);
        restarted.Save(game.Capture(),0,-1,SaveReason.Control);
        var list=restarted.Choices(out _);
        Assert.Equal(8,list[0].Number);
        Assert.Equal(plan.Id,list.Last().Id);
    }

    [Fact]
    public void SimulationTimeWaveBoundaryAndPendingOrdersSurviveLoad()
    {
        using var s=new Storage();
        var archive=s.Archive();
        var game=s.Game;
        Assert.Empty(game.Advance(TimeSpan.FromMinutes(6)));
        Assert.Equal((SaveReason)0,LanArchive.Due(game.Step,MissionPhase.Planning,MissionPhase.Planning));
        Assert.Equal((SaveReason)0,LanArchive.Due(2999,MissionPhase.Attack,MissionPhase.Attack));
        Assert.Equal(SaveReason.Interval|SaveReason.Wave,LanArchive.Due(3000,MissionPhase.Attack,MissionPhase.Recovery));
        Assert.Equal(SaveReason.Interval,LanArchive.Due(6000,MissionPhase.Building,MissionPhase.Building));
        Assert.Equal(SaveReason.Wave,LanArchive.Due(6213,MissionPhase.Attack,MissionPhase.Victory));
        archive.Save(game.Capture(),0,-1,SaveReason.Control);
        Assert.Equal(OrderResult.Accepted,CoopOrders.Submit(game,"e",CoopOrders.Host,new CoopRequest {
            Epoch="e",Action=WorkAction.Add,Kind=WorkKind.Wall,Cells=new[]{LastGap.Gap} }));
        archive.Save(game.Capture(),0,-1,SaveReason.Exit);
        var entries=archive.Choices(out _);
        Assert.Equal(2,entries.Length);
        var saved=archive.Load(entries[0],out var copy);
        Assert.Single(copy.Capture().Pending);
        var ai=new CoopPartner(saved.Strength,saved.Style);
        game.Paused=copy.Paused=false;
        for (int i=0;i<350;i++)
        {
            s.Room.Lineup.Partner.Plan(game,"original");
            ai.Plan(copy,"new");
            Assert.Equal(game.Advance(SimulationTime.StepDuration)[0].RandomValue,
                copy.Advance(SimulationTime.StepDuration)[0].RandomValue);
        }
        Assert.Equal(game.Construction.Capture().Free,copy.Construction.Capture().Free);
        Assert.Equal(game.Mission.Capture().Commands,copy.Mission.Capture().Commands);
        Assert.Equal(game.Construction.Capture().Map,copy.Construction.Capture().Map);
    }
}
