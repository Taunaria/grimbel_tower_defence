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

    [Flags]
    internal enum LanRights { Orders = 1, Control = 2 }

    [Serializable]
    internal sealed class LanSeat
    {
        public CoopSeat Role;
        public LanTeam Team;
        public int Village;
        public string Name;
        public LanRights Rights;
        // Presence is live, never restored from a snapshot.
        [NonSerialized] public bool Connected;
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
        public string Ground;
        public int Walking, Shot;
    }

    // Only the host writes, synchronously on the simulation thread. A successful
    // save is a barrier: the caller may now release control or close the room.
    internal sealed class LanArchive
    {
        const int Schema = 2;
        const int Slots = 5;
        readonly string root, version, title, options;
        readonly LanLineup lineup;
        readonly LanRoom room;
        LanSeat[] seats;
        string binding;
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
            this.room = room;
            NewParty();
        }

        LanSeat[] Roster(LanLineup lineup)
        {
            var list = new List<LanSeat>();
            void Add(CoopSeat role, LanTeam team, string name, string profile)
            {
                if (team != LanTeam.None)
                    list.Add(new LanSeat { Role = role, Team = team, Name = name,
                        Owner = profile, Manager = profile,
                        Rights = role == CoopSeat.Host ? LanRights.Orders | LanRights.Control : LanRights.Orders,
                        Village = (lineup.Allies & role) == 0 ? 0 : 1 });
            }
            Add(CoopSeat.Host, lineup.Host, room.HostName, room.LocalProfile);
            Add(CoopSeat.Guest, lineup.Guest, room.GuestName, room.GuestProfile);
            Add(CoopSeat.Partner, lineup.Computer, lineup.Partner.Name, "AI");
            return list.ToArray();
        }

        public void NewParty()
        {
            seats = Roster(lineup);
            binding = null;
            Party = Guid.NewGuid().ToString("N");
            lastAuto = lastPath = null;
        }

        void RefreshPresence()
        {
            foreach (var seat in seats)
                seat.Connected = seat.Role switch {
                    CoopSeat.Host => room.Host && seat.Manager == room.LocalProfile,
                    CoopSeat.Guest => room.GuestPresent && seat.Manager == room.GuestProfile,
                    _ => false
                };
        }

        public bool CanOrder(CoopSeat role)
        {
            RefreshPresence();
            return Array.Exists(seats,s => s.Role == role && s.Connected && (s.Rights & LanRights.Orders) != 0);
        }

        public static SaveReason Due(long step, MissionPhase before, MissionPhase after)
        {
            var reason = step > 0 && step % (300 * SimulationTime.StepsPerSecond) == 0
                ? SaveReason.Interval : 0;
            if (after != before && (before == MissionPhase.Attack || after == MissionPhase.Victory)) reason |= SaveReason.Wave;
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
            internal string Title, ErrorKey, Checksum;
            internal LanOptions Rules;
            internal LanLineup Lineup;
            internal long Step;
            internal string Binding, PreviousName, PreviousProfile, CandidateName, CandidateProfile;
            public bool NeedsConfirmation => PreviousProfile != CandidateProfile;
        }

        public static bool FileError(Exception e) => e is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException or FormatException or OverflowException;

        LanSave Read(string path, out GameSimulation game, Entry preview = null, string checksum = null)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            int split = text.IndexOf('\n');
            if (split != 44 || Hash(Encoding.UTF8.GetBytes(text.Substring(split+1))) != text.Substring(0,split))
                throw new InvalidDataException("Beschädigter Spielstand");
            if (checksum != null && text.Substring(0,split) != checksum) throw new InvalidDataException();
            var save = decode(text.Substring(split+1));
            if (save == null || save.Schema != Schema || save.GameVersion != version ||
                save.Snapshot?.Version != SimulationSnapshot.CurrentVersion ||
                save.Snapshot.RuleVersion != LastGapMission.Version)
                throw new InvalidDataException("resume.version");
            if (!LanOptions.TryRead(save.Options, out var rules) || save.Snapshot.MapId != LastGap.Id)
                throw new InvalidDataException("resume.map");
            var roster = seats;
            var layout = lineup;
            if (preview != null)
            {
                if (!room.HasMap(rules)) throw new InvalidDataException("resume.map");
                if (!LanRoom.Valid(save.Title) || save.Seats == null || save.Seats.Length is < 2 or > 3 ||
                    save.Seats.Any(s=>s==null)) throw new InvalidDataException();
                var team = save.Seats[0].Team;
                var guest = Array.Find(save.Seats,s=>s.Role==CoopSeat.Guest);
                var bot = Array.Find(save.Seats,s=>s.Role==CoopSeat.Partner);
                layout = new LanLineup(team,guest?.Team ?? LanTeam.None,bot?.Team ?? LanTeam.None,
                    new CoopPartner(save.Strength,save.Style));
                var second = save.Snapshot.Allies;
                if (save.Snapshot.Construction?.Separate == true)
                    layout = second == CoopOrders.DefaultAllies && layout.Count(team)==2
                        ? layout.WithVillage(team,VillageMode.Separate)
                        : layout.WithAssignment(new VillageAssignment(layout.Members & ~second,second));
                if (rules.Definition.Conflict(layout,guest!=null)!=null) throw new InvalidDataException();
                roster = Roster(layout);
                preview.Rules = rules;
                preview.Lineup = layout;
                preview.Step = save.Snapshot.Step;
                preview.Title = save.Title;
                preview.Checksum = text.Substring(0,split);
            }
            if ((preview == null && save.Options != options) ||
                save.Strength != layout.Partner.Strength || save.Style != layout.Partner.Style ||
                save.Seats?.Length != roster.Length || !Guid.TryParseExact(save.Id,"N",out _) ||
                !Guid.TryParseExact(save.Party,"N",out _) || save.Number <= 0 ||
                save.UtcTicks <= 0 || save.UtcTicks > DateTime.MaxValue.Ticks ||
                string.IsNullOrWhiteSpace(save.Name) || save.Name.Length > 24 ||
                save.Snapshot.Mission?.Rules?.BuildSeconds != rules.BuildSeconds ||
                save.Snapshot.Mission.Rules.ThawStep != 0 || save.Snapshot.Allies != layout.Allies ||
                save.Snapshot.Construction?.Separate != layout.Separate)
                throw new InvalidDataException("Version, Karte oder Regeln passen nicht");
            for (int i=0; i<roster.Length; i++)
            {
                var slot = save.Seats[i];
                if (slot == null || slot.Role != roster[i].Role || slot.Team != roster[i].Team ||
                    slot.Village != roster[i].Village || slot.Rights != roster[i].Rights ||
                    !string.IsNullOrEmpty(slot.Substitute) ||
                    (slot.Role == CoopSeat.Guest
                        ? !ProfileId(slot.Owner) || !ProfileId(slot.Manager) || slot.Owner == room.LocalProfile ||
                          slot.Manager == room.LocalProfile || !LanRoom.Valid(slot.Name)
                        : slot.Owner != roster[i].Owner || slot.Manager != roster[i].Manager))
                    throw new InvalidDataException("Andere Besetzung oder Dorfwahl");
            }
