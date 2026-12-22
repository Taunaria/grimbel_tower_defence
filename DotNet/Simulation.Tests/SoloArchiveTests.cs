using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Grimbel.Map;
using Grimbel.Simulation;
using Xunit;

namespace Grimbel.Tests;

public sealed class SoloArchiveTests : IDisposable
{
    readonly string root=Directory.CreateTempSubdirectory("gtd-solo-").FullName;
    readonly string party=Guid.NewGuid().ToString("N");
    readonly GameSimulation game=GameSimulation.CreateMission(758,new Materials(6,2));
    readonly JsonSerializerOptions json=new() { IncludeFields=true };

    SoloArchive Open() => new(Path.Combine(root,"Solo"),s=>JsonSerializer.Serialize(s,json),
        s=>JsonSerializer.Deserialize<SimulationSnapshot>(s,json));
    public void Dispose() => Directory.Delete(root,true);
    string FileIn(SoloArchive.Entry entry,string file) =>
        Path.Combine(root,"Solo",entry.Owner,entry.Party,entry.Id,file);

    SoloArchive.Campaign Village(SoloArchive store) => new(store,h=>JsonSerializer.Serialize(h,json),
        s=>JsonSerializer.Deserialize<HomeVillage>(s,json));

    [Fact]
    public void VillageSurvivesQueuedAndCompletedWorkWithoutChangingMissionOrVisit()
    {
        var store=Open();
        Assert.Throws<InvalidDataException>(()=>Village(store));
        store.Apply(0,"Fips",0);
        var entry=store.Save(party,game.Capture(),new byte[]{7});
        string visit=Path.Combine(root,"home-1.json");
        File.WriteAllText(visit,"visit");
        var home=Village(store);
        int cell=LastGap.Cell(16,8);
        Assert.Equal(new Materials(60,20),home.Game.Construction.Free);
        Assert.Equal(OrderResult.Accepted,CoopOrders.Submit(home.Game,null,CoopOrders.Host,
            new CoopRequest { Action=WorkAction.Add, Kind=WorkKind.Wall, Cells=new[]{cell} }));
        home.Save();
        home=Village(Open());
        Assert.Single(home.Game.Capture().Pending);
        home.Game.Paused=false;
        home.Game.Advance(SimulationTime.StepDuration*1000);
        home.Save();
        var snapshot=JsonSerializer.Serialize(home.Game.Capture(),json);
        store=Open();
        store.Apply(1,"Fips",1);
        Assert.Equal(new Materials(60,20),Village(store).Game.Construction.Free);
        Assert.Empty(store.List());
        store.Apply(0,"Knolle",2);
        var restored=Village(Open());
        Assert.True(restored.Game.Construction.IsWall(cell));
        Assert.Equal(new Materials(54,18),restored.Game.Construction.Free);
        Assert.Equal(snapshot,JsonSerializer.Serialize(restored.Game.Capture(),json));
        Assert.Equal(entry.Id,Assert.Single(store.List()).Id);
        Assert.Equal(new byte[]{7},store.Picture(entry));
        Assert.Equal("visit",File.ReadAllText(visit));
    }

    [Fact]
    public void CampaignPreviewNeverCreatesOrReplacesAFile()
    {
        var store=Open();
        int? Preview() => SoloArchive.Campaign.Preview(store,
            value=>JsonSerializer.Deserialize<HomeVillage>(value,json));
        Assert.Null(Preview());
        store.Apply(0,"Fips",0);
        string path=Path.Combine(root,"Solo",store.Active.Id,"campaign.home");
        Assert.Null(Preview());
        Assert.False(File.Exists(path));
        Village(store);
        var baseline=File.ReadAllBytes(path);
        Assert.Equal(0,Preview());
        Assert.Equal(baseline,File.ReadAllBytes(path));
        File.WriteAllText(path,"{");
        Assert.Throws<InvalidDataException>(()=>Preview());
        Assert.Equal("{",File.ReadAllText(path));
    }

    [Fact]
    public void VillageRejectsWrongOwnerAndNeverReplacesDamagedOrChangedBytes()
    {
        var store=Open();
        store.Apply(0,"Fips",0);
        var home=Village(store);
        string FileName() => Path.Combine(root,"Solo",store.Active.Id,"campaign.home");
        string first=FileName();
        store.Apply(1,"Fips",0);
        Assert.Throws<InvalidDataException>(home.Save);
        Directory.CreateDirectory(Path.GetDirectoryName(FileName()));
        File.Copy(first,FileName());
        Assert.Throws<InvalidDataException>(()=>Village(store));
        store.Apply(0,"Fips",0);
        File.WriteAllText(first,"{");
        Assert.Throws<InvalidDataException>(home.Save);
        Assert.Throws<InvalidDataException>(()=>Village(Open()));
        Assert.Equal("{",File.ReadAllText(first));
        File.Delete(first);
        Assert.Throws<FileNotFoundException>(home.Save);
        Assert.False(File.Exists(first));
    }

