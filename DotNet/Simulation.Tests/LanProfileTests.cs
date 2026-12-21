using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Grimbel.Map;
using Grimbel.Simulation;
using Xunit;

namespace Grimbel.Tests;

public sealed partial class LanRoomTests
{
    [Fact]
    public void ProfileProofRequiresTheSameKeyAndFreshChallenge()
    {
        using var files = new ProfileFiles();
        var profile = new LanProfile(files.Key("guest"));
        var reopened = new LanProfile(files.Key("guest"));
        var foreign = new LanProfile();
        var challenge = LanProfile.Nonce();
        string proof = reopened.Sign(challenge,"room");
        Assert.Equal(profile.Id,LanProfile.Verify(profile.PublicKey,challenge,"room",proof));
        Assert.Throws<InvalidDataException>(()=>LanProfile.Verify(foreign.PublicKey,challenge,"room",proof));
        Assert.Throws<InvalidDataException>(()=>LanProfile.Verify(profile.PublicKey,LanProfile.Nonce(),"room",proof));
        Assert.Throws<InvalidDataException>(()=>LanProfile.Verify(profile.PublicKey,challenge,"other",proof));
        File.WriteAllText(files.Key("guest"),"broken");
        using var room = files.Room("guest");
        room.Open();
        Assert.Equal("profile.unavailable",room.ErrorKey);
        Assert.Equal("broken",File.ReadAllText(files.Key("guest")));
    }

    sealed class ProfileFiles : IDisposable
    {
        readonly string root = Directory.CreateTempSubdirectory("gtd-profiles-").FullName;
        public string Key(string name) => Path.Combine(root,name+".key");
        public LanRoom Room(string name) => new("profile-test",profilePath:Key(name));
        static readonly JsonSerializerOptions Json = new() { IncludeFields=true };
        public LanArchive Archive(LanRoom room) => new(Path.Combine(root,"Lan"),"1",room,
            s=>JsonSerializer.Serialize(s,Json),s=>JsonSerializer.Deserialize<LanSave>(s,Json));
        public void Dispose() => Directory.Delete(root,true);
    }

    void Play(LanRoom host,LanRoom guest)
    {
        host.SetAlias("Robin");
        Connect(host,guest);
        guest.Toggle(guest.Revision);
        Until(()=>host.CanStart,host,guest);
        host.Start();
        Until(()=>guest.Online,host,guest);
    }

