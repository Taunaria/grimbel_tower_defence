using static Grimbel.Map.Words;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Grimbel.Simulation;

namespace Grimbel.Map
{
    [Flags]
    internal enum SaveReason { Manual = 0, Interval = 1, Wave = 2, Control = 4, Exit = 8 }

    [Serializable]
    internal sealed class LanSeat
    {
        public CoopSeat Role;
        public LanTeam Team;
        public int Village;
        public string Name;
        // Reserved for profile binding and agreed substitutions. Never store admission tickets.
        public string Owner = "", Manager = "", Substitute = "";
    }

    [Serializable]
    internal sealed class LanSave
    {
        public int Schema;
        public string GameVersion, Party, Id, Name, Title, Options;
        public long Number, UtcTicks;
        public SaveReason Reason;
        public LanSeat[] Seats;
        public PartnerStrength Strength;
        public PartnerStyle Style;
        public SimulationSnapshot Snapshot;
        public int Walking, Shot;
    }

    // Only the host writes, synchronously on the simulation thread. A successful
    // save is a barrier: the caller may now release control or close the room.
    internal sealed class LanArchive
    {
        const int Schema = 1;
        const int Slots = 5;
        readonly string root, version, title, options;
        readonly LanLineup lineup;
        readonly LanSeat[] seats;
        readonly Func<LanSave,string> encode;
        readonly Func<string,LanSave> decode;
        readonly Action<Stream,byte[]> write;
        string lastAuto, lastPath;
        public string Party { get; private set; }

        public LanArchive(string root, string version, LanRoom room, Func<LanSave,string> encode,
            Func<string,LanSave> decode, Action<Stream,byte[]> write = null)
        {
            this.root = root;
            this.version = version;
            this.encode = encode;
            this.decode = decode;
            this.write = write ?? ((stream, bytes) => stream.Write(bytes, 0, bytes.Length));
            title = room.Title;
            options = room.Options.Encode();
            lineup = room.Lineup;
            var list = new List<LanSeat>();
            void Add(CoopSeat role, LanTeam team, string name)
            {
                if (team != LanTeam.None)
                    list.Add(new LanSeat { Role = role, Team = team, Name = name,
                        Village = (lineup.Allies & role) == 0 ? 0 : 1 });
            }
            Add(CoopSeat.Host, lineup.Host, room.HostName);
            Add(CoopSeat.Guest, lineup.Guest, room.GuestName);
            Add(CoopSeat.Partner, lineup.Computer, lineup.Partner.Name);
            seats = list.ToArray();
            NewParty();
        }

        public void NewParty()
        {
            Party = Guid.NewGuid().ToString("N");
            lastAuto = lastPath = null;
        }

        public static SaveReason Due(long step, MissionPhase before, MissionPhase after)
        {
            var reason = step > 0 && step % (300 * SimulationTime.StepsPerSecond) == 0
                ? SaveReason.Interval : 0;
            if (before == MissionPhase.Attack && after != before) reason |= SaveReason.Wave;
            return reason;
        }

