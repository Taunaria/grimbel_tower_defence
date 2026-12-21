using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using Grimbel.Simulation;

namespace Grimbel.Map
{
    internal enum LanPage { Menu, Saves, Search, Address, Connecting, Lobby, Playing, Lost }

    // Only this layer knows how to discover and admit players. A session gets game frames
    // only after admission and an explicit host start. No gameplay commands are replayed.
    internal sealed class LanRoom : IDisposable
    {
        public const string Incompatible = "lanRoom.version.mismatch.both.players.need";
        public const string Full = "lanRoom.game.full.choose.another.game";
        const string Lost = "lanRoom.connection.lost.check.the.network";
        const string Missing = "lanRoom.game.unreachable.check.address.and";
        public readonly string Version;
        public LanPage Page { get; private set; }
        public string Title { get; private set; }
        public string Alias { get; private set; }
        public string HostName { get; private set; }
        public string GuestName { get; private set; }
        public string ErrorKey { get; private set; }
        public string Error => ErrorKey==null ? null : Words.T(ErrorKey);
        public bool Host { get; private set; }
        public LanOptions Options { get; private set; } = LanOptions.Default;
        public LanLineup Lineup { get; private set; }
        public string TeamConflict(LanLineup lineup) => Options.Definition.Conflict(lineup, GuestName != null);
        readonly LanMap[] catalog;
        readonly Func<int, int> next;
        readonly Action<string> rememberPlayed;
        string lastPlayed;
        double nextDraw;
        public LanOptions? Preview { get; private set; }

        public System.Collections.Generic.List<LanMap> Compatible(LanOptions rules) =>
            LanDraw.Compatible(catalog, localMap, peerMap, rules, Lineup, GuestName != null);

        public bool Draw(LanOptions draft, int expectedRevision, double now)
        {
            if (Resuming || !Host || Page != LanPage.Lobby || Revision != expectedRevision || now < nextDraw ||
                !draft.Valid || draft.RequiresOpponent != Options.RequiresOpponent) return false;
            var map = LanDraw.Pick(Compatible(draft), lastPlayed, Preview?.Definition.Id, next);
            if (map == null) return false;
            nextDraw = now + .5;
            Preview = draft.On(map);
            if (admitted) control = Status();
            return true;
        }

        public void CancelPreview()
        {
            if (!Host || !Preview.HasValue) return;
            Preview = null;
            if (admitted) control = Status();
        }

        public int Revision { get; private set; }
        readonly Func<string> recall;
        readonly Action<string> remember;
        public bool Ready { get; private set; }
        public bool Started { get; private set; }
        public bool WithPartner => Host && Lineup.Computer != LanTeam.None;
        bool SoloPartner => WithPartner && Lineup.Guest == LanTeam.None;
        internal bool HasMap(LanOptions rules) => catalog.Contains(rules.Definition) && rules.Conflict(localMap,null)==null;
        internal LanArchive.Entry[][] Parties { get; private set; }
        internal LanArchive ResumeArchive { get; private set; }
        internal LanSave Saved { get; private set; }
        internal GameSimulation Restored { get; private set; }
        internal int? ResumeWave { get; private set; }
        internal bool Resuming => ResumeWave.HasValue;
        internal bool GuestHere => admitted && GuestProfile != null;
        LanArchive.Entry selected;
        LanArchive browser;
        bool GuestSlot => Resuming ? Lineup.Guest != LanTeam.None : Lineup.Guest == LanTeam.None && Lineup.Count(Lineup.Host) < Options.Seats;
        public bool Online => (admitted || SoloPartner) && Page == LanPage.Playing;
        public bool CanStart => Host && Page == LanPage.Lobby && MapConflict == null &&
            TeamConflict(Lineup) == null && (SoloPartner || admitted && Ready);
        public bool CanReady => !Host && Page == LanPage.Lobby && admitted && MapConflict == null;
        readonly string localMap;
        string peerMap;
        public string MapConflict => Conflict(Options);
        public string Conflict(LanOptions options) =>
            Host ? options.Conflict(localMap, peerMap) : options.Conflict(peerMap, localMap);
        public LanDiscovery Discovery { get; private set; }
        public double SearchSince { get; private set; }
        public double ChangedAt { get; private set; } = double.NegativeInfinity;
        public string Address { get; private set; } = "";
        string id, control, join, challenge;
        readonly string profilePath;
        LanProfile profile;
        internal string LocalProfile => profile?.Id;
        internal string GuestProfile { get; private set; }
        internal bool GuestPresent => Host && GuestHere;
        bool admitted, rejecting;
        LanLineup? beforeLeave;
        double deadline, heartbeat;
        CoopLink link;

