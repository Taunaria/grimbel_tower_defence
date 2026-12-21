using System.IO;
using System.Linq;
using Grimbel.Map;
using Grimbel.Simulation;
using Xunit;

namespace Grimbel.Tests;

public sealed partial class LanRoomTests
{
    [Fact]
    public void ResumeCatalogSeparatesSameTitleAndKeepsLastValidWhenNewestIsBroken()
    {
        using var files = new ProfileFiles();
        using var host = files.Room("host");
        using var guest = files.Room("guest");
        host.Browse(files.Archive(host));
        Assert.Empty(host.Parties);
        Play(host,guest);
        var archive = files.Archive(host);
        var snap = GameSimulation.CreateMission(758,new Materials(6,2)).Capture();
        archive.Save(snap,0,-1,SaveReason.Manual,"Plan");
        archive.Save(snap,1,-1,SaveReason.Exit);
        var previous = archive.Choices(out _);
        File.WriteAllText(previous[0].Path,"broken");
        archive.NewParty();
        archive.Save(snap,0,-1,SaveReason.Manual,"Plan");
        host.Browse(files.Archive(host));
        Assert.Equal(2,host.Parties.Length);
        var group = host.Parties.Single(g=>g.Length==2);
        Assert.Equal(previous[1].Id,group[0].Id);
        Assert.Equal("resume.invalid",group[1].ErrorKey);
        host.Resume(group[1]);
        Assert.Equal(LanPage.Saves,host.Page);
        File.WriteAllText(group[0].Path,"changed");
        host.Resume(group[0]);
        Assert.Equal("resume.changed",host.ErrorKey);
        Assert.Null(host.Discovery);
        Assert.Null(host.Restored);
    }

    [Fact]
    public void ResumeRejectsIncompatibleVersionOrAbsentMapAndRestoresBotWithoutGuest()
    {
        using var s = new Storage();
        var archive = s.Archive();
        archive.Save(s.Game.Capture(),0,-1,SaveReason.Manual,"Stand");
        s.Room.Browse(s.Archive("2"));
        Assert.Equal("resume.version",s.Room.Parties.Single().Single().ErrorKey);
        using var missing = new LanRoom("test",installedMap:"");
        missing.Browse(new LanArchive(Path.Combine(s.Root,"Lan"),"1",missing,null,
            json=>System.Text.Json.JsonSerializer.Deserialize<LanSave>(json,
                new System.Text.Json.JsonSerializerOptions { IncludeFields=true })));
        Assert.Equal("resume.map",missing.Parties.Single().Single().ErrorKey);
        s.Room.Browse(s.Archive());
        s.Room.Resume(s.Room.Parties.Single().Single());
        Assert.True(s.Room.CanStart);
        Assert.Equal(PartnerStrength.Strong,s.Room.Lineup.Partner.Strength);
        s.Room.Start();
        Assert.Equal(archive.Party,s.Room.ResumeArchive.Party);
        Assert.Equal(s.Game.Step,s.Room.Restored.Step);
    }

    [Fact]
    public void ResumeNeverSwitchesToAnotherSaveIfTheSlotChangesInTheLobby()
    {
        using var s = new Storage();
        var archive = s.Archive();
        archive.Save(s.Game.Capture(),0,-1,SaveReason.Manual,"Plan");
        archive.Save(s.Game.Capture(),1,-1,SaveReason.Exit);
        s.Room.Browse(s.Archive());
        var group = s.Room.Parties.Single();
        s.Room.Resume(group[0]);
        Assert.True(s.Room.CanStart);
        File.Copy(group[1].Path,group[0].Path,true);
        s.Room.Start();
        Assert.Equal(LanPage.Saves,s.Room.Page);
        Assert.Equal("resume.changed",s.Room.ErrorKey);
        Assert.False(s.Room.Started);
        Assert.Null(s.Room.Restored);
    }

    [Fact]
    public void ResumeKeepsMixedReservationAndRequiresNewProofAndReadiness()
    {
        using var files = new ProfileFiles();
        using var host = files.Room("host");
        using var guest = files.Room("guest");
        using var stranger = files.Room("other");
        guest.SetAlias("Robin");
        stranger.SetAlias("Robin");
        Connect(host,guest);
        var team = new LanLineup(LanTeam.Red,LanTeam.Red,LanTeam.Red);
        var layout = team.WithAssignment(team.Assignment.Move(CoopSeat.Guest,true));
        Assert.True(host.ConfirmTeams(layout,host.Revision,now));
        var rules = new LanOptions(180);
        Assert.True(host.Confirm(rules,host.Revision,now));
        Until(()=>guest.Revision==host.Revision,host,guest);
        guest.Toggle(guest.Revision);
        Until(()=>host.CanStart,host,guest);
        host.Start();
        var archive = files.Archive(host);
        var snap = GameSimulation.CreateMission(758,new Materials(6,2),rules.Rules(),true,layout.Allies).Capture();
        archive.Save(snap,7,3,SaveReason.Manual,"Plan");
        guest.Menu();
        host.Browse(files.Archive(host));
        var entry = host.Parties.Single().Single();
        var bytes = File.ReadAllBytes(entry.Path);
        host.Resume(entry);
        Assert.Equal(layout,host.Lineup);
        Assert.Equal(rules,host.Options);
        Assert.False(host.Draw(rules,host.Revision,now));
        Assert.False(host.Confirm(LanOptions.Default,host.Revision,now));
        Assert.False(host.ConfirmTeams(team,host.Revision,now));
        host.Start();
        Assert.False(host.Started);
        Assert.False(host.GuestPresent);
        stranger.Search(now);
        stranger.Join(Local,now);
        Until(()=>stranger.Page==LanPage.Lost,host,stranger);
        Assert.Equal("resume.denied",stranger.ErrorKey);
        Assert.False(host.GuestPresent);
        Assert.False(host.CanStart);
        Until(()=>host.Revision>1,host);
        for (int i=0;i<2;i++)
        {
            guest.Menu();
            guest.SetAlias("Kim");
            guest.Search(now);
            guest.Join(Local,now);
            Until(()=>guest.Page==LanPage.Lobby,host,guest);
            Assert.True(host.GuestPresent);
            Assert.Equal(layout,guest.Lineup);
            Assert.Equal(entry.Wave,guest.ResumeWave);
            Assert.False(host.CanStart);
            guest.Toggle(guest.Revision);
            Until(()=>host.CanStart,host,guest);
            Assert.Null(host.Restored);
            if (i==0)
            {
                guest.Menu();
                Until(()=>!host.GuestPresent,host);
                Assert.False(host.CanStart);
                Assert.Equal(layout,host.Lineup);
            }
        }
        host.Start();
        Until(()=>guest.Online,host,guest);
        Assert.Equal(entry.Party,host.ResumeArchive.Party);
        Assert.Equal(7,host.Saved.Walking);
        Assert.True(host.ResumeArchive.CanOrder(CoopSeat.Guest));
        Assert.Equal(bytes,File.ReadAllBytes(entry.Path));
    }
}
