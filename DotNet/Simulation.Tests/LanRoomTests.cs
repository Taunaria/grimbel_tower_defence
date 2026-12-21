using System;
using System.Net;
using System.Threading;
using Grimbel.Map;
using Grimbel.Simulation;
using Xunit;
using static Grimbel.Map.LanTeam;

namespace Grimbel.Tests;

public sealed partial class LanRoomTests
{
    private const string Local = "127.0.0.1";
    private double now;

    private void Until(Func<bool> done, params LanRoom[] peers)
    {
        for (int i = 0; i < 2000 && !done(); i++)
        {
            now += .005;
            foreach (var peer in peers) peer.Tick(now);
            Thread.Sleep(1);
        }
        Assert.True(done(), string.Join(", ", Array.ConvertAll(peers, p => p.Page + " " + p.Error)));
    }

    private void Connect(LanRoom host, LanRoom guest)
    {
        host.Open();
        Assert.Equal(LanPage.Lobby, host.Page);
        guest.Search(now);
        guest.Join(Local, now);
        Until(() => guest.Page == LanPage.Lobby, host, guest);
    }

    [Theory]
    [InlineData((int)Blue)]
    [InlineData((int)Red)]
    public void MixedManagementChecksMembershipAndReadinessOnBothTeams(int teamId)
    {
        var team = (LanTeam)teamId;
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        Connect(host, guest);
        var trio = new LanLineup(team, team, team, new CoopPartner(PartnerStrength.Strong, PartnerStyle.Build));
        var proposed = trio.WithAssignment(trio.Assignment);
        Assert.Equal(CoopSeat.Partner, proposed.Allies);
        Assert.True(host.ConfirmTeams(proposed, host.Revision, now));
        Until(() => guest.Lineup.Equals(proposed), host, guest);
        int seen = guest.Revision;
        Assert.False(host.CanStart);
        guest.Toggle(seen);
        Until(() => guest.Ready && host.CanStart, host, guest);
        var moved = proposed.WithAssignment(proposed.Assignment.Move(CoopSeat.Guest, true));
        Assert.False(guest.ConfirmTeams(moved, seen, now));
        Assert.True(host.ConfirmTeams(proposed.WithAssignment(proposed.Assignment), seen, now));
        Assert.Equal(seen, host.Revision);
        Assert.True(host.CanStart);
        Assert.True(host.ConfirmTeams(moved, seen, now));
        Assert.False(host.CanStart);
        Until(() => guest.Lineup.Equals(moved), host, guest);
        Assert.False(guest.Ready);
        Assert.Equal(CoopSeat.Guest | CoopSeat.Partner, guest.Lineup.Allies);
        guest.Disconnect();
        Until(() => host.GuestName == null, host);
        Assert.Null(host.TeamConflict(host.Lineup));
        Assert.False(host.ConfirmTeams(proposed, seen + 1, now));
        guest.Reconnect(now);
        Until(() => guest.Page == LanPage.Lobby, host, guest);
        Assert.Equal(moved, guest.Lineup);
        Assert.False(host.CanStart);
        guest.Toggle(guest.Revision);
        Until(() => host.CanStart, host, guest);
        host.Start();
        Until(() => guest.Online, host, guest);
        guest.Disconnect();
        Until(() => host.Page == LanPage.Lost, host);
        Assert.False(host.Online);
        guest.Reconnect(now);
        Until(() => host.Online && guest.Online, host, guest);
        Assert.Equal(moved, host.Lineup);
        Assert.Equal(moved, guest.Lineup);
    }