        public LanRoom(string version, Func<string> recall = null, Action<string> remember = null,
            string installedMap = LanOptions.LastGapId, LanMap[] catalog = null, Func<int,int> next = null,
            string lastPlayed = null, Action<string> rememberPlayed = null, string profilePath = null)
        {
            this.profilePath = profilePath;
            Version = "8-profile-" + version;
            this.catalog = catalog ?? LanMap.Playable;
            this.next = next ?? new Random().Next;
            this.lastPlayed = lastPlayed;
            this.rememberPlayed = rememberPlayed;
            localMap = installedMap ?? "";
            this.recall = recall;
            this.remember = remember;
        }

        public bool Confirm(LanOptions options, int expectedRevision, double now)
        {
            if (Resuming || !Host || Page != LanPage.Lobby || expectedRevision != Revision ||
                !catalog.Contains(options.Definition) || options.RequiresOpponent != Options.RequiresOpponent ||
                Conflict(options) != null || options.Definition.Conflict(Lineup, GuestName != null) != null ||
                Preview.HasValue && !Preview.Value.Equals(options)) return false;
            CancelPreview();
            if (Options.Equals(options)) return true;
            Options = options;
            Changed(now);
            remember?.Invoke(Options.Encode());
            return true;
        }

        public bool ConfirmTeams(LanLineup lineup, int expectedRevision, double now)
        {
            if (Resuming || !Host || Page != LanPage.Lobby || expectedRevision != Revision || MapConflict != null || TeamConflict(lineup) != null)
                return false;
            if (Lineup.Equals(lineup)) return true;
            Lineup = lineup;
            Changed(now);
            return true;
        }

        void Changed(double now)
        {
            Preview = null;
            beforeLeave = null;
            Revision++;
            SetReady(false, now);
            if (admitted) control = Status();
        }