#if GTD_G7
            game = MissionEarth.RestoreLan(save.Snapshot,save.Ground);
#else
            game = GameSimulation.Restore(save.Snapshot, LastGapMission.Version);
#endif
            return save;
        }

        static bool ProfileId(string id) => id?.Length == 64 && id.All(Uri.IsHexDigit);

        // A party has a single authoritative guest binding outside its rotating
        // snapshots. Missing or corrupt records must never revive an old manager.
        string BindingPath(string party) => Path.Combine(root,party,"guest.binding");

        string Resolve(LanSave save)
        {
            var guest = Array.Find(save.Seats,s => s.Role == CoopSeat.Guest);
            if (guest == null) return null;
            string record = File.ReadAllText(BindingPath(save.Party));
            string[] fields = record.Split('|');
            if (fields.Length != 7 || fields[0] != save.Party || fields[1] != room.LocalProfile ||
                fields[2] != guest.Owner || !ProfileId(fields[3]) || fields[3] == room.LocalProfile ||
                !LanRoom.Valid(fields[4]) || !Guid.TryParseExact(fields[5],"N",out _) ||
                fields[6] != Hash(Encoding.UTF8.GetBytes(string.Join("|",fields,0,6))))
                throw new InvalidDataException("Invalid guest binding");
            guest.Manager = fields[3];
            guest.Name = fields[4];
            return record;
        }

        string Bind(string party, LanSeat guest, string expected)
        {
            string data = string.Join("|",party,room.LocalProfile,guest.Owner,guest.Manager,guest.Name,
                Guid.NewGuid().ToString("N"));
            return WriteRecord(BindingPath(party),data,expected);
        }

        // Personal credit belongs to the participants at the first victory.
        // Replaying an older save or replacing a profile must not issue it again.
        void RecordVictory(string directory)
        {
            string target = Path.Combine(directory,"victory.credit");
            if (File.Exists(target)) return;
            RefreshPresence();
            string participants = string.Join("|",seats.Where(s=>s.Connected).Select(s=>s.Role+"="+s.Manager));
            WriteRecord(target,Party+"|"+participants,null);
        }

        static string WriteRecord(string target,string data,string expected)
        {
            string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string record = data + "|" + Hash(Encoding.UTF8.GetBytes(data));
            try
            {
                using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    var bytes = Encoding.UTF8.GetBytes(record);
                    stream.Write(bytes,0,bytes.Length);
                    stream.Flush(true);
                }
                if (File.ReadAllText(temp) != record) throw new InvalidDataException();
                if (expected == null) File.Move(temp,target);
                else
                {
                    if (File.ReadAllText(target) != expected) throw new InvalidDataException();
                    File.Replace(temp,target,null);
                }
                return record;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // Try each candidate independently. A torn or newer file cannot hide the
        // previous good save. Never fall back silently or load by display name.
        List<Entry> Scan(string directory, out int skipped, bool browse = false)
        {
            var found = new List<Entry>();
            skipped = 0;
            foreach (string path in Directory.EnumerateFiles(directory, "*.gtd"))
            {
                try
                {
                    var entry = new Entry();
                    var s = Read(path, out _, browse ? entry : null);
                    if (s.Party != Path.GetFileName(directory)) throw new InvalidDataException();
                    var current = Resolve(s);
                    var guest = Array.Find(s.Seats,seat => seat.Role == CoopSeat.Guest);
                    entry.Binding = current;
                    entry.PreviousName = guest?.Name;
                    entry.PreviousProfile = guest?.Manager;
                    entry.CandidateName = room.GuestName;
                    entry.CandidateProfile = guest == null ? null : room.GuestProfile;
                    entry.Path = path;
                    entry.Party = s.Party;
                    entry.Number = s.Number;
                    entry.Id = s.Id;
                    entry.Time = s.UtcTicks;
                    entry.Name = s.Name;
                    entry.Reason = s.Reason;
                    entry.Wave = s.Snapshot.Mission.Wave;
                    found.Add(entry);
                }
                catch (Exception ex) when (FileError(ex))
                {
                    skipped++;
                    if (browse) found.Add(new Entry { Party=Path.GetFileName(directory), Path=path,
                        ErrorKey=ex is InvalidDataException && ex.Message is ("resume.version" or "resume.map")
                            ? ex.Message : "resume.invalid" });
                }
            }
            return found;
        }

        // One group per party, newest valid save first. Keep unreadable rows visible.
        internal Entry[][] Parties() => ListEntries(out _,null,true)
            .GroupBy(e=>e.Party).Select(group=>group.ToArray()).ToArray();

        public Entry[] Choices(out int skipped, string preferred = null) =>
            ListEntries(out skipped,preferred ?? Party,false);

        Entry[] ListEntries(out int skipped, string preferred, bool browse)
        {
            skipped = 0;
            var list = new List<Entry>();
            if (Directory.Exists(root))
                foreach (string directory in Directory.EnumerateDirectories(root))
                {
                    if (!Guid.TryParseExact(Path.GetFileName(directory),"N",out _)) continue;
                    list.AddRange(Scan(directory, out int bad,browse));
                    skipped += bad;
                }
            return list.OrderByDescending(e => e.Party == preferred)
                .ThenByDescending(e => e.Time).ThenByDescending(e => e.Number).ToArray();
        }

        internal LanArchive ForLobby() => new(root,version,room,encode,decode,write);

        internal void CheckSelection(Entry entry)
        {
            var save = Read(entry.Path,out _,checksum:entry.Checksum);
            if (save.Id != entry.Id || save.Party != entry.Party || Resolve(save) != entry.Binding)
                throw new InvalidDataException();
        }

        public LanSave Load(Entry entry, out GameSimulation game, bool confirmReplacement = false)
        {
            var saved = Read(entry.Path, out var restored,checksum:entry.Checksum);
            if (saved.Id != entry.Id || saved.Party != entry.Party)
                throw new InvalidDataException("Spielstand wurde ersetzt");
            var current = Resolve(saved);
            if (current != entry.Binding) throw new InvalidDataException("Guest binding changed");
            var guest = Array.Find(saved.Seats,s => s.Role == CoopSeat.Guest);
            if (guest != null)
            {
                if (!room.GuestPresent || room.GuestProfile != entry.CandidateProfile ||
                    room.GuestName != entry.CandidateName || guest.Manager != entry.PreviousProfile)
                    throw new InvalidDataException("Guest changed");
                if (guest.Manager != room.GuestProfile && !confirmReplacement)
                    throw new InvalidDataException("Reserved seat");
                guest.Name = room.GuestName;
                if (guest.Manager != room.GuestProfile)
                {
                    guest.Manager = room.GuestProfile;
                    current = Bind(saved.Party,guest,current);
                }
            }
            binding = current;
            seats = saved.Seats;
            game = restored;
            RefreshPresence();
            Party = saved.Party;
            lastAuto = lastPath = null;
            return saved;
        }

        public void Save(SimulationSnapshot snapshot, int walking, int shot, SaveReason reason, string name = null, string ground = null)
        {
            bool auto = reason != SaveReason.Manual;
            if (!auto && (string.IsNullOrWhiteSpace(name) || name.Length > 24))
                throw new ArgumentException("Bitte einen Namen eingeben.");
            var save = new LanSave { Schema=Schema, GameVersion=version, Party=Party, Title=title,
                Options=options, Seats=seats, Strength=lineup.Partner.Strength, Style=lineup.Partner.Style,
                Snapshot=snapshot, Ground=ground, Walking=walking, Shot=shot };
            // Include pending commands and pause changes, even within the same step.
            string fingerprint = auto ? Hash(Encoding.UTF8.GetBytes(encode(save))) : null;
            if (auto && fingerprint == lastAuto && File.Exists(lastPath))
            {
                try { Read(lastPath, out _); return; }
                catch (Exception ex) when (FileError(ex)) { }
            }

            var directory = Directory.CreateDirectory(Path.Combine(root, Party)).FullName;
            var guest = Array.Find(seats,s => s.Role == CoopSeat.Guest);
            if (guest != null)
            {
                if (binding == null) binding = Bind(Party,guest,null);
                else if (File.ReadAllText(BindingPath(Party)) != binding) throw new InvalidDataException();
            }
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
                if (snapshot.Mission.Phase == MissionPhase.Victory) RecordVictory(directory);
                if (auto) { lastAuto=fingerprint; lastPath=target; }
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