    [Fact]
    public void AssignmentRejectsMissingDuplicateForeignAndEmptyBeforeCommit()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        Connect(host, guest);
        var trio = new LanLineup(Blue, Blue, Blue);
        var all = trio.Members;
        int seen = host.Revision;
        foreach (var invalid in new[] {
            new VillageAssignment(0, all), new VillageAssignment(all, 0),
            new VillageAssignment(CoopSeat.Host, CoopSeat.Guest),
            new VillageAssignment(all, CoopSeat.Guest),
            new VillageAssignment(CoopSeat.Host, (CoopSeat)14) })
        {
            Assert.NotNull(invalid.Conflict(all));
            Assert.False(host.ConfirmTeams(trio.WithAssignment(invalid), seen, now));
        }
        var foreign = new LanLineup(Blue, Red, Blue).WithAssignment(trio.Assignment);
        Assert.Contains("Mitglieder", foreign.VillageConflict(Blue, 2));
        Assert.False(host.ConfirmTeams(foreign, seen, now));
        Assert.Contains("Dorfplätze", trio.WithAssignment(trio.Assignment).VillageConflict(Blue, 1));
        Assert.Equal(seen, host.Revision);
        Assert.True(host.ConfirmTeams(host.Lineup.WithAssignment(host.Lineup.Assignment), seen, now));
        Assert.Equal(VillageMode.Separate, host.Lineup.Village(Blue));
        Assert.True(host.ConfirmTeams(host.Lineup.WithAssignment(host.Lineup.Assignment), seen + 1, now));
        Assert.Equal(seen + 1, host.Revision);
    }

    [Fact]
    public void JoiningAfterPartnerKeepsBothSeatsAndExistingVillages()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        host.Open();
        var pair = new LanLineup(Blue, computer: Blue).WithVillage(Blue, VillageMode.Separate);
        Assert.True(host.ConfirmTeams(pair, host.Revision, now));
        guest.Search(now);
        guest.Join(Local, now);
        Until(() => guest.Page == LanPage.Lobby, host, guest);
        Assert.Equal(CoopSeat.Partner, guest.Lineup.Allies);
        Assert.Equal(3, guest.Lineup.Count(Blue));
        Assert.False(host.CanStart);
    }

    [Fact]
    public void EveryTwoVillageSplitSurvivesRosterChangesWithoutMovingTeams()
    {
        var trio = new LanLineup(Blue, Blue, Blue);
        for (int mask = 1; mask < (int)trio.Members; mask++)
        {
            var second = (CoopSeat)mask;
            var split = trio.WithAssignment(new VillageAssignment(trio.Members & ~second, second));
            Assert.Null(LanMap.LastGap.Conflict(split, true));
            Assert.Equal(second, split.Allies);
            foreach (var seat in new[] { CoopSeat.Host, CoopSeat.Guest, CoopSeat.Partner })
            {
                var apart = split.MoveTeam(seat, Red);
                Assert.Equal(1, apart.Count(Red));
                Assert.Equal(2, apart.Count(Blue));
                Assert.NotNull(LanMap.LastGap.Conflict(apart, true));
                Assert.Equal(split, apart.MoveTeam(seat, Blue));
            }
            var noGuest = split.WithRoster(None, Blue, default);
            var noBot = split.WithRoster(Blue, None, default);
            Assert.Null(LanMap.LastGap.Conflict(noGuest, false));
            Assert.Null(LanMap.LastGap.Conflict(noBot, true));
            Assert.Equal(Blue, noGuest.Computer);
            Assert.Equal(Blue, noBot.Guest);
        }
    }

    [Fact]
    public void OldSavesRetainDefaultRolesAndInvalidVillageMasksAreRejected()
    {
        var state = GameSimulation.CreateMission(758, new Materials(6, 2), separate: true).Capture();
        state.Allies = default;
        Assert.Equal(CoopOrders.DefaultAllies, GameSimulation.Restore(state, LastGapMission.Version).Allies);
        foreach (var invalid in new[] { (CoopSeat)7, (CoopSeat)8 })
        {
            state.Allies = invalid;
            Assert.Throws<System.IO.InvalidDataException>(() => GameSimulation.Restore(state, LastGapMission.Version));
        }
        var shared = GameSimulation.CreateMission(758, new Materials(6, 2)).Capture();
        shared.Allies = CoopSeat.Guest;
        Assert.Throws<System.IO.InvalidDataException>(() => GameSimulation.Restore(shared, LastGapMission.Version));
    }

    [Fact]
    public void MixedOrdersKeepAuthorStockAndCommonGoalThroughRestoreAndRestart()
    {
        var stock = new Materials(6, 2);
        foreach (var second in new[] { CoopSeat.Partner, CoopSeat.Guest | CoopSeat.Partner, CoopSeat.Host })
        {
            var game = GameSimulation.CreateMission(758, stock, new MissionRules { BuildSeconds = 180 },
                separate: true, allies: second);
            Assert.Equal(OrderResult.Accepted, CoopOrders.Submit(game, "e", CoopOrders.Guest,
                new CoopRequest { Epoch = "e", Action = WorkAction.Add, Kind = WorkKind.Wall, Cells = new[] { LastGap.Gap } }));
            int village = (second & CoopSeat.Guest) == 0 ? 0 : 1;
            var board = CoopOrders.Project(game.Capture());
            Assert.Equal(stock, board.Stock(1 - village));
            Assert.Equal(default, board.Stock(village));
            var cancel = new CoopRequest { Epoch = "e", Action = WorkAction.Cancel, OrderId = 1 };
            Assert.Equal(OrderResult.NotOwner, CoopOrders.Submit(game, "e", CoopOrders.Partner, cancel));
            game = GameSimulation.Restore(game.Capture(), LastGapMission.Version);
            Assert.Equal(OrderResult.NotOwner, CoopOrders.Submit(game, "e", CoopOrders.Host, cancel));
            Assert.Equal(OrderResult.Accepted, CoopOrders.Submit(game, "e", CoopOrders.Guest, cancel));
            Assert.Equal(stock, CoopOrders.Project(game.Capture()).Stock(village));
            game.Paused = false;
            game.Advance(TimeSpan.FromSeconds(2.9));
            new CoopPartner(PartnerStrength.Strong, PartnerStyle.Defend).Plan(game, "e");
            var snapshot = game.Capture();
            Assert.Equal(second == CoopSeat.Host ? 0 : 1, Assert.Single(snapshot.Pending).Work.Village);
            Assert.Equal(second, GameSimulation.Restore(snapshot, LastGapMission.Version).RestartMission().Allies);
            // One worker per village needs more than the default 45 s for the upgrade.
            game.Advance(TimeSpan.FromSeconds(42.1));
            Assert.False(game.Construction.TowerUpgraded);
            game.Advance(TimeSpan.FromSeconds(75));
            Assert.True(game.Construction.TowerUpgraded);
            Assert.Equal(0, game.Mission.Wave);
            game.Advance(TimeSpan.FromMinutes(2));
            Assert.Equal(MissionPhase.Victory, game.Mission.Phase);
            snapshot.Allies = second == CoopSeat.Host ? CoopSeat.Partner : CoopSeat.Host;
            Assert.Throws<System.IO.InvalidDataException>(() => GameSimulation.Restore(snapshot, LastGapMission.Version));
        }
    }

    [Fact]
    public void VillageLimitsArePerTeamAndCountComputerSeats()
    {
        foreach (var team in new[] { Blue, Red })
        {
            var coop = new LanLineup(team, computer: team);
            Assert.Null(coop.VillageConflict(team, 1));
            var split = coop.WithVillage(team, VillageMode.Separate);
            Assert.Contains("Dorfplätze", split.VillageConflict(team, 1));
            Assert.Null(split.VillageConflict(team, 2));
            Assert.NotNull(coop.WithVillage(team, (VillageMode)9).VillageConflict(team, 2));

            // Exercise the opponent rule without advertising a playable duel map.
            var other = team == Red ? Blue : Red;
            var duel = new LanLineup(team, other, team).WithVillage(team, VillageMode.Separate);
            Assert.Null(duel.Conflict(true, 2, true));
            Assert.Null(duel.VillageConflict(other, 1));
            Assert.NotNull(duel.VillageConflict(team, 1));
            Assert.Null(duel.VillageConflict(team, 2));
            Assert.Equal(VillageMode.Shared, duel.Village(other));
        }
    }

    [Fact]
    public void VillageSelectionSurvivesRejoinAndOnlyChangesResetReadiness()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        Connect(host, guest);
        var shared = host.Lineup;
        Assert.Equal(host.Options.Recommended, shared.Village(Blue));
        var split = shared.WithVillage(Blue, VillageMode.Separate);
        int seen = guest.Revision;
        guest.Toggle(seen);
        Until(() => guest.Ready && host.CanStart, host, guest);
        Assert.False(guest.ConfirmTeams(split, seen, now));
        Assert.False(host.ConfirmTeams(shared.WithVillage(Red, VillageMode.Separate), seen, now));
        Assert.True(host.ConfirmTeams(shared, seen, now));
        Assert.True(host.CanStart);
        Assert.True(host.ConfirmTeams(split, seen, now));
        Assert.False(host.CanStart);
        Assert.False(host.ConfirmTeams(shared, seen, now));
        Until(() => guest.Revision == seen + 1, host, guest);
        Assert.Equal(split, guest.Lineup);
        Assert.False(guest.Ready);
        guest.Disconnect();
        Until(() => host.GuestName == null, host);
        guest.Reconnect(now);
        Until(() => guest.Page == LanPage.Lobby, host, guest);
        Assert.Equal(split, guest.Lineup);
        Assert.True(host.ConfirmTeams(shared, guest.Revision, now));
        Until(() => !guest.Lineup.Separate, host, guest);
        Assert.Equal(shared, guest.Lineup);
    }

    [Theory]
    [InlineData(CoopOrders.Guest)]
    [InlineData(CoopOrders.Partner)]
    public void SeparateVillagesReserveRefundAndWorkIndependently(string ally)
    {
        var stock = new Materials(6, 2);
        var game = GameSimulation.CreateMission(758, stock, separate: true);
        OrderResult Build(string author, WorkKind kind, int cell) =>
            CoopOrders.Submit(game, "e", author, new CoopRequest
            {
                Epoch = "e", Action = WorkAction.Add, Kind = kind, Cells = new[] { cell }
            });
        Assert.Equal(OrderResult.Accepted, Build(ally, WorkKind.Wall, LastGap.Gap));
        Assert.Equal(OrderResult.Occupied, Build(CoopOrders.Host, WorkKind.Wall, LastGap.Gap));
        Assert.Equal(OrderResult.Insufficient, Build(ally, WorkKind.TowerUpgrade, LastGap.Tower));
        var board = CoopOrders.Project(game.Capture());
        Assert.Equal(stock, board.Free);
        Assert.Equal(default, board.AllyFree);
        Assert.Equal(OrderResult.Accepted, Build(CoopOrders.Host, WorkKind.TowerUpgrade, LastGap.Tower));
        game = GameSimulation.Restore(game.Capture(), LastGapMission.Version);
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration);
        board = game.Construction.Capture();
        Assert.Equal(1, board.Workers[0].Section);
        Assert.Equal(0, board.Workers[1].Section);
        Assert.Equal(default, board.Free);
        Assert.Equal(default, board.AllyFree);
        Assert.Equal(2, game.Capture().Plans.Length);
        var cancel = new CoopRequest { Epoch = "e", Action = WorkAction.Cancel, OrderId = 1 };
        Assert.Equal(OrderResult.NotOwner, CoopOrders.Submit(game, "e", CoopOrders.Host, cancel));
        Assert.Equal(OrderResult.Accepted, CoopOrders.Submit(game, "e", ally, cancel));
        game.Advance(SimulationTime.StepDuration);
        var saved = game.Capture();
        Assert.Equal(stock, saved.Construction.AllyFree);
        Assert.Equal(default, saved.Construction.Free);
        Assert.Equal(-1, saved.Construction.Workers[1].Section);
        Assert.True(GameSimulation.Restore(saved, LastGapMission.Version).RestartMission().Construction.Separate);
        saved.Construction.Free = stock;
        saved.Construction.AllyFree = default;
        Assert.Throws<System.IO.InvalidDataException>(() => GameSimulation.Restore(saved, LastGapMission.Version));
    }

    [Fact]
    public void ConfirmedPartnerStartsWithoutGuestAndCannotBeReplacedDuringPlay()
    {
        using var room = new LanRoom("a");
        room.Open();
        var defaults = new LanLineup(Blue, computer: Blue);
        Assert.Equal(PartnerStrength.Normal, defaults.Partner.Strength);
        Assert.Equal(PartnerStyle.Balanced, defaults.Partner.Style);
        Assert.False(room.ConfirmTeams(new LanLineup(Blue, computer: Blue,
            partner: new CoopPartner((PartnerStrength)99, PartnerStyle.Build)), room.Revision, now));
        Assert.False(room.ConfirmTeams(new LanLineup(Blue, computer: Red), room.Revision, now));
        Assert.True(room.ConfirmTeams(defaults, room.Revision, now));
        int revision = room.Revision;
        var edited = new LanLineup(Blue, computer: Blue,
            partner: new CoopPartner(PartnerStrength.Strong, PartnerStyle.Defend));
        Assert.True(room.ConfirmTeams(edited, revision, now));
        Assert.False(room.ConfirmTeams(defaults, revision, now));
        Assert.True(room.CanStart);
        room.Start();
        room.Tick(now + 20);
        Assert.True(room.Online);
        Assert.Null(room.GuestName);
        Assert.Equal(edited, room.Lineup);
        Assert.False(room.ConfirmTeams(new LanLineup(Blue), room.Revision, now));
        room.Menu();
        Assert.False(room.WithPartner || room.Online);
    }

    [Theory]
    [InlineData(PartnerStrength.Easy, 150)]
    [InlineData(PartnerStrength.Normal, 70)]
    [InlineData(PartnerStrength.Strong, 30)]
    public void PartnerPlansOnTheSimulationClock(PartnerStrength strength, int step)
    {
        foreach (var (style, kind) in new[] {
            (PartnerStyle.Build, WorkKind.Wall), (PartnerStyle.Balanced, WorkKind.Trench),
            (PartnerStyle.Defend, WorkKind.TowerUpgrade) })
        {
            var partner = new CoopPartner(strength, style);
            var game = GameSimulation.CreateMission(758, new Materials(6, 2));
            game.Paused = false;
            for (int i = 0; i < step; i++)
            {
                partner.Plan(game, "epoch");
                game.Advance(SimulationTime.StepDuration);
            }
            var restored = GameSimulation.Restore(game.Capture(), LastGapMission.Version);
            var command = Assert.Single(restored.Mission.Capture().Commands);
            Assert.Equal(step, command.Step);
            Assert.Equal(CoopOrders.Partner, command.Author);
            Assert.Equal(kind, command.Work.Kind);
            Assert.Equal(kind == WorkKind.Trench ? new Materials(6, 2) : default, restored.Construction.Capture().Free);
        }
    }

    [Fact]
    public void PartnerRespectsHumanReservationsAndNeverTakesOverOrders()
    {
        var game = GameSimulation.CreateMission(758, new Materials(6, 2));
        game.Paused = false;
        game.Advance(TimeSpan.FromSeconds(2.9));
        Assert.Equal(OrderResult.Accepted, CoopOrders.Submit(game, "e", CoopOrders.Host, new CoopRequest
        {
            Epoch = "e", Action = WorkAction.Add, Kind = WorkKind.Wall, Cells = new[] { LastGap.Gap }
        }));
        var partner = new CoopPartner(PartnerStrength.Strong, PartnerStyle.Build);
        partner.Plan(game, "e");
        var state = game.Capture();
        Assert.Equal(2, state.Pending.Length);
        Assert.Equal(CoopOrders.Host, CoopOrders.Owner(state, 1));
        Assert.Equal(CoopOrders.Partner, CoopOrders.Owner(state, 2));
        Assert.Equal(WorkKind.Trench, state.Pending[1].Work.Kind);
        Assert.Equal(default, CoopOrders.Project(state).Free);
        Assert.Equal(OrderResult.NotOwner, CoopOrders.Submit(game, "e", CoopOrders.Partner,
            new CoopRequest { Epoch = "e", Action = WorkAction.Cancel, OrderId = 1 }));
    }

    [Fact]
    public void TwoHumansFaceMissionAttackersWithoutAnExtraPlayer()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        Connect(host, guest);
        Assert.False(host.ConfirmTeams(new LanLineup(Blue, Blue, Red), host.Revision, now));
        guest.Toggle(guest.Revision);
        Until(() => host.CanStart, host, guest);
        host.Start();
        Until(() => guest.Online, host, guest);
        Assert.False(host.WithPartner);
        var game = GameSimulation.CreateMission(758, new Materials(6, 2), host.Options.Rules());
        game.Paused = false;
        game.Advance(TimeSpan.FromSeconds(host.Options.BuildSeconds));
        Assert.Equal(MissionPhase.Attack, game.Mission.Phase);
        Assert.Single(game.Mission.Capture().Attackers);
        Assert.Empty(game.Mission.Capture().Commands);
    }

    [Fact]
    public void TeamRulesDistinguishCoopFromOpposingTeamsAndCapacity()
    {
        var together = new LanLineup(Blue, Blue);
        Assert.Null(together.Conflict(true, 2, false));
        Assert.Contains("Gegenseite", together.Conflict(true, 2, true));
        Assert.Contains("voll", together.Conflict(true, 1, false));
        var apart = new LanLineup(Blue, Red);
        Assert.Null(apart.Conflict(true, 1, true));
        Assert.Contains("Koop", apart.Conflict(true, 2, false));
        Assert.NotNull(new LanLineup(None).Conflict(false, 2, false));
        Assert.NotNull(new LanLineup(Blue, (LanTeam)99).Conflict(true, 2, false));
    }

    [Fact]
    public void HostAppliesOneTeamRevisionAndRejectsRacingEditsAndStaleReady()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        host.SetAlias("Gleicher Name");
        guest.SetAlias("Gleicher Name");
        Connect(host, guest);
        var blue = new LanLineup(Blue, Blue);
        var red = new LanLineup(Red, Red);
        int seen = guest.Revision;
        guest.Toggle(seen);
        Until(() => guest.Ready && host.CanStart, host, guest);
        Assert.False(guest.ConfirmTeams(red, seen, now));
        Assert.False(host.ConfirmTeams(new LanLineup(Red), seen, now));
        Assert.False(host.ConfirmTeams(new LanLineup(Red, Blue), seen, now));
        Assert.False(host.ConfirmTeams(new LanLineup(Blue, Blue, Blue).WithVillage(Blue, VillageMode.Separate), seen, now));
        Assert.True(host.ConfirmTeams(blue, seen, now));
        Assert.Equal(seen, host.Revision);
        Assert.True(host.CanStart);
        Assert.True(host.ConfirmTeams(red, seen, now));
        Assert.False(host.ConfirmTeams(blue, seen, now));
        Assert.False(host.CanStart);
        Until(() => guest.Revision == seen + 1, host, guest);
        Assert.False(guest.Ready);
        Assert.Equal(red, guest.Lineup);
        Assert.Equal(guest.Lineup, host.Lineup);
        Assert.Equal(LanOptions.Default, guest.Options);
        guest.Toggle(guest.Revision);
        guest.Tick(now += .005);
        Assert.True(host.ConfirmTeams(blue, host.Revision, now));
        Until(() => guest.Revision == seen + 2, host, guest);
        Assert.Equal(blue, guest.Lineup);
        Assert.False(guest.Ready || host.CanStart);
        guest.Toggle(guest.Revision);
        Until(() => host.CanStart, host, guest);
        host.Start();
        Until(() => guest.Online, host, guest);
        Assert.False(host.ConfirmTeams(red, host.Revision, now));
    }

    [Fact]
    public void ComputerReservationAndJoinCannotClaimTheSameSeat()
    {
        var maps = new[] { new LanMap(LanOptions.LastGapId, LanOptions.MapName, seats: 2) };
        using var host = new LanRoom("a", () => LanOptions.Default.Encode(), catalog: maps);
        using var guest = new LanRoom("a", catalog: maps);
        host.Open();
        var reserved = new LanLineup(Red, computer: Red);
        Assert.True(host.ConfirmTeams(reserved, host.Revision, now));
        guest.Search(now);
        guest.Join(Local, now);
        Until(() => guest.ErrorKey == LanRoom.Full, host, guest);
        Assert.True(host.CanStart);
        Assert.Equal(reserved, host.Lineup);
        Assert.Null(host.GuestName);
        host.Tick(now += 1);
        Assert.True(host.ConfirmTeams(new LanLineup(Red), host.Revision, now));
        Assert.False(host.CanStart);
        int available = host.Revision;
        guest.Reconnect(now);
        Until(() => guest.Page == LanPage.Lobby, host, guest);
        Assert.False(host.ConfirmTeams(reserved, available, now));
        Assert.Equal(new LanLineup(Red, Red), guest.Lineup);
        int prior = guest.Revision;
        guest.Toggle(prior);
        Until(() => host.CanStart, host, guest);
        guest.Disconnect();
        Until(() => host.GuestName == null, host);
        Assert.True(host.Lineup.Free);
        guest.Reconnect(now);
        Until(() => guest.Page == LanPage.Lobby, host, guest);
        Assert.False(guest.Ready || host.CanStart);
        Assert.Equal(new LanLineup(Red, Red), guest.Lineup);
        Assert.False(host.ConfirmTeams(new LanLineup(Blue, Blue), prior, now));
        host.Open();
        Assert.Equal(new LanLineup(Blue), host.Lineup);
    }

    [Fact]
    public void StartRequiresReadyAndOnlyAdmittedGuestCanResume()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        using var stranger = new LanRoom("a");
        host.SetAlias("Greta");
        guest.SetAlias("Leo");
        Connect(host, guest);
        Assert.Equal("Greta", guest.HostName);
        Assert.Equal("Leo", host.GuestName);
        host.Rename("Kupferkessel");
        Until(() => guest.Title == "Kupferkessel", host, guest);
        host.Start();
        Assert.False(host.Started);
        guest.Toggle(guest.Revision);
        Until(() => guest.Ready && host.CanStart, host, guest);
        guest.Toggle(guest.Revision);
        Until(() => !guest.Ready && !host.CanStart, host, guest);
        guest.Start();
        Assert.False(guest.Started);
        guest.Toggle(guest.Revision);
        Until(() => guest.Ready && host.CanStart, host, guest);
        host.Start();
        Until(() => guest.Online, host, guest);
        guest.Disconnect();
        Until(() => host.Page == LanPage.Lost, host);
        stranger.Search(now);
        stranger.Join(Local, now);
        Until(() => stranger.ErrorKey == LanRoom.Full, host, stranger);
        host.Tick(now += 1);
        guest.Reconnect(now);
        Until(() => guest.Online && host.Online, host, guest);
    }

    [Fact]
    public void DrawFiltersBeforeSamplingAndGivesEachDistinctMapOneIndex()
    {
        var a = new LanMap("a", "A");
        var b = new LanMap("b", "B");
        var c = new LanMap("c", "C");
        var maps = new[] { a, b, b, c, new LanMap("solo", "A", seats: 1),
            new LanMap("duel", "B", opponent: true), new LanMap("shared", "C", places: 1),
            new LanMap("timed", "D", protection: new[] { 180 }), LanMap.LastGap };
        var lineup = new LanLineup(Blue, Blue).WithVillage(Blue, VillageMode.Separate);
        var rules = new LanOptions(60);
        const string installed = "a,b,c,solo,duel,shared,timed";
        var pool = LanDraw.Compatible(maps, installed + ",last-gap", installed, rules, lineup, true);
        Assert.Equal(new[] { a, b, c }, pool);
        Assert.Empty(LanDraw.Compatible(maps, "", installed, rules, lineup, true));
        Assert.Empty(LanDraw.Compatible(maps, installed, "", rules, lineup, true));
        Assert.Empty(LanDraw.Compatible(maps, installed, installed, rules, new LanLineup(Blue, Red), true));
        Assert.Empty(LanDraw.Compatible(maps, installed, installed, new LanOptions(42), lineup, true));
        for (int i = 0; i < pool.Count; i++)
            Assert.Same(pool[i], LanDraw.Pick(pool, null, null, n => { Assert.Equal(3, n); return i; }));
        Assert.Same(c, LanDraw.Pick(pool, "a", "b", _ => throw new Exception()));
        Assert.Same(b, LanDraw.Pick(new() { a, b }, "a", "b", _ => throw new Exception()));
    }

    [Fact]
    public void HostDrawSharesOnlyPreviewRejectsDoubleClickAndRevalidatesAfterTeamChangeAndRejoin()
    {
        int calls = 0;
        string played = null;
        var maps = new[] { LanMap.LastGap, new LanMap("a", "A"), new LanMap("b", "B"), new LanMap("c", "C") };
        using var host = new LanRoom("a", installedMap: "last-gap,a,b,c", catalog: maps,
            lastPlayed: "last-gap", rememberPlayed: id => played = id,
            next: n => { Assert.Equal(2, n); calls++; return 1; });
        using var guest = new LanRoom("a", installedMap: "last-gap,a,b", catalog: maps);
        Connect(host, guest);
        int revision = host.Revision;
        guest.Toggle(revision);
        Until(() => guest.Ready && host.CanStart, host, guest);
        Assert.False(guest.Draw(guest.Options, revision, now));
        Assert.True(host.Draw(host.Options, revision, now));
        Assert.False(host.Draw(host.Options, revision, now + .1));
        Assert.Equal(1, calls);
        Until(() => guest.Preview?.Map == "B", host, guest);
        Assert.Equal(host.Preview, guest.Preview);
        Assert.Equal(revision, guest.Revision);
        Assert.True(guest.Ready && host.CanStart);
        Assert.Null(played);
        Assert.Equal(LanOptions.Default, guest.Options);
        var stale = host.Preview.Value;
        Assert.True(host.Draw(stale, revision, now += 1));
        Until(() => guest.Preview?.Map == "A", host, guest);
        Assert.False(host.Confirm(stale, revision, now));
        Assert.True(host.ConfirmTeams(new LanLineup(Red, Red), revision, now));
        Until(() => guest.Revision > revision, host, guest);
        Assert.Null(guest.Preview);
        Assert.Null(host.Preview);
        Assert.False(host.Draw(host.Options, revision, now += 1));
        Assert.True(host.Draw(host.Options, host.Revision, now));
        Until(() => guest.Preview.HasValue, host, guest);
        revision = host.Revision;
        guest.Disconnect();
        Until(() => host.GuestName == null, host);
        guest.Reconnect(now);
        Until(() => guest.Page == LanPage.Lobby, host, guest);
        Assert.Null(guest.Preview);
        Assert.False(host.Confirm(stale, revision, now));
        Assert.True(host.Draw(host.Options, host.Revision, now += 1));
        guest.Toggle(guest.Revision);
        Until(() => guest.Ready && host.CanStart, host, guest);
        Assert.True(host.Confirm(host.Preview.Value, host.Revision, now));
        Until(() => guest.Options.Map == "B", host, guest);
        Assert.False(guest.Ready || host.Started);
        Assert.Null(played);
        Assert.Null(guest.Preview);
        guest.Toggle(guest.Revision);
        Until(() => host.CanStart, host, guest);
        host.Start();
        Assert.Equal("b", played);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("last-gap", true)]
    public void ZeroAndOneMapNeedNoRandomnessOrReadyReset(string installed, bool available)
    {
        using var host = new LanRoom("a", lastPlayed: "last-gap", next: _ => throw new Exception());
        using var guest = new LanRoom("a", installedMap: installed);
        Connect(host, guest);
        int revision = guest.Revision;
        Assert.Equal(available ? 1 : 0, host.Compatible(host.Options).Count);
        if (available)
        {
            guest.Toggle(revision);
            Until(() => guest.Ready, host, guest);
        }
        Assert.Equal(available, host.Draw(host.Options, revision, now));
        if (available)
        {
            Until(() => guest.Preview.HasValue, host, guest);
            Assert.True(host.Confirm(host.Preview.Value, revision, now));
            Until(() => !guest.Preview.HasValue, host, guest);
        }
        Assert.Equal(revision, guest.Revision);
        Assert.Equal(available, guest.Ready);
        Assert.False(host.Started);
    }

    [Fact]
    public void MapDraftCyclesOnlyPlayablePresetsWithoutChangingTheLobby()
    {
        using var host = new LanRoom("a");
        host.Open();
        int revision = host.Revision;
        var draft = host.Options;
        Assert.Equal(600, draft.NextTime(-1).BuildSeconds);
        foreach (var seconds in new[] { 60, 180, 300, 600, 45 })
        {
            draft = draft.NextTime(1);
            Assert.Equal(seconds, draft.BuildSeconds);
            Assert.Null(host.Conflict(draft));
            Assert.True(LanOptions.TryRead(draft.Encode(), out var parsed));
            Assert.Equal(draft, parsed);
        }
        Assert.Contains("Aufbauzeit", host.Conflict(new LanOptions(11)));
        Assert.Equal(revision, host.Revision);
        Assert.Equal(LanOptions.Default, host.Options);
    }

    [Theory]
    [InlineData("last-gap", "", "beim Gast.")]
    [InlineData("", "last-gap", "beim Gastgeber.")]
    [InlineData("last-gap", "other", "Beide brauchen")]
    [InlineData("other", "last-gap", "Beide brauchen")]
    public void MissingOrDifferentMapKeepsBothPlayersButBlocksReadyAndApply(
        string hostMap, string guestMap, string reason)
    {
        using var host = new LanRoom("a", installedMap: hostMap);
        using var guest = new LanRoom("a", installedMap: guestMap);
        Connect(host, guest);
        int seen = guest.Revision;
        Assert.Contains(reason, guest.MapConflict);
        Assert.Equal(guest.MapConflict, host.MapConflict);
        Assert.False(guest.CanReady);
        guest.Toggle(seen);
        Assert.False(host.Confirm(new LanOptions(60), seen, now));
        host.Start();
        host.Rename("Noch verbunden");
        Until(() => guest.Title == host.Title, host, guest);
        Assert.Equal(LanPage.Lobby, guest.Page);
        Assert.Equal(guest.GuestName, host.GuestName);
        Assert.NotNull(host.GuestName);
        Assert.Equal(seen, host.Revision);
        Assert.False(guest.Ready || host.CanStart || host.Started);
        Assert.Equal(LanOptions.Default, guest.Options);
        guest.Menu();
        Until(() => host.GuestName == null, host);
        if (hostMap == LanOptions.LastGapId)
        {
            Assert.Null(host.MapConflict);
            Assert.False(host.Confirm(new LanOptions(60), seen, now));
            Assert.True(host.Confirm(new LanOptions(60), host.Revision, now));
        }
    }

    [Fact]
    public void OnlyConfirmedHostChangesInvalidateReadyAndSurviveRejoin()
    {
        string saved = null;
        using var host = new LanRoom("a", () => saved, value => saved = value);
        using var guest = new LanRoom("a", () => throw new Exception("guest read"), _ => throw new Exception("guest write"));
        guest.SetAlias("Gastname");
        Connect(host, guest);
        int original = guest.Revision;
        Assert.Equal(LanOptions.Default, guest.Options);
        guest.Toggle(original);
        Until(() => guest.Ready && host.CanStart, host, guest);

        var draft = new LanOptions(60);
        Assert.False(guest.Confirm(draft, original, now));
        guest.Rename("Fremder Titel");
        Assert.False(host.Confirm(new LanOptions(-1), original, now));
        Assert.False(host.Confirm(draft, original - 1, now));
        Assert.True(host.Confirm(host.Options, original, now));
        host.Rename("Neue Runde");
        Until(() => guest.Title == "Neue Runde", host, guest);
        Assert.Equal(original, guest.Revision);
        Assert.True(guest.Ready && host.CanStart);
        Assert.Equal(LanOptions.Default.Encode(), saved);

        Assert.True(host.Confirm(draft, original, now));
        Assert.False(host.CanStart);
        host.Start();
        Assert.False(host.Started);
        Until(() => guest.Revision == original + 1, host, guest);
        Assert.False(guest.Ready);
        Assert.Equal(60, guest.Options.Rules().BuildSeconds);
        guest.Toggle(guest.Revision);
        Until(() => guest.Ready && host.CanStart, host, guest);
        guest.Disconnect();
        Until(() => host.GuestName == null, host);
        guest.Reconnect(now);
        Until(() => guest.Page == LanPage.Lobby, host, guest);
        Assert.True(guest.Revision > original + 1);
        Assert.Equal(draft, guest.Options);
        Assert.False(guest.Ready || host.CanStart);
        Assert.Equal("last-gap:cauldron:shared-2:60", saved);

        guest.Menu();
        host.Open();
        Assert.Equal(draft, host.Options);
        Assert.Null(host.GuestName);
        Assert.False(host.Ready);
        Assert.NotEqual("Neue Runde", host.Title);
    }

    [Fact]
    public void ReadyInTransitCannotApproveAnUnseenRevision()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        Connect(host, guest);
        int seen = guest.Revision;
        guest.Toggle(seen);
        guest.Tick(now += .005); // queue READY before the host polls
        Assert.True(host.Confirm(new LanOptions(180), seen, now));
        Until(() => guest.Revision == seen + 1, host, guest);
        guest.Toggle(seen); // stale button callback after receiving the new room
        host.Rename("Synchronisiert");
        Until(() => guest.Title == "Synchronisiert", host, guest);
        Assert.False(guest.Ready || host.CanStart);
        guest.Toggle(guest.Revision);
        Until(() => guest.Ready && host.CanStart, host, guest);
        host.Start();
        Until(() => guest.Online, host, guest);
        Assert.Equal(180, host.Options.Rules().BuildSeconds);
        Assert.Equal(host.Options, guest.Options);
        Assert.False(host.Confirm(LanOptions.Default, host.Revision, now));
    }

    [Theory]
    [InlineData(45)]
    [InlineData(60)]
    [InlineData(180)]
    [InlineData(300)]
    [InlineData(600)]
    public void ConfirmedProtectionExpiresOnTheSameStepForBothPlayers(int seconds)
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        Connect(host, guest);
        Assert.True(host.Confirm(new LanOptions(seconds), host.Revision, now));
        Until(() => guest.Revision == host.Revision, host, guest);
        guest.Toggle(guest.Revision);
        Until(() => host.CanStart, host, guest);
        host.Start();
        Until(() => guest.Online, host, guest);
        foreach (var peer in new[] { host, guest })
        {
            var game = GameSimulation.CreateMission(758, new Materials(6, 2), peer.Options.Rules());
            Assert.Equal(0, game.Mission.Rules.ThawStep);
            Assert.Equal(MissionPhase.Planning, game.Mission.Phase);
            game.Paused = false;
            game.Advance(TimeSpan.FromSeconds(seconds) - SimulationTime.StepDuration);
            Assert.Equal(MissionPhase.Building, game.Mission.Phase);
            Assert.Equal(0, game.Mission.Wave);
            game.Advance(SimulationTime.StepDuration);
            Assert.Equal(MissionPhase.Attack, game.Mission.Phase);
            Assert.Equal(1, game.Mission.Wave);
            Assert.Equal(Crossing.Dry, game.Construction.CrossingState);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(44)]
    [InlineData(46)]
    [InlineData(599)]
    [InlineData(601)]
    public void InvalidProtectionCannotReachSimulation(int seconds)
    {
        var invalid = new LanOptions(seconds);
        Assert.False(LanOptions.TryRead(invalid.Encode(), out var fallback));
        Assert.Equal(LanOptions.Default, fallback);
        Assert.Throws<InvalidOperationException>(() => invalid.Rules());
    }

    [Theory]
    [InlineData("last-gap:cauldron:shared-2:45:frost")]
    [InlineData("last-gap:cauldron:shared-2:045")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown:cauldron:shared-2:45")]
    [InlineData("last-gap:duel:shared-2:45")]
    [InlineData("last-gap:cauldron:shared-4:45")]
    [InlineData("last-gap:cauldron:shared-2:0")]
    [InlineData("last-gap:cauldron:shared-2:2147483648")]
    [InlineData("last-gap:cauldron:shared-2:45|Gast|READY")]
    public void InvalidLocalSettingsFallBackToPlayableDefaults(string saved)
    {
        using var host = new LanRoom("a", () => saved, value => saved = value);
        host.Open();
        Assert.Equal(LanPage.Lobby, host.Page);
        Assert.Equal(45, host.Options.BuildSeconds);
        Assert.Equal(LanOptions.Default.Encode(), saved);
        Assert.False(host.CanStart);
        Assert.Null(host.GuestName);
    }

    [Fact]
    public void ExitClearsReadinessAndReleasesListener()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        Connect(host, guest);
        guest.Toggle(guest.Revision);
        Until(() => host.CanStart, host, guest);
        guest.Menu();
        Until(() => host.GuestName == null, host);
        Assert.False(host.CanStart);
        host.Menu();
        Connect(guest, host);
        Assert.False(guest.Ready);
        Assert.True(guest.Host);
    }

    [Fact]
    public void RejectsWrongVersionFullAndUnreachableRoom()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        using var other = new LanRoom("b");
        Connect(host, guest);
        other.Search(now);
        other.Join(Local, now);
        Until(() => other.ErrorKey == LanRoom.Full, host, guest, other);
        guest.Menu();
        Until(() => host.GuestName == null, host);
        other.Reconnect(now);
        Until(() => other.ErrorKey == LanRoom.Incompatible, host, other);
        Assert.Null(host.GuestName);
        host.Menu();
        other.Reconnect(now);
        Until(() => other.Page == LanPage.Lost, other);
        Assert.Contains("nicht erreichbar", other.Error);
    }

    [Fact]
    public void InvalidAddressAndStaleOrMalformedOffersNeverOpenALobby()
    {
        using var guest = new LanRoom("a");
        guest.Search(now);
        guest.EnterAddress();
        foreach (var invalid in new[] { "https://example.com", "127.1", "0.0.0.0", "224.0.0.1", "::1" })
        {
            guest.Join(invalid, now);
            Assert.Equal(LanPage.Address, guest.Page);
            Assert.NotNull(guest.Error);
        }
        var browser = guest.Discovery;
        string first = $"GTD|3-a|{Guid.NewGuid():N}|Hütte|Ada";
        string second = $"GTD|3-a|{Guid.NewGuid():N}|Burg|Tom";
        browser.Observe(first + "|extra", IPAddress.Loopback, 0);
        browser.Observe(first.Replace("Ada","<b>Ada"), IPAddress.Loopback, 0);
        Assert.Empty(browser.Games);
        browser.Observe(first, IPAddress.Loopback, 0);
        var selected = Assert.Single(browser.Games);
        browser.Observe(second, IPAddress.Loopback, 1);
        browser.Observe(first, IPAddress.Loopback, 3);
        Assert.Same(selected, browser.Games[0]);
        Assert.Equal(2, browser.Discoveries);
        Assert.Equal(1, browser.FoundAt);
        browser.Tick(6);
        Assert.Same(selected, Assert.Single(browser.Games));
        browser.Tick(8);
        Assert.Empty(browser.Games);
    }
}