        public static bool Valid(string s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 24 &&
            s.All(c => char.IsLetterOrDigit(c) || " ._'-".Contains(c));

        public Func<bool> BeforeLeave;
        public bool LeaveFailed { get; private set; }
        public void Menu()
        {
            if (Started && BeforeLeave?.Invoke() == false)
            {
                LeaveFailed = true;
                return;
            }
            LeaveFailed = false;
            Parties = null;
            selected = null;
            browser = ResumeArchive = null;
            Saved = null;
            Restored = null;
            ResumeWave = null;
            Dispose();
            Host = Ready = Started = admitted = rejecting = false;
            GuestProfile = join = challenge = id = control = ErrorKey = HostName = GuestName = peerMap = null;
            ChangedAt = double.NegativeInfinity;
            Options = LanOptions.Default;
            Lineup = new LanLineup(LanTeam.Blue).WithVillage(LanTeam.Blue, Options.Recommended);
            beforeLeave = null;
            Revision = 0;
            Preview = null;
            nextDraw = double.NegativeInfinity;
            Page = LanPage.Menu;
        }

        public void SetAlias(string value)
        {
            if (Page == LanPage.Menu && Valid(value)) Alias = value.Trim();
        }

        Task<LanProfile> preparation;
        internal bool PreparingProfile => preparation != null;

        // Unity's initial key generation can take longer than a TCP admission.
        // Do it off the render thread, before the user can open a socket.
        internal void PrepareProfile()
        {
            if (profile == null && preparation == null)
                preparation = Task.Run(() => new LanProfile(profilePath));
        }

        bool EnsureProfile()
        {
            try
            {
                profile ??= preparation == null ? new LanProfile(profilePath) : preparation.GetAwaiter().GetResult();
                return true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or CryptographicException or ArgumentException)
            {
                ErrorKey = "profile.unavailable";
                return false;
            }
        }

        internal void Browse(LanArchive archive)
        {
            Menu();
            if (Started || !EnsureProfile()) return;
            browser = archive;
            Page = LanPage.Saves;
            try { Parties = browser.Parties(); }
            catch (Exception ex) when (LanArchive.FileError(ex))
            {
                Parties = Array.Empty<LanArchive.Entry[]>();
                ErrorKey = "resume.invalid";
            }
        }

        internal void BackToSaves() => Browse(browser);

        internal void Resume(LanArchive.Entry entry)
        {
            if (Page != LanPage.Saves || entry?.Checksum == null || entry.ErrorKey != null ||
                !Parties.Any(group=>group.Contains(entry))) return;
            Title = entry.Title;
            Options = entry.Rules;
            Lineup = entry.Lineup;
            GuestName = entry.PreviousName;
            selected = entry;
            ResumeWave = entry.Wave;
            // The archive used during play must be bound to the saved rules and roster.
            ResumeArchive = browser.ForLobby();
            try { ResumeArchive.CheckSelection(entry); }
            catch (Exception ex) when (LanArchive.FileError(ex))
            {
                BackToSaves();
                ErrorKey = "resume.changed";
                return;
            }
            Listen();
        }

        public void Open()
        {
            Menu();
            if (Started || !EnsureProfile()) return;
            Listen();
        }

        void Listen()
        {
            ErrorKey = null;
            Host = true;
            HostName = Alias ?? Words.T("lanRoom.default.host");
            if (!Resuming)
                Title = HostName.Length <= 13 ? Words.T("lanRoom.title", ("host", HostName)) : Words.T("lanRoom.default.title");
            id = Guid.NewGuid().ToString("N");
            Discovery = new LanDiscovery(true);
            try
            {
                link = new CoopLink(true, Discovery.Local);
                if (!Resuming)
                {
                    LanOptions.TryRead(recall?.Invoke(), out var options, catalog);
                    Options = options;
                    remember?.Invoke(Options.Encode());
                }
                Revision = 1;
                Page = LanPage.Lobby;
            }
            catch (SocketException)
            {
                Menu();
                ErrorKey = "lanRoom.port.busy.close.the.other";
            }
        }

        public void Rename(string title)
        {
            if (!Resuming && Host && Page == LanPage.Lobby && Valid(title))
            {
                Title = title.Trim();
                if (admitted) control = Status();
            }
        }

        public void Search(double now)
        {
            Menu();
            Discovery = new LanDiscovery(false);
            SearchSince = now;
            Page = LanPage.Search;
        }

        public void EnterAddress()
        {
            Page = LanPage.Address;
            ErrorKey = null;
        }

        public void Join(string address, double now, LanDiscovery.Entry entry = null)
        {
            if (entry != null && entry.Version != Version) { ErrorKey = Incompatible; return; }
            if (!IPAddress.TryParse(address, out var ip) || ip.ToString() != address || !Discovery.Local(ip))
            {
                ErrorKey = "lanRoom.enter.the.local.ipv.address";
                return;
            }
            Address = address;
            id = entry?.Id;
            Reconnect(now);
        }

        public void Reconnect(double now)
        {
            if (Host) return;
            ErrorKey = null;
            if (!EnsureProfile()) { Page = LanPage.Lost; return; }
            Page = LanPage.Connecting;
            deadline = now + 6;
            link?.Dispose();
            try
            {
                link = new CoopLink(false, Discovery.Local);
                link.Dial(IPAddress.Parse(Address));
                control = join = $"JOIN|{Version}|{id}|{profile.PublicKey}|{Alias ?? Words.T("lanRoom.default.guest")}|{localMap}";
            }
            catch (SocketException) { Disconnect(Missing); }
        }

        string Status()
        {
            string bot = WithPartner ? $"{(int)Lineup.Partner.Strength},{(int)Lineup.Partner.Style}" : "";
            return $"ROOM|{id}|{GuestProfile}|{Title}|{HostName}|{GuestName}|{(Ready ? 1 : 0)}|{Revision}|{Options.Encode()}|{localMap}|{Lineup.Host}|{Lineup.Village(Lineup.Host)}|{Preview?.Encode()}|{(int)Lineup.Allies}|{bot}" + (Resuming ? "|" + ResumeWave.Value.ToString(CultureInfo.InvariantCulture) : "");
        }

        public void Toggle(int displayedRevision)
        {
            if (CanReady && displayedRevision == Revision)
                control = (Ready ? "WAIT|" : "READY|") + Revision;
        }

        public void Start()
        {
            if (!CanStart) return;
            if (Resuming)
            {
                selected.CandidateName = GuestName;
                selected.CandidateProfile = GuestProfile;
                try
                {
                    Saved = ResumeArchive.Load(selected,out var game);
                    Restored = game;
                }
                catch (Exception ex) when (LanArchive.FileError(ex))
                {
                    BackToSaves();
                    ErrorKey = "resume.changed";
                    return;
                }
            }
            lastPlayed = Options.Definition.Id;
            rememberPlayed?.Invoke(lastPlayed);
            Preview = null;
            Started = true;
            Page = LanPage.Playing;
            // A solo start closes even a pending admission. A mixed game keeps the guest link.
            if (SoloPartner) Dispose();
            else control = "PLAY";
        }

        void SetReady(bool value, double now)
        {
            if (value != Ready) ChangedAt = now;
            Ready = value;
        }

        void Admit(string frame, double now)
        {
            string verified = null;
            if (challenge != null)
            {
                if (!frame.StartsWith("PROOF|",StringComparison.Ordinal) || frame.Length != 350)
                    throw new InvalidDataException();
                verified = LanProfile.Verify(join.Split('|')[3],challenge,join,frame.Substring(6));
                frame = join;
                join = challenge = null;
            }
            var f = frame.Split('|');
            if (f.Length < 2 || f[0] != "JOIN") throw new InvalidDataException();
            if (f[1] != Version) control = "VERSION";
            else if (f.Length != 6 || f[3].Length != 344 || !Valid(f[4]) || f[5].Length > 64) throw new InvalidDataException();
            else if (f[2] != "" && f[2] != id) control = "GONE";
            else if (!Started && !GuestSlot) control = "FULL";
            else if (verified == null)
            {
                join = frame;
                challenge = LanProfile.Nonce();
                control = "CHALLENGE|" + challenge;
                return;
            }
            else if (!Started && Resuming && verified != selected.PreviousProfile) control = "RESERVED";
            else if (verified == LocalProfile || Started && verified != GuestProfile) control = "FULL";
            else if (Started && Options.Conflict(localMap, f[5]) != null) control = "VERSION";
            else
            {
                peerMap = f[5];
                admitted = true;
                ErrorKey = null;
                if (Started)
                {
                    Page = LanPage.Playing;
                    control = "PLAY";
                }
                else
                {
                    GuestName = f[4];
                    Preview = null;
                    if (!Resuming)
                        Lineup = beforeLeave.HasValue && verified == GuestProfile ? beforeLeave.Value :
                            Lineup.WithRoster(Lineup.Host, Lineup.Computer, Lineup.Partner);
                    beforeLeave = null;
                    Revision++; // A newly occupied slot is a new lineup, even with the same name.
                    GuestProfile = verified;
                    SetReady(false, now);
                    control = Status();
                }
                return;
            }
            rejecting = true;
            deadline = now + .5;
        }

        void Receive(string frame, double now, Action<string> game)
        {
            if (!Host && frame is "FULL" or "VERSION" or "GONE" or "RESERVED")
            {
                Disconnect(frame == "RESERVED" ? "resume.denied" : frame == "FULL" ? Full : frame == "VERSION" ? Incompatible : Missing);
                return;
            }
            if (!Host && Page == LanPage.Connecting && join != null &&
                frame.StartsWith("CHALLENGE|",StringComparison.Ordinal) && frame.Length == 54)
            {
                control = "PROOF|" + profile.Sign(frame.Substring(10),join);
                join = null;
                return;
            }
            if (Host && !admitted) { Admit(frame, now); return; }
            if (frame == "PING" && admitted) return;
            if (!Host && frame == "PLAY" && (admitted || Started && join == null) && MapConflict == null)
            {
                Started = admitted = true;
                Page = LanPage.Playing;
                return;
            }
            if (Online && frame.StartsWith("DATA|", StringComparison.Ordinal))
            {
                game?.Invoke(frame.Substring(5));
                return;
            }
            if (Host && (frame.StartsWith("READY|", StringComparison.Ordinal) || frame.StartsWith("WAIT|", StringComparison.Ordinal)))
            {
                if (Started) return; // A toggle already in transit when the host started.
                // Echo the current room even for a reply to a superseded snapshot.
                if (frame == "READY|" + Revision && MapConflict == null) SetReady(true, now);
                else if (frame == "WAIT|" + Revision) SetReady(false, now);
                control = Status();
                return;
            }
            if (!Host && !Started && frame.StartsWith("ROOM|", StringComparison.Ordinal))
            {
                var f = frame.Split('|');
                int? wave = null;
                if (f.Length == 16)
                {
                    if (!int.TryParse(f[15],NumberStyles.None,CultureInfo.InvariantCulture,out int value) ||
                        f[12] != "") throw new InvalidDataException();
                    wave = value;
                }
                if (Revision > 0 && wave != ResumeWave) throw new InvalidDataException();
                ResumeWave = wave;
                if (f.Length is not (15 or 16) || f[11] is not ("Shared" or "Separate" or "Custom") || f[10] is not ("Blue" or "Red") ||
                    f[9].Length > 64 || !int.TryParse(f[7], NumberStyles.None, CultureInfo.InvariantCulture, out int revision) ||
                    revision <= 0 || revision < Revision || !LanOptions.TryRead(f[8], out var options, catalog) ||
                    (revision == Revision && !Options.Equals(options)) || !Guid.TryParseExact(f[1], "N", out _) ||
                    f[2] != LocalProfile || (id != null && f[1] != id) ||
                    !Valid(f[3]) || !Valid(f[4]) || !Valid(f[5]) || f[6] is not ("1" or "0"))
                    throw new InvalidDataException();
                id = f[1];
                GuestProfile = f[2];
                var team = f[10] == "Blue" ? LanTeam.Blue : LanTeam.Red;
                var lineup = new LanLineup(team, team);
                if (f[14] != "")
                {
                    var bot = f[14];
                    if (bot.Length != 3 || bot[1] != ',') throw new InvalidDataException();
                    lineup = new LanLineup(team, team, team, new CoopPartner(
                        (PartnerStrength)(bot[0] - '0'), (PartnerStyle)(bot[2] - '0')));
                }
                if (f[11] == "Separate") lineup = lineup.WithVillage(team, VillageMode.Separate);
                if (f[11] == "Custom")
                {
                    if (f[13].Length != 1) throw new InvalidDataException();
                    var second = (CoopSeat)(f[13][0] - '0');
                    lineup = lineup.WithAssignment(new VillageAssignment(lineup.Members & ~second, second));
                }
                if (options.Definition.Conflict(lineup, true) != null || f[13] != ((int)lineup.Allies).ToString() ||
                    f[11] != lineup.Village(team).ToString() || revision == Revision && !Lineup.Equals(lineup))
                    throw new InvalidDataException();
                Preview = null;
                if (f[12] != "")
                {
                    if (!LanOptions.TryRead(f[12], out var preview, catalog) ||
                        preview.RequiresOpponent != options.RequiresOpponent ||
                        preview.Conflict(f[9], localMap) != null || preview.Definition.Conflict(lineup, true) != null)
                        throw new InvalidDataException();
                    Preview = preview;
                }
                Lineup = lineup;
                Revision = revision;
                Options = options;
                peerMap = f[9];
                Title = f[3];
                HostName = f[4];
                GuestName = f[5];
                SetReady(f[6] == "1" && MapConflict == null, now);
                Page = LanPage.Lobby;
                admitted = true;
                return;
            }
            throw new InvalidDataException();
        }

        public void Disconnect(string reason = Lost)
        {
            link?.Disconnect();
            join = challenge = control = null;
            rejecting = admitted = Ready = false;
            Preview = null;
            if (Host)
            {
                if (!Started)
                {
                    if (Resuming)
                    {
                        GuestName = selected.PreviousName;
                        GuestProfile = peerMap = null;
                        Revision++;
                        Page = LanPage.Lobby;
                        return;
                    }
                    if (GuestName != null)
                    {
                        beforeLeave = Lineup;
                        Lineup = Lineup.WithRoster(LanTeam.None, Lineup.Computer, Lineup.Partner);
                        Revision++;
                    }
                    GuestName = peerMap = null;
                    Page = LanPage.Lobby;
                }
                else Page = LanPage.Lost;
            }
            else Page = LanPage.Lost;
            ErrorKey = reason;
        }

        public void Tick(double now, Action<string> game = null, Func<string> outgoing = null, Action sent = null)
        {
            if (preparation != null)
            {
                if (!preparation.IsCompleted) return;
                EnsureProfile();
                preparation = null;
            }
            if (Started && SoloPartner) return;
            if (Page is LanPage.Search or LanPage.Address)
            {
                Discovery.Tick(now);
                return;
            }
            if (Host) Discovery.Tick(now, !Started && !admitted && GuestSlot ? $"GTD|{Version}|{id}|{Title}|{HostName}" + (Resuming ? "|reserved" : "") : null);
            if (link == null || (!Host && Page == LanPage.Lost)) return;
            try
            {
                if (!link.Connected)
                {
                    link.Connect();
                    if (!link.Connected)
                    {
                        if (!Host && now >= deadline) Disconnect(Missing);
                        return;
                    }
                    deadline = now + 6;
                    heartbeat = now + 1;
                }
                if (now >= deadline) { Disconnect(admitted ? Lost : Missing); return; }
                if (!rejecting)
                {
                    string frame = link.Poll();
                    if (frame != null)
                    {
                        deadline = now + 8;
                        Receive(frame, now, game);
                        if (!link.Connected) return;
                    }
                }
                if (control != null)
                {
                    if (link.TrySend(control)) control = null;
                }
                else if (Online && outgoing?.Invoke() is string packet)
                {
                    if (link.TrySend("DATA|" + packet)) sent?.Invoke();
                }
                else if (admitted && now >= heartbeat && link.TrySend("PING")) heartbeat = now + 1;
            }
            catch (Exception ex) when (ex is IOException or SocketException or InvalidDataException or
                CryptographicException or FormatException or ArgumentException or InvalidOperationException or OverflowException or IndexOutOfRangeException)
            {
                Disconnect(admitted ? Lost : Missing);
            }
        }

        public void Dispose()
        {
            link?.Dispose();
            Discovery?.Dispose();
            link = null;
            Discovery = null;
        }
    }
}
