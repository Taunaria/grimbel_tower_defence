using System;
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
        public const string Mission = "Die letzte Lücke";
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
        public bool Ready { get; private set; }
        public bool Started { get; private set; }
        public bool Online => admitted && Page == LanPage.Playing;
        public bool CanStart => Host && Page == LanPage.Lobby && admitted && Ready;
        public LanDiscovery Discovery { get; private set; }
        public double SearchSince { get; private set; }
        public double ChangedAt { get; private set; } = double.NegativeInfinity;
        public string Address { get; private set; } = "";
        string id, ticket, control;
        bool admitted, rejecting;
        double deadline, heartbeat;
        CoopLink link;

        public LanRoom(string version) => Version = "2-" + version;
        public static bool Valid(string s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 24 &&
            s.All(c => char.IsLetterOrDigit(c) || " ._'-".Contains(c));

        public void Menu()
        {
            Dispose();
            Host = Ready = Started = admitted = rejecting = false;
            ticket = id = control = Error = HostName = GuestName = null;
            ChangedAt = double.NegativeInfinity;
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
                Page = LanPage.Lobby;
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
                control = $"JOIN|{Version}|{id}|{ticket}|{Alias ?? "Kesselfreund"}";
            }
            catch (SocketException) { Disconnect(Missing); }
        }

        string Status() => $"ROOM|{id}|{ticket}|{Title}|{HostName}|{GuestName}|{(Ready ? 1 : 0)}";

        public void Toggle()
        {
            if (!Host && Page == LanPage.Lobby && admitted)
                control = Ready ? "WAIT" : "READY";
        }

        public void Start()
        {
            if (!CanStart) return;
            Started = true;
            Page = LanPage.Playing;
            control = "PLAY";
        }

        void SetReady(bool value, double now)
        {
            if (value != Ready) ChangedAt = now;
            Ready = value;
        }

        void Admit(string frame, double now)
        {
            var f = frame.Split('|');
            if (f.Length != 5 || f[0] != "JOIN" || !Valid(f[4])) throw new InvalidDataException();
            if (f[1] != Version) control = "VERSION";
            else if (f[2] != "" && f[2] != id) control = "GONE";
            else if (Started && f[3] != ticket) control = "FULL";
            else
            {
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
            if (!Host && frame == "PLAY" && (admitted || ticket != null))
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
            if (Host && frame is "READY" or "WAIT")
            {
                if (Started) return; // A toggle already in transit when the host started.
                SetReady(frame == "READY", now);
                control = Status();
                return;
            }
            if (!Host && !Started && frame.StartsWith("ROOM|", StringComparison.Ordinal))
            {
                var f = frame.Split('|');
                if (f.Length != 7 || !Guid.TryParseExact(f[1], "N", out _) ||
                    !Guid.TryParseExact(f[2], "N", out _) || (id != null && f[1] != id) ||
                    !Valid(f[3]) || !Valid(f[4]) || !Valid(f[5]) || f[6] is not ("1" or "0"))
                    throw new InvalidDataException();
                id = f[1];
                ticket = f[2];
                Title = f[3];
                HostName = f[4];
                GuestName = f[5];
                SetReady(f[6] == "1", now);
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
            if (Host)
            {
                if (!Started) { GuestName = ticket = null; Page = LanPage.Lobby; }
                else Page = LanPage.Lost;
            }
            else Page = LanPage.Lost;
            Error = reason;
        }

        public void Tick(double now, Action<string> game = null, Func<string> outgoing = null, Action sent = null)
        {
            if (Page is LanPage.Search or LanPage.Address)
            {
                Discovery.Tick(now);
                return;
            }
            if (Host) Discovery.Tick(now, !Started && !admitted ? $"GTD|{Version}|{id}|{Title}|{HostName}" : null);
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