        static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(bytes));
        }

        public sealed class Entry
        {
            public string Path, Party, Name;
            public SaveReason Reason;
            public int Wave;
            public string Label => T("save.row", ("name", Reason==SaveReason.Manual ? Name : T("save.auto")),
                ("time", new DateTime(Time,DateTimeKind.Utc).ToLocalTime()), ("wave", Wave),
                ("party", Party.Substring(0,6)), ("number", Number));
            public long Number, Time;
            public string Id;
        }

        public static bool FileError(Exception e) => e is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException or FormatException or OverflowException;

        LanSave Read(string path, out GameSimulation game)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            int split = text.IndexOf('\n');
            if (split != 44 || Hash(Encoding.UTF8.GetBytes(text.Substring(split+1))) != text.Substring(0,split))
                throw new InvalidDataException("Beschädigter Spielstand");
            var save = decode(text.Substring(split+1));
            if (save == null || save.Schema != Schema || save.GameVersion != version ||
                save.Options != options || save.Strength != lineup.Partner.Strength || save.Style != lineup.Partner.Style ||
                save.Seats?.Length != seats.Length || !Guid.TryParseExact(save.Id,"N",out _) ||
                !Guid.TryParseExact(save.Party,"N",out _) || save.Number <= 0 ||
                string.IsNullOrWhiteSpace(save.Name) || save.Name.Length > 24 ||
                !LanOptions.TryRead(save.Options, out var rules) ||
                save.Snapshot?.Mission?.Rules?.BuildSeconds != rules.BuildSeconds ||
                save.Snapshot.Mission.Rules.ThawStep != 0 || save.Snapshot.Allies != lineup.Allies ||
                save.Snapshot.Construction?.Separate != lineup.Separate)
                throw new InvalidDataException("Version, Karte oder Regeln passen nicht");
            for (int i=0; i<seats.Length; i++)
            {
                var slot = save.Seats[i];
                if (slot == null || slot.Role != seats[i].Role || slot.Team != seats[i].Team ||
                    slot.Village != seats[i].Village)
                    throw new InvalidDataException("Andere Besetzung oder Dorfwahl");
            }
            game = GameSimulation.Restore(save.Snapshot, LastGapMission.Version);
            return save;
        }

        // Try each candidate independently. A torn or newer file cannot hide the
        // previous good save. Never fall back silently or load by display name.
        List<Entry> Scan(string directory, out int skipped)
        {
            var found = new List<Entry>();
            skipped = 0;
            foreach (string path in Directory.EnumerateFiles(directory, "*.gtd"))
            {
                try
                {
                    var s = Read(path, out _);
                    if (s.Party != Path.GetFileName(directory)) throw new InvalidDataException();
                    found.Add(new Entry { Path=path, Party=s.Party, Number=s.Number, Id=s.Id, Time=s.UtcTicks,
                        Name=s.Name, Reason=s.Reason, Wave=s.Snapshot.Mission.Wave });
                }
                catch (Exception ex) when (FileError(ex)) { skipped++; }
            }
            return found;
        }

        public Entry[] Choices(out int skipped, string preferred = null)
        {
            skipped = 0;
            var list = new List<Entry>();
            if (Directory.Exists(root))
                foreach (string directory in Directory.EnumerateDirectories(root))
                {
                    if (!Guid.TryParseExact(Path.GetFileName(directory),"N",out _)) continue;
                    list.AddRange(Scan(directory, out int bad));
                    skipped += bad;
                }
            return list.OrderByDescending(e => e.Party == (preferred ?? Party))
                .ThenByDescending(e => e.Time).ThenByDescending(e => e.Number).ToArray();
        }

        public LanSave Load(Entry entry, out GameSimulation game)
        {
            var saved = Read(entry.Path, out game);
            if (saved.Id != entry.Id || saved.Party != entry.Party)
                throw new InvalidDataException("Spielstand wurde ersetzt");
            Party = saved.Party;
            lastAuto = lastPath = null;
            return saved;
        }

        public void Save(SimulationSnapshot snapshot, int walking, int shot, SaveReason reason, string name = null)
        {
            bool auto = reason != SaveReason.Manual;
            if (!auto && (string.IsNullOrWhiteSpace(name) || name.Length > 24))
                throw new ArgumentException("Bitte einen Namen eingeben.");
            var save = new LanSave { Schema=Schema, GameVersion=version, Party=Party, Title=title,
                Options=options, Seats=seats, Strength=lineup.Partner.Strength, Style=lineup.Partner.Style,
                Snapshot=snapshot, Walking=walking, Shot=shot };
            // Include pending commands and pause changes, even within the same step.
            string fingerprint = auto ? Hash(Encoding.UTF8.GetBytes(encode(save))) : null;
            if (auto && fingerprint == lastAuto && File.Exists(lastPath))
            {
                try { Read(lastPath, out _); return; }
                catch (Exception ex) when (FileError(ex)) { }
            }

            var directory = Directory.CreateDirectory(Path.Combine(root, Party)).FullName;
            var entries = Scan(directory, out _);
            save.Id = Guid.NewGuid().ToString("N");
            save.Number = checked(entries.Select(e=>e.Number).DefaultIfEmpty().Max()+1);
            save.UtcTicks = DateTime.UtcNow.Ticks;
            save.Reason = reason;
            save.Name = auto ? "auto" : name.Trim();
            string target = Path.Combine(directory, save.Id+".gtd");
            if (auto)
            {
                var slots = Enumerable.Range(1,Slots).Select(i=>Path.Combine(directory,$"auto-{i}.gtd"));
                target = slots.OrderBy(p=>entries.Find(e=>e.Path==p)?.Number ?? 0).First();
            }
            string temp = Path.Combine(directory, save.Id+".tmp");
            byte[] data = Encoding.UTF8.GetBytes(encode(save));
            string checksum = Hash(data);
            try
            {
                using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    byte[] header = Encoding.ASCII.GetBytes(checksum+"\n");
                    stream.Write(header,0,header.Length);
                    write(stream,data);
                    stream.Flush(true);
                }
                var verified = Read(temp, out _);
                if (verified.Id != save.Id || verified.Party != Party)
                    throw new InvalidDataException("Schreibprüfung fehlgeschlagen");
                if (auto && File.Exists(target)) File.Replace(temp,target,null);
                else File.Move(temp,target);
                if (auto) { lastAuto=fingerprint; lastPath=target; }
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