    [Fact]
    public void EqualNamesHaveSeparatePicturesAndGamesAfterRestart()
    {
        var store=Open();
        Assert.Null(store.Active);
        store.Apply(0,"Fips",0);
        var a=store.Save(party,game.Capture(),new byte[]{1,2});
        store.Apply(1,"Fips",2);
        Assert.Empty(store.List());
        Assert.Throws<InvalidDataException>(()=>store.Load(a));
        Assert.Throws<InvalidDataException>(()=>store.Picture(a));
        var b=store.Save(party,game.Capture(),new byte[]{3});
        Assert.NotEqual(a.Owner,b.Owner);
        store=Open();
        Assert.Equal(2,store.Active.Figure);
        Assert.Equal(new byte[]{3},store.Picture(Assert.Single(store.List())));
        store.Apply(0,"Fips",1);
        store=Open();
        Assert.Equal(a.Owner,store.Active.Id);
        Assert.Equal(1,store.Active.Figure);
        Assert.Equal(2,store.Profiles[1].Figure);
        Assert.Equal(new byte[]{1,2},store.Picture(Assert.Single(store.List())));
        Assert.False(File.Exists(Path.Combine(root,"LanProfile.key")));
    }

    [Fact]
    public void FailedApplyNeverPublishesDraft()
    {
        var store=Open();
        store.Apply(0,"Knolle",1);
        Assert.Throws<InvalidDataException>(()=>store.Apply(0,"  ",2));
        Assert.Throws<InvalidDataException>(()=>store.Apply(1,"../invalid",1));
        Assert.Throws<InvalidDataException>(()=>store.Apply(1,"Name",3));
        Assert.Equal(1,store.Active.Figure);
        Assert.Single(Open().Profiles);
        File.WriteAllText(Path.Combine(root,"Solo","profiles.txt"),"broken");
        Assert.Throws<InvalidDataException>(()=>Open());
    }

    [Fact]
    public void RecheckAfterSelectionAndRecoverOnlyRequestedBackup()
    {
        var store=Open();
        store.Apply(0,"Fips",0);
        var first=store.Save(party,game.Capture(),new byte[]{2});
        game.Paused=false;
        game.Advance(SimulationTime.StepDuration);
        var latest=store.Save(party,game.Capture(),new byte[]{3});
        Assert.Equal(1,store.Load(latest).Step);
        File.WriteAllText(FileIn(latest,"game.json"),"{");
        Assert.Throws<InvalidDataException>(()=>store.Load(latest));
        var entries=Open().List();
        Assert.True(entries[0].Broken);
        Assert.False(entries[1].Broken);
        Assert.Equal(0,store.Load(entries[1]).Step);
        File.Delete(FileIn(first,"preview.jpg"));
        Assert.Throws<FileNotFoundException>(()=>store.Picture(first));
        Assert.False(store.List()[1].Broken);
        Assert.Equal(1,game.Step);
    }

    [Fact]
    public void MovedDirectoryCannotImpersonateAnotherProfile()
    {
        var store=Open();
        store.Apply(0,"Fips",0);
        var a=store.Save(party,game.Capture(),new byte[]{4});
        store.Apply(1,"Fips",1);
        Directory.Move(Path.Combine(root,"Solo",a.Owner),Path.Combine(root,"Solo",store.Active.Id));
        var moved=Assert.Single(store.List());
        Assert.True(moved.Broken);
        Assert.Throws<InvalidDataException>(()=>store.Picture(moved));
    }

    [Fact]
    public void GroundAndGameAreOneSaveAndCannotFallBackToLegacyOnDamage()
    {
        var store=Open();
        store.Apply(0,"Fips",0);
        var old=store.Save(party,game.Capture(),new byte[]{1});
        var record=new byte[]{1,2,3};
        var entry=store.Save(party,game.Capture(),new byte[]{4},record);
        store=Open();
        store.Load(old,out var legacy);
        Assert.Null(legacy);
        store.Load(entry,out var actual);
        Assert.Equal(record,actual);
        Assert.Equal(new byte[]{4},store.Picture(entry));
        string path=FileIn(entry,"ground.bin");
        File.WriteAllBytes(path,new byte[]{1,2});
        Assert.Throws<InvalidDataException>(()=>store.Load(entry));
        File.Delete(path);
        Assert.True(store.List().First().Broken);
        var sums=FileIn(entry,"checksums");
        File.WriteAllLines(sums,File.ReadAllLines(sums).Take(2));
        Assert.Throws<InvalidDataException>(()=>store.Load(entry));
        Assert.Equal(0,store.Load(old).Step);
    }

    [Fact]
    public void ConstructionContinuesWithoutDuplicateCharge()
    {
        var store=Open();
        store.Apply(0,"Fips",0);
        game.Schedule(new PlanCommand { Step=1,Order=1,Author="Spieler",Settlement="Dorf",
            Work=WorkCommand.Build(1,WorkKind.Wall,LastGap.Gap) });
        game.Paused=false;
        game.Advance(TimeSpan.FromSeconds(1));
        var saved=store.Save(party,game.Capture(),new byte[]{1});
        var resumed=Open().Load(saved);
        game.Advance(TimeSpan.FromSeconds(10));
        resumed.Advance(TimeSpan.FromSeconds(10));
        Assert.Single(resumed.Construction.Capture().Sections);
        Assert.Equal(JsonSerializer.Serialize(game.Capture(),json),JsonSerializer.Serialize(resumed.Capture(),json));
        Assert.Throws<InvalidDataException>(()=>store.Save(party,HomeVillage.Create().Capture(),new byte[]{1}));
        Assert.Single(store.List());
    }
}
