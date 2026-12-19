using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace Grimbel.Map
{
    internal enum LanPage { Menu, Search, Address, Connecting, Lobby, Playing, Lost }

    // Only this layer knows how to discover and admit players. A session gets game frames
    // only after admission and an explicit host start. No gameplay commands are replayed.
    internal sealed class LanRoom : IDisposable
    {
        public const string Incompatible = "Andere Spielversion. Startet beide dieselbe Version.";
        public const string Full = "Spiel voll. Wähle eine andere Partie.";
        const string Lost = "Verbindung verloren. Prüft euer Netzwerk und verbindet euch erneut.";
        const string Missing = "Spiel nicht erreichbar. Prüfe Adresse und Netzwerk.";
        public readonly string Version;
        public LanPage Page { get; private set; }
        public string Title { get; private set; }
        public string Alias { get; private set; }
        public string HostName { get; private set; }
        public string GuestName { get; private set; }
        public string Error { get; private set; }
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
            if (!Host || Page != LanPage.Lobby || Revision != expectedRevision || now < nextDraw ||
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
        public bool Online => (admitted || WithPartner) && Page == LanPage.Playing;
        public bool CanStart => Host && Page == LanPage.Lobby && MapConflict == null &&
            TeamConflict(Lineup) == null && (WithPartner || admitted && Ready);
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
        string id, ticket, control;
        bool admitted, rejecting;
        double deadline, heartbeat;
        CoopLink link;

        public LanRoom(string version, Func<string> recall = null, Action<string> remember = null,
            string installedMap = LanOptions.LastGapId, LanMap[] catalog = null, Func<int,int> next = null,
            string lastPlayed = null, Action<string> rememberPlayed = null)
        {
            Version = "7-" + version;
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
            if (!Host || Page != LanPage.Lobby || expectedRevision != Revision ||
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
            if (!Host || Page != LanPage.Lobby || expectedRevision != Revision || MapConflict != null || TeamConflict(lineup) != null)
                return false;
            if (Lineup.Equals(lineup)) return true;
            Lineup = lineup;
            Changed(now);
            return true;
        }

        void Changed(double now)
        {
            Preview = null;
            Revision++;
            SetReady(false, now);
            if (admitted) control = Status();
        }

        public static bool Valid(string s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 24 &&
            s.All(c => char.IsLetterOrDigit(c) || " ._'-".Contains(c));

        public void Menu()
        {
            Dispose();
            Host = Ready = Started = admitted = rejecting = false;
            ticket = id = control = Error = HostName = GuestName = peerMap = null;
            ChangedAt = double.NegativeInfinity;
            Options = LanOptions.Default;
            Lineup = new LanLineup(LanTeam.Blue).WithVillage(LanTeam.Blue, Options.Recommended);
            Revision = 0;
            Preview = null;
            nextDraw = double.NegativeInfinity;
            Page = LanPage.Menu;
        }

        public void SetAlias(string value)
        {
            if (Page == LanPage.Menu && Valid(value)) Alias = value.Trim();
        }

        public void Open()
        {
            Menu();
            Host = true;
            HostName = Alias ?? "Baumeister";
            Title = HostName.Length <= 13 ? HostName + "s Miefburg" : "Unsere Miefburg";
            id = Guid.NewGuid().ToString("N");
            Discovery = new LanDiscovery(true);
            try
            {
                link = new CoopLink(true, Discovery.Local);
                LanOptions.TryRead(recall?.Invoke(), out var options, catalog);
                Options = options;
                Revision = 1;
                Page = LanPage.Lobby;
                remember?.Invoke(Options.Encode());
            }
            catch (SocketException)
            {
                Menu();
                Error = "Netzwerkanschluss belegt. Schließe die andere Lobby und versuche es erneut.";
            }
        }

        public void Rename(string title)
        {
            if (Host && Page == LanPage.Lobby && Valid(title))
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
            Error = null;
        }

        public void Join(string address, double now, LanDiscovery.Entry entry = null)
        {
            if (entry != null && entry.Version != Version) { Error = Incompatible; return; }
            if (!IPAddress.TryParse(address, out var ip) || ip.ToString() != address || !Discovery.Local(ip))
            {
                Error = "Gib die lokale IPv4-Adresse aus den Verbindungsdetails ein.";
                return;
            }
            Address = address;
            id = entry?.Id;
            ticket = null;
            Reconnect(now);
        }

        public void Reconnect(double now)
        {
            if (Host) return;
            Error = null;
            Page = LanPage.Connecting;
            deadline = now + 6;
            link?.Dispose();
            try
            {
                link = new CoopLink(false, Discovery.Local);
                link.Dial(IPAddress.Parse(Address));
                control = $"JOIN|{Version}|{id}|{ticket}|{Alias ?? "Kesselfreund"}|{localMap}";
            }
            catch (SocketException) { Disconnect(Missing); }
        }

        string Status() => $"ROOM|{id}|{ticket}|{Title}|{HostName}|{GuestName}|{(Ready ? 1 : 0)}|{Revision}|{Options.Encode()}|{localMap}|{Lineup.Host}|{Lineup.Village(Lineup.Host)}|{Preview?.Encode()}";

        public void Toggle(int displayedRevision)
        {
            if (CanReady && displayedRevision == Revision)
                control = (Ready ? "WAIT|" : "READY|") + Revision;
        }

        public void Start()
        {
            if (!CanStart) return;
            lastPlayed = Options.Definition.Id;
            rememberPlayed?.Invoke(lastPlayed);
            Preview = null;
            Started = true;
            Page = LanPage.Playing;
            // The partner owns the only other seat. Close even a pending
            // connection so no guest can enter, send orders or pause this game.
            if (WithPartner) Dispose();
            else control = "PLAY";
        }

        void SetReady(bool value, double now)
        {
            if (value != Ready) ChangedAt = now;
            Ready = value;
        }

        void Admit(string frame, double now)
        {
            var f = frame.Split('|');
            if (f.Length < 2 || f[0] != "JOIN") throw new InvalidDataException();
            if (f[1] != Version) control = "VERSION";
            else if (f.Length != 6 || !Valid(f[4]) || f[5].Length > 64) throw new InvalidDataException();
            else if (f[2] != "" && f[2] != id) control = "GONE";
            else if (Started ? f[3] != ticket : !Lineup.Free) control = "FULL";
            else if (Started && Options.Conflict(localMap, f[5]) != null) control = "VERSION";
            else
            {
                peerMap = f[5];
                admitted = true;
                Error = null;
                if (Started)
                {
                    Page = LanPage.Playing;
                    control = "PLAY";
                }
                else
                {
                    GuestName = f[4];
                    Preview = null;
                    Lineup = new LanLineup(Lineup.Host, Lineup.Host).WithVillage(Lineup.Host, Lineup.Village(Lineup.Host));
                    Revision++; // A newly occupied slot is a new lineup, even with the same name.
                    ticket = Guid.NewGuid().ToString("N");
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
            if (!Host && frame is "FULL" or "VERSION" or "GONE")
            {
                Disconnect(frame == "FULL" ? Full : frame == "VERSION" ? Incompatible : Missing);
                return;
            }
            if (Host && !admitted) { Admit(frame, now); return; }
            if (frame == "PING" && admitted) return;
            if (!Host && frame == "PLAY" && (admitted || ticket != null) && MapConflict == null)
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
                // ROOM is sent only to an admitted human in the two-seat co-op mission.
                if (f.Length != 13 || f[11] is not ("Shared" or "Separate") || f[10] is not ("Blue" or "Red") ||
                    f[9].Length > 64 || !int.TryParse(f[7], NumberStyles.None, CultureInfo.InvariantCulture, out int revision) ||
                    revision <= 0 || revision < Revision || !LanOptions.TryRead(f[8], out var options, catalog) ||
                    (revision == Revision && (!Options.Equals(options) || f[10] != Lineup.Host.ToString() ||
                        f[11] != Lineup.Village(Lineup.Host).ToString())) || !Guid.TryParseExact(f[1], "N", out _) ||
                    !Guid.TryParseExact(f[2], "N", out _) || (id != null && f[1] != id) ||
                    !Valid(f[3]) || !Valid(f[4]) || !Valid(f[5]) || f[6] is not ("1" or "0"))
                    throw new InvalidDataException();
                id = f[1];
                ticket = f[2];
                var team = f[10] == "Blue" ? LanTeam.Blue : LanTeam.Red;
                var lineup = new LanLineup(team, team).WithVillage(team,
                    f[11] == "Shared" ? VillageMode.Shared : VillageMode.Separate);
                if (options.Definition.Conflict(lineup, true) != null) throw new InvalidDataException();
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
            control = null;
            rejecting = admitted = Ready = false;
            Preview = null;
            if (Host)
            {
                if (!Started)
                {
                    if (GuestName != null)
                    {
                        Lineup = new LanLineup(Lineup.Host).WithVillage(Lineup.Host, Lineup.Village(Lineup.Host));
                        Revision++;
                    }
                    GuestName = ticket = peerMap = null;
                    Page = LanPage.Lobby;
                }
                else Page = LanPage.Lost;
            }
            else Page = LanPage.Lost;
            Error = reason;
        }

        public void Tick(double now, Action<string> game = null, Func<string> outgoing = null, Action sent = null)
        {
            if (Started && WithPartner) return;
            if (Page is LanPage.Search or LanPage.Address)
            {
                Discovery.Tick(now);
                return;
            }
            if (Host) Discovery.Tick(now, !Started && !admitted && Lineup.Free ? $"GTD|{Version}|{id}|{Title}|{HostName}" : null);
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
                ArgumentException or InvalidOperationException or OverflowException or IndexOutOfRangeException)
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
