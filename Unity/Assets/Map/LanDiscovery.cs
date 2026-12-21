using static Grimbel.Map.Words;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Grimbel.Map
{
    // One directed broadcast per attached IPv4 LAN. Never resolve a supplied host name or
    // connect to an address from the payload. Only the source of the reply can be selected.
    internal sealed class LanDiscovery : IDisposable
    {
        const int Port = 24763;
        const string Probe = "GTD?1";
        readonly List<(IPAddress ip, byte[] mask)> networks = new();
        readonly bool hosting;
        UdpClient socket;
        double next;
        string warning;
        public string Warning => warning==null ? null : T(warning);
        public string Address => networks.Count == 0 ? T("lanDiscovery.no.lan.found") :
            string.Join("  ·  ", networks.Select(n => n.ip.ToString()));

        internal sealed class Entry
        {
            public string Id, Title, Host, Version;
            public IPAddress Address;
            public double Seen;
            public bool Reserved;
        }

        public readonly List<Entry> Games = new();
        public int Discoveries { get; private set; }
        public double FoundAt { get; private set; } = double.NegativeInfinity;

        public LanDiscovery(bool host)
        {
            hosting = host;
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up ||
                        adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                    foreach (var item in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (item.Address.AddressFamily != AddressFamily.InterNetwork || item.IPv4Mask == null) continue;
                        var mask = item.IPv4Mask.GetAddressBytes();
                        if (mask[0] == 255 && mask[3] < 254) networks.Add((item.Address, mask));
                    }
                }
                socket = new UdpClient(host ? Port : 0) { EnableBroadcast = true };
            }
            catch (Exception ex) when (ex is SocketException or NetworkInformationException or PlatformNotSupportedException)
            {
                warning = "lanDiscovery.search.unavailable.connect.by.address";
            }
        }

        public bool Local(IPAddress address)
        {
            if (address.AddressFamily != AddressFamily.InterNetwork) return false;
            if (IPAddress.IsLoopback(address)) return true;
            var bytes = address.GetAddressBytes();
            if (bytes[0] == 0 || bytes[0] >= 224) return false;
            foreach (var (ip, mask) in networks)
            {
                var ours = ip.GetAddressBytes();
                bool match = true, broadcast = true, network = true;
                for (int i = 0; i < 4; i++)
                {
                    match &= ((bytes[i] ^ ours[i]) & mask[i]) == 0;
                    broadcast &= (bytes[i] | mask[i]) == 255;
                    network &= (bytes[i] & ~mask[i]) == 0;
                }
                if (match && !broadcast && !network) return true;
            }
            return false;
        }

        public void Observe(string message, IPAddress source, double now)
        {
            var fields = message.Split('|');
            if (fields.Length != 5 && (fields.Length != 6 || fields[5] != "reserved") || fields[0] != "GTD" || fields[1].Length > 80 ||
                !Guid.TryParseExact(fields[2], "N", out _) || !LanRoom.Valid(fields[3]) ||
                !LanRoom.Valid(fields[4]) || !Local(source)) return;
            var entry = Games.Find(g => g.Id == fields[2]);
            if (entry == null)
            {
                if (Games.Count >= 64) return;
                entry = new Entry { Id = fields[2], Address = source };
                Games.Add(entry);
                FoundAt = now;
                Discoveries++;
            }
            entry.Seen = now;
            entry.Reserved = fields.Length == 6;
            entry.Version = fields[1];
            entry.Title = fields[3];
            entry.Host = fields[4];
        }

        void Send(string message, IPEndPoint target)
        {
            var bytes = Encoding.UTF8.GetBytes(message);
            socket.Send(bytes, bytes.Length, target);
        }

        public void Tick(double now, string offer = null)
        {
            Games.RemoveAll(g => now - g.Seen > 4);
            if (socket == null) return;
            try
            {
                if (!hosting && now >= next)
                {
                    next = now + 1;
                    foreach (var (ip, mask) in networks)
                    {
                        var bytes = ip.GetAddressBytes();
                        for (int i = 0; i < 4; i++) bytes[i] |= (byte)~mask[i];
                        try { Send(Probe, new IPEndPoint(new IPAddress(bytes), Port)); }
                        catch (SocketException) { warning = "lanDiscovery.limited.search.try.entering.the"; }
                    }
                }
                for (int i = 0; i < 16 && socket.Available > 0; i++)
                {
                    IPEndPoint source = null;
                    var bytes = socket.Receive(ref source);
                    if (bytes.Length > 512 || !Local(source.Address)) continue;
                    string msg = Encoding.UTF8.GetString(bytes);
                    if (!hosting) Observe(msg, source.Address, now);
                    else if (offer != null && msg == Probe) Send(offer, source);
                }
            }
            catch (SocketException) { warning = "lanDiscovery.limited.search.try.entering.the"; }
        }

        public void Dispose() => socket?.Dispose();
    }
}
