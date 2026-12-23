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
            Publish(Roster,temp=>File.WriteAllLines(temp,new[]{profile.Id}.Concat(next.Select(p=>p.Id+"|"+p.Figure+"|"+p.Name))),
                File.Exists(Roster));
            profiles.Clear();
            profiles.AddRange(next);
            Active=profile;
        }

        static void Publish(string target,Action<string> write,bool replace)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string temp=target+"."+NewId();
            try
            {
                write(temp);
                if (replace) File.Replace(temp,target,null);
                else File.Move(temp,target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // One campaign per profile. Keep the existing HomeVillage payload and bind its
        // checksum to the immutable profile ID. No party ID or mission preview is involved.
        internal sealed class Campaign
        {
            readonly SoloArchive archive;
            readonly string owner, path;
            readonly Func<HomeVillage,string> serialize;
            readonly Func<string,HomeVillage> deserialize;
            readonly string[] seals;
            byte[] original;
            public GameSimulation Game { get; }
            public int SealCount => seals.Length;

            public Campaign(SoloArchive archive,Func<HomeVillage,string> serialize,Func<string,HomeVillage> deserialize)
            {
                this.archive=archive;
                this.serialize=serialize;
                this.deserialize=deserialize;
                owner=archive.Active?.Id ?? throw new InvalidDataException();
                path=Path.Combine(archive.root,owner,"campaign.home");
                try { original=File.ReadAllBytes(path); }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                if (original==null)
                {
                    Game=HomeVillage.Create();
                    seals=Array.Empty<string>();
                    Save();
                    return;
                }
                var home=ReadPayload(owner,original,deserialize);
                Game=HomeVillage.RestoreSerialized(home);
                seals=home.Seals;
            }

            internal static int? Preview(SoloArchive archive,Func<string,HomeVillage> deserialize)
            {
                var owner=archive.Active?.Id;
                if (owner==null) return null;
                byte[] bytes;
                try { bytes=File.ReadAllBytes(Path.Combine(archive.root,owner,"campaign.home")); }
                catch (FileNotFoundException) { return null; }
                catch (DirectoryNotFoundException) { return null; }
                var home=ReadPayload(owner,bytes,deserialize);
                HomeVillage.RestoreSerialized(home);
                return home.Seals.Length;
            }

            static HomeVillage ReadPayload(string owner,byte[] original,Func<string,HomeVillage> deserialize)
            {
                int split=Array.IndexOf(original,(byte)'\n');
                if (split<0) throw new InvalidDataException();
                var payload=original.Skip(split+1).ToArray();
                if (Encoding.ASCII.GetString(original,0,split)!=Digest(owner+"/campaign/",payload)) throw new InvalidDataException();
                return deserialize(Encoding.UTF8.GetString(payload));
            }

            string Checksum(byte[] bytes) => Digest(owner+"/campaign/",bytes);

            public void Save()
            {
                if (archive.Active?.Id!=owner) throw new InvalidDataException();
                string json=serialize(HomeVillage.Capture(Game,seals));
                HomeVillage.RestoreSerialized(deserialize(json));
                byte[] next=Encoding.UTF8.GetBytes(Checksum(Encoding.UTF8.GetBytes(json))+"\n"+json);
                Publish(path,temp=>{
                    File.WriteAllBytes(temp,next);
                    // Never replace a deleted, damaged or externally changed village.
                    if (original!=null && !File.ReadAllBytes(path).SequenceEqual(original))
                        throw new InvalidDataException();
                },original!=null);
                original=next;
            }
        }

        string CampaignProgressPath(Profile owner) => Path.Combine(root, owner.Id, "campaign.progress");

        public CampaignProgress ReadCampaignProgress()
        {
            var owner = Active ?? throw new InvalidDataException("No active profile.");
            return ReadCampaignProgress(CampaignProgressPath(owner));
        }

        static CampaignProgress ReadCampaignProgress(string path)
        {
            try { return CampaignProgress.Load(File.ReadAllLines(path)); }
            catch (FileNotFoundException) { return new CampaignProgress(); }
            catch (DirectoryNotFoundException) { return new CampaignProgress(); }
        }

        public void RecordCampaignResult(string mission, MissionPhase phase) =>
            ChangeCampaignProgress(current => current.ApplyResult(mission, phase));

        public void VisitCampaignMarket() => ChangeCampaignProgress(current => current.VisitMarket());

        void ChangeCampaignProgress(Func<CampaignProgress, CampaignProgress> update)
        {
            var owner = Active ?? throw new InvalidDataException("No active profile.");
            var path = CampaignProgressPath(owner);
            // Serialize campaign updates for this profile, including across local player processes.
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            bool exists = File.Exists(path);
            var current = ReadCampaignProgress(path);
            var next = update(current);
            if (next != current) Publish(path, temp => File.WriteAllLines(temp, next.Save()), exists);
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
            return Digest(entry.Owner+"/"+entry.Party+"/"+entry.Id+"/",content);
        }

        static string Digest(string scope,byte[] content)
        {
            using var sha=SHA256.Create();
            byte[] prefix=Encoding.UTF8.GetBytes(scope);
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

        // Publish the optional earth record with the snapshot. Bind both checksums
        // so dropping the record cannot silently downgrade an integrated save.
        public Entry Save(string party,SimulationSnapshot snapshot,byte[] preview,byte[] ground=null)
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
                string game=Digest(entry,bytes), picture=Digest(entry,preview);
                string[] sums={game,picture};
                if (ground!=null)
                {
                    File.WriteAllBytes(Path.Combine(temp,"ground.bin"),ground);
                    string terrain=Digest(entry,ground);
                    sums=new[]{Digest(game,ground),picture,terrain};
                }
                File.WriteAllLines(Path.Combine(temp,"checksums"),sums);
                Directory.Move(temp,target);
            }
            finally { if (Directory.Exists(temp)) Directory.Delete(temp,true); }
            return entry;
        }

        byte[] Read(Entry entry,bool picture,out byte[] ground)
        {
            string path=Folder(entry);
            var sums=File.ReadAllLines(Path.Combine(path,"checksums"));
            var data=File.ReadAllBytes(Path.Combine(path,picture ? "preview.jpg" : "game.json"));
            if (sums.Length is not (2 or 3)) throw new InvalidDataException();
            ground=null;
            string checksum=Digest(entry,data);
            if (!picture && sums.Length==3)
            {
                ground=File.ReadAllBytes(Path.Combine(path,"ground.bin"));
                if (sums[2]!=Digest(entry,ground)) throw new InvalidDataException();
                checksum=Digest(checksum,ground);
            }
            if (sums[picture ? 1 : 0]!=checksum) throw new InvalidDataException();
            return data;
        }

        public byte[] Picture(Entry entry) => Read(entry,true,out _);
        public GameSimulation Load(Entry entry) => Load(entry,out _);
        public GameSimulation Load(Entry entry,out byte[] ground) =>
            Restore(Encoding.UTF8.GetString(Read(entry,false,out ground)));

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
