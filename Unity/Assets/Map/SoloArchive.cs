using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Grimbel.Simulation;

namespace Grimbel.Map
{
    // Local cosmetics never select or replace the machine's LAN credentials.
    internal sealed class SoloArchive
    {
        internal sealed class Profile
        {
            public readonly string Id, Name;
            public readonly int Figure;
            public Profile(string id,string name,int figure)
            {
                if (!ValidId(id) || !ValidName(name) || (uint)figure>=3) throw new InvalidDataException();
                Id=id;
                Name=name;
                Figure=figure;
            }
        }

        public static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) && name.Length<=16 &&
            name.All(c=>char.IsLetterOrDigit(c) || c==' ' || c=='-' || c=='\'');

        static bool ValidId(string id) => Guid.TryParseExact(id,"N",out _);
        static string NewId() => Guid.NewGuid().ToString("N");
        readonly string root;
        readonly ITerrainOrders validation;
        readonly Func<SimulationSnapshot,string> encode;
        readonly Func<string,SimulationSnapshot> decode;
        string Roster => Path.Combine(root,"profiles.txt");
        readonly List<Profile> profiles=new();
        public IReadOnlyList<Profile> Profiles => profiles;
        public Profile Active { get; private set; }

        public SoloArchive(string root,Func<SimulationSnapshot,string> encode,Func<string,SimulationSnapshot> decode,
            ITerrainOrders validation=null)
        {
            this.validation=validation;
            this.root=root;
            this.encode=encode;
            this.decode=decode;
            string[] rows;
            try { rows=File.ReadAllLines(Roster); }
            catch (FileNotFoundException) { return; }
            catch (DirectoryNotFoundException) { return; }
            foreach (var row in rows.Skip(1))
            {
                var fields=row.Split('|');
                if (fields.Length!=3 || !int.TryParse(fields[1],out int figure) || profiles.Any(p=>p.Id==fields[0]))
                    throw new InvalidDataException();
                profiles.Add(new Profile(fields[0],fields[2],figure));
            }
            Active=profiles.Find(p=>p.Id==rows[0]) ?? throw new InvalidDataException();
        }

        // Publish the active ID and its appearance together. A failed write leaves the draft uncommitted.
        public void Apply(int index,string name,int figure)
        {
            var profile=new Profile(index==profiles.Count ? NewId() : profiles[index].Id,name.Trim(),figure);
            var next=new List<Profile>(profiles);
            if (index==next.Count) next.Add(profile);
            else next[index]=profile;
            Directory.CreateDirectory(root);
            string temp=Roster+"."+NewId();
            try
            {
                File.WriteAllLines(temp,new[]{profile.Id}.Concat(next.Select(p=>p.Id+"|"+p.Figure+"|"+p.Name)));
                if (File.Exists(Roster)) File.Replace(temp,Roster,null);
                else File.Move(temp,Roster);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            profiles.Clear();
            profiles.AddRange(next);
            Active=profile;
        }

        public sealed class Entry
        {
            public readonly string Owner, Party, Id;
            public readonly DateTime Utc;
            public bool Broken;
            public int Wave;
            public Entry(string owner,string party,DateTime utc)
            {
                if (!ValidId(party) || !ValidId(owner)) throw new InvalidDataException();
                Owner=owner;
                Party=party;
                Utc=utc;
                Id=utc.Ticks.ToString(CultureInfo.InvariantCulture);
            }
        }

        public static bool FileError(Exception ex) => ex is IOException or InvalidDataException or
            UnauthorizedAccessException or ArgumentException or FormatException or OverflowException;

        string Folder(Entry entry)
        {
            if (entry.Owner!=Active?.Id) throw new InvalidDataException();
            return Path.Combine(root,entry.Owner,entry.Party,entry.Id);
        }

        static string Digest(Entry entry,byte[] content)
        {
            using var sha=SHA256.Create();
            byte[] prefix=Encoding.UTF8.GetBytes(entry.Owner+"/"+entry.Party+"/"+entry.Id+"/");
            sha.TransformBlock(prefix,0,prefix.Length,prefix,0);
            sha.TransformFinalBlock(content,0,content.Length);
            return Convert.ToBase64String(sha.Hash);
        }

        GameSimulation Restore(string json)
        {
            var snapshot=decode(json);
            if (snapshot?.Mission?.Rules?.ThawStep!=0 || snapshot.Construction?.Separate!=false ||
                snapshot.Allies!=CoopSeat.None || snapshot.MapId!=LastGap.Id)
                throw new InvalidDataException();
            return GameSimulation.Restore(snapshot,LastGapMission.Version,validation);
        }

        // The json is an unmodified SimulationSnapshot. Publish only a complete directory.
        public Entry Save(string party,SimulationSnapshot snapshot,byte[] preview)
        {
            var entry=new Entry(Active?.Id,party,DateTime.UtcNow);
            string json=encode(snapshot);
            entry.Wave=Restore(json).Mission.Wave;
            byte[] bytes=Encoding.UTF8.GetBytes(json);
            string target=Folder(entry);
            string temp=target+".pending-"+NewId();
            Directory.CreateDirectory(temp);
            try
            {
                File.WriteAllBytes(Path.Combine(temp,"game.json"),bytes);
                File.WriteAllBytes(Path.Combine(temp,"preview.jpg"),preview);
                File.WriteAllLines(Path.Combine(temp,"checksums"),new[]{Digest(entry,bytes),Digest(entry,preview)});
                Directory.Move(temp,target);
            }
            finally { if (Directory.Exists(temp)) Directory.Delete(temp,true); }
            return entry;
        }

        byte[] Read(Entry entry,bool picture)
        {
            string path=Folder(entry);
            var sums=File.ReadAllLines(Path.Combine(path,"checksums"));
            var data=File.ReadAllBytes(Path.Combine(path,picture ? "preview.jpg" : "game.json"));
            if (sums.Length!=2 || sums[picture ? 1 : 0]!=Digest(entry,data)) throw new InvalidDataException();
            return data;
        }

        public byte[] Picture(Entry entry) => Read(entry,true);
        public GameSimulation Load(Entry entry) => Restore(Encoding.UTF8.GetString(Read(entry,false)));

        public Entry[] List()
        {
            if (Active==null) return Array.Empty<Entry>();
            var result=new List<Entry>();
            string path=Path.Combine(root,Active.Id);
            if (!Directory.Exists(path)) return Array.Empty<Entry>();
            foreach (string folder in Directory.EnumerateDirectories(path))
            {
                string party=Path.GetFileName(folder);
                if (!ValidId(party)) continue;
                foreach (string dir in Directory.EnumerateDirectories(folder))
                {
                    if (!long.TryParse(Path.GetFileName(dir),NumberStyles.None,CultureInfo.InvariantCulture,out long ticks)
                        || ticks>DateTime.MaxValue.Ticks) continue;
                    var entry=new Entry(Active.Id,party,new DateTime(ticks,DateTimeKind.Utc));
                    if (entry.Id!=Path.GetFileName(dir)) continue;
                    try { entry.Wave=Load(entry).Mission.Wave; }
                    catch (Exception ex) when (FileError(ex)) { entry.Broken=true; }
                    result.Add(entry);
                }
            }
            return result.OrderByDescending(e=>e.Utc).ToArray();
        }
    }
}