    [Fact]
    public void ProfileChangeIsExplicitAndAppliesToAllEarlierSavesOfOnlyThatParty()
    {
        using var files = new ProfileFiles();
        string party,original,latest;
        byte[] intact;
        using (var host = files.Room("host"))
        using (var guest = files.Room("guest"))
        {
            guest.SetAlias("Robin");
            Play(host,guest);
            Assert.Equal(host.GuestName,host.HostName);
            original = guest.LocalProfile;
            var archive = files.Archive(host);
            var snap = GameSimulation.CreateMission(758,new Materials(6,2),host.Options.Rules()).Capture();
            archive.Save(snap,0,-1,SaveReason.Manual,"Old");
            intact = File.ReadAllBytes(Assert.Single(archive.Choices(out _)).Path);
            archive.Save(snap,0,-1,SaveReason.Exit);
            party = archive.Party;
            archive.NewParty();
            archive.Save(snap,0,-1,SaveReason.Manual,"Other");
            Assert.True(archive.CanOrder(CoopSeat.Guest));
            guest.Disconnect();
            Until(()=>!host.Online,host);
            Assert.Equal(original,host.GuestProfile);
            Assert.False(archive.CanOrder(CoopSeat.Guest));
            Assert.Throws<InvalidDataException>(()=>archive.Load(archive.Choices(out _)[0],out _,true));
        }
        using (var host = files.Room("host"))
        using (var guest = files.Room("guest"))
        {
            guest.SetAlias("Renamed");
            Play(host,guest);
            var archive = files.Archive(host);
            var old = archive.Choices(out _).Single(e=>e.Name=="Old");
            Assert.False(old.NeedsConfirmation);
            Assert.Equal("Renamed",archive.Load(old,out _).Seats[1].Name);
        }
        using (var host = files.Room("host"))
        using (var guest = files.Room("new-device"))
        {
            guest.SetAlias("Robin");
            Play(host,guest);
            latest = guest.LocalProfile;
            Assert.NotEqual(original,latest);
            var archive = files.Archive(host);
            string current = archive.Party;
            var old = archive.Choices(out _).Single(e=>e.Name=="Old");
            Assert.True(old.NeedsConfirmation);
            Assert.Throws<InvalidDataException>(()=>archive.Load(old,out _));
            Assert.Equal(current,archive.Party);
            Assert.True(archive.Choices(out _).Single(e=>e.Name=="Old").NeedsConfirmation);
            var saved = archive.Load(old,out _,true);
            Assert.Equal(original,saved.Seats[1].Owner);
            Assert.Equal(latest,saved.Seats[1].Manager);
            Assert.Throws<InvalidDataException>(()=>archive.Load(old,out _,true));
            archive.Save(saved.Snapshot,0,-1,SaveReason.Manual,"New");
        }
        using (var host = files.Room("host"))
        using (var guest = files.Room("new-device"))
        {
            Play(host,guest);
            var archive = files.Archive(host);
            var choices = archive.Choices(out _);
            Assert.True(choices.Single(e=>e.Name=="Other").NeedsConfirmation);
            Assert.Equal(3,choices.Count(e=>e.Party==party));
            foreach (var e in choices.Where(e=>e.Party==party))
            {
                Assert.False(e.NeedsConfirmation);
                var seat = archive.Load(e,out _).Seats.Single(s=>s.Role==CoopSeat.Guest);
                Assert.Equal(original,seat.Owner);
                Assert.Equal(latest,seat.Manager);
                Assert.Equal(LanRights.Orders,seat.Rights);
                Assert.True(seat.Connected);
                Assert.Equal(host.Lineup.Guest,seat.Team);
                Assert.Equal(0,seat.Village);
            }
            Assert.Equal(intact,File.ReadAllBytes(choices.Single(e=>e.Name=="Old").Path));
        }
        using (var host = files.Room("host"))
        using (var guest = files.Room("guest"))
        {
            Play(host,guest);
            var archive = files.Archive(host);
            var old = archive.Choices(out _).Single(e=>e.Name=="Old");
            Assert.Throws<InvalidDataException>(()=>archive.Load(old,out _));
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(old.Path),"guest.binding"),"truncated");
            Assert.Throws<InvalidDataException>(()=>archive.Load(old,out _,true));
            Assert.Single(archive.Choices(out int skipped));
            Assert.Equal(3,skipped);
        }
        using (var host = files.Room("another-host"))
        using (var guest = files.Room("guest"))
        {
            Play(host,guest);
            Assert.Empty(files.Archive(host).Choices(out _));
        }
    }

    [Fact]
    public void SameProfileCannotOccupyBothSeatsOrReplaceAnActiveConnection()
    {
        using var files = new ProfileFiles();
        using var host = files.Room("host");
        using var duplicate = files.Room("host");
        host.Open();
        duplicate.Search(now);
        duplicate.Join(Local,now);
        Until(()=>duplicate.ErrorKey==LanRoom.Full,host,duplicate);
        Until(()=>host.GuestName==null,host);
        host.Menu();
        using var guest = files.Room("guest");
        Play(host,guest);
        using var second = files.Room("guest");
        second.Search(now);
        second.Join(Local,now);
        Until(()=>second.ErrorKey==LanRoom.Full,host,guest,second);
        Assert.True(host.Online && guest.Online);
        Assert.Equal(guest.LocalProfile,host.GuestProfile);
    }

    sealed class LanAddressFactAttribute : FactAttribute
    {
        public LanAddressFactAttribute()
        {
            using var discovery = new LanDiscovery(false);
            if (!System.Net.IPAddress.TryParse(discovery.Address.Split(' ')[0],out _))
                Skip = "No second IPv4 interface";
        }
    }

    [LanAddressFact]
    public void ReconnectFromAnotherLocalAddressKeepsTheVerifiedSeat()
    {
        using var host = new LanRoom("profile-test");
        using var guest = new LanRoom("profile-test");
        Play(host,guest);
        string previous = host.GuestProfile;
        var address = host.Discovery.Address.Split(' ')[0];
        guest.Disconnect();
        Until(()=>host.Page==LanPage.Lost,host);
        guest.Join(address,now);
        Until(()=>host.Online && guest.Online,host,guest);
        Assert.NotEqual(Local,guest.Address);
        Assert.Equal(previous,host.GuestProfile);
    }

    [Fact]
    public void ReplayingVictoryAfterGuestReplacementKeepsTheOriginalPersonalCredit()
    {
        using var files = new ProfileFiles();
        string credit,original;
        using (var host = files.Room("host"))
        using (var guest = files.Room("guest"))
        {
            Play(host,guest);
            var archive = files.Archive(host);
            var game = GameSimulation.CreateMission(758,new Materials(6,2),host.Options.Rules());
            Assert.Equal(OrderResult.Accepted,CoopOrders.Submit(game,"a",CoopOrders.Host,
                new CoopRequest { Epoch="a", Action=WorkAction.Add, Kind=WorkKind.Wall, Cells=new[]{LastGap.Gap} }));
            archive.Save(game.Capture(),0,-1,SaveReason.Manual,"Plan");
            string directory = Path.GetDirectoryName(archive.Choices(out _).Single().Path);
            credit = Path.Combine(directory,"victory.credit");
            Assert.False(File.Exists(credit));
            Finish(game,archive);
            original = File.ReadAllText(credit);
            Assert.Contains("Guest="+guest.LocalProfile,original);
            Assert.Contains("Host="+host.LocalProfile,original);
        }
        using (var host = files.Room("host"))
        using (var guest = files.Room("replacement"))
        {
            Play(host,guest);
            var archive = files.Archive(host);
            archive.Load(archive.Choices(out _).Single(x=>x.Name=="Plan"),out var game,true);
            Finish(game,archive);
            Assert.Equal(original,File.ReadAllText(credit));
            Assert.DoesNotContain(guest.LocalProfile,original);
        }

        static void Finish(GameSimulation game,LanArchive archive)
        {
            game.Paused = false;
            game.Advance(SimulationTime.StepDuration*1200);
            Assert.Equal(MissionPhase.Victory,game.Mission.Phase);
            archive.Save(game.Capture(),0,-1,SaveReason.Wave);
        }
    }
}
