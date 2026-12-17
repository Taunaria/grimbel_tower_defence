using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using taunaria.mathtoad.core.mathematics;
using taunaria.mathtoad.core.randomization;
using taunaria.voxelnexus.core.chunk;
using taunaria.voxelnexus.storage.iff;
using UnityEngine;
using Clock = System.Diagnostics.Stopwatch;
using Grid = taunaria.voxelnexus.core.chunk.LandscapeGridChunk<byte>;
using Key = System.ValueTuple<int, int>;

public static partial class LandscapeCheck
{
    const int Side = 192, Tile = 48, Half = 96, Height = 128;
    static readonly size3 Size = new(Side, Height, Side), TileSize = new(Tile, Height, Tile);
    static readonly int3 Origin = new(-Half, 0, -Half), Offset = new(7, 0, 11);
    static readonly Key[] Keys = (from z in Enumerable.Range(-2,4)
                                  from x in Enumerable.Range(-2,4) select (x,z)).ToArray();
    static int3 World(int x,int y,int z) => new(x-Half,y,z-Half);
    static int3 Placed(int x,int y,int z) => new(x+Offset.x,y,z+Offset.z);
    static void Check(bool ok,string reason)
    {
        if (!ok) throw new InvalidOperationException("Landscape: " + reason);
    }

    // One seeded height per metre. Every sample in the initial band is explicit.
    static byte[,] Heights()
    {
        var random = new StablePcg32(770,1);
        var map = new byte[64,64];
        for (int z=0;z<64;z++)
        for (int x=0;x<64;x++) map[x,z]=(byte)(31+random.NextInt(3));
        return map;
    }

    static Chunk<byte> Generate(Key key,byte[,] heights,bool dense)
    {
        Chunk<byte> tile = dense ? new FullChunk<byte>(TileSize)
                                 : new DynamicLandscapeChunk<byte>(TileSize,16,32,1,0);
        for (int z=0;z<Tile;z++)
        for (int x=0;x<Tile;x++)
        {
            int h=heights[16*(key.Item1+2)+x/3,16*(key.Item2+2)+z/3];
            for (int y=dense?0:16;y<h;y++) tile[x,y,z]=1;
        }
        return tile;
    }

    static Grid NewGrid(Func<Key,Chunk<byte>> load) => new(Size,TileSize,load,origin:Origin);
    static void LoadAll(Grid grid)
    {
        foreach (var (x,z) in Keys) grid.GetWorld(x*Tile,0,z*Tile);
        Check(grid.LoadedTileCount==16,"resident set");
    }

    static void Addresses()
    {
        int loads=0;
        var heights=Heights();
        var g=NewGrid(k=>{ loads++; return Generate(k,heights,false); });
        var view=g.CreateView(new size3(96,Height,96),new int3(-48,0,-48));
        var p=new int3(-1,30,0);
        Check(!view.TryRead(p,out _) && loads==0,"probe loaded a tile");
        foreach(int x in new[]{-49,-48,-1,0,47,48})
        {
            var key=g.Locate(new int3(x,30,0),out var local);
            Check(key.Item1==(int)Math.Floor(x/48d) && local.x==x-key.Item1*48,"floor division");
        }
        Check(g[95,30,96]==1 && loads==1,"local index");
        g.TakeInvalidated();
        g.Snapshot((-1,0),out var before);
        view[47,30,48]=3;
        Check(g.GetWorld(p)==3 && !g.TryWrite(p,1,before),"shared edit or stale write");
        Check(g.TakeInvalidated().Contains((-1,0)) && view.TakeInvalidated().Length==0,"shared notifications");
        var master=Place(g);
        Check(master[Placed(95,30,96)]==3 && master[Placed(94,30,96)]==1,"base offset");
        Debug.Log("770 coordinates, no-load probe, shared view, revision and offset passed");
    }

    static MasterChunk<byte> Place(Grid grid)
    {
        var master=new MasterChunk<byte>(new size3(208,Height,208));
        master.Place(grid,Offset,isBase:true);
        return master;
    }

    // A work item is an absolute target for a set of metre columns.
    readonly struct Edit
    {
        public readonly int X,Z,Top;
        public Edit(int x,int z,int top) { X=x; Z=z; Top=top; }
        public Key Key => (X/16-2,Z/16-2);
        public IEnumerable<(int3 point,byte value)> Cells()
        {
            for(int z=3*Z;z<3*Z+3;z++)
            for(int x=3*X;x<3*X+3;x++)
            for(int y=8;y<36;y++) yield return (World(x,y,z),(byte)(y<Top?1:0));
        }
    }

    static IEnumerable<Edit> Trench(byte[,] heights)
    {
        for(int x=8;x<=55;x++) yield return new Edit(x,8,heights[x,8]-3);
        for(int z=9;z<=40;z++) yield return new Edit(55,z,heights[55,z]-3);
    }

    // Independent dense path. No stage, dirty regions or loading policy.
    static (int removed,int added) ApplyDense(Grid dense,Edit[] edits)
    {
        int removed=0,added=0;
        foreach(var e in edits)
        for(int z=3*e.Z;z<3*e.Z+3;z++)
        for(int x=3*e.X;x<3*e.X+3;x++)
        for(int y=0;y<Height;y++)
        {
            byte value=(byte)(y<e.Top?1:0);
            if(value==dense[x,y,z]) continue;
            if(value==0) removed++; else added++;
            dense[x,y,z]=value;
        }
        return (removed,added);
    }

    sealed class Site
    {
        public readonly Grid Ground;
        public readonly MasterChunk<byte> Master;
        public int Removed, Added, Steps;
        public Site(Grid grid) { Ground=grid; Master=Place(grid); }

        // All views and publication run on the editor thread. No callback or
        // rendering occurs between the last revision check and publication.
        public HashSet<(int x,int z)> Commit(string name,Edit[] edits,Action beforeCheck=null)
        {
            var time=Clock.StartNew();
            var versions=new Dictionary<Key,WorldRevision>();
            var staged=NewGrid(k=>{
                Ground.GetWorld(k.Item1*Tile,0,k.Item2*Tile);
                var tile=Ground.Snapshot(k,out var v);
                versions.Add(k,v);
                return tile;
            });
            var changes=new List<(int3 pos,byte old,byte next)>();
            int removed=0,added=0;
            foreach(var edit in edits)
            foreach(var (p,next) in edit.Cells())
            {
                if ((uint)(p.x+Half)>=Side || (uint)(p.z+Half)>=Side || (uint)p.y>=Height)
                    throw new ArgumentOutOfRangeException(nameof(edits));
                byte old=staged.GetWorld(p);
                if (old==next) continue;
                staged.SetWorld(p,next);
                changes.Add((p,old,next));
                if (old!=0) removed++;
                if (next!=0) added++;
            }
            double planning=time.Elapsed.TotalMilliseconds;
            long stageBytes=staged.MemoryUsage.EstimatedTotalBytes;
            beforeCheck?.Invoke();
            time.Restart();
            foreach(var pair in versions)
            {
                Ground.Snapshot(pair.Key,out var now);
                if(!now.Equals(pair.Value)) throw new InvalidOperationException("stale revision");
            }
            int written=0;
            try
            {
                foreach(var c in changes)
                {
                    Check(Ground.TryWrite(c.pos,c.next),"resident write");
                    written++;
                }
            }
            catch
            {
                while(written>0)
                {
                    var c=changes[--written];
                    Ground.SetWorld(c.pos,c.old);
                }
                throw;
            }
            Removed+=removed; Added+=added; Steps++;
            time.Stop();
            Debug.Log(FormattableString.Invariant($"770 {name} planMs={planning:F3} commitMs={time.Elapsed.TotalMilliseconds:F3} stagedTiles={versions.Count} snapshotCalls={2*versions.Count} stagedBytes={stageBytes} removed={removed} added={added} processPeak={System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64}"));
            return changes.Select(c=>(c.pos.x+Half,c.pos.z+Half)).ToHashSet();
        }
    }

    static void Equal(Chunk<byte> left,Chunk<byte> right,string stage)
    {
        for(int z=0;z<Tile;z++)
        for(int y=0;y<Height;y++)
        for(int x=0;x<Tile;x++)
            if(left[x,y,z]!=right[x,y,z]) throw new InvalidOperationException($"{stage} voxel {x},{y},{z}");
    }

    static void Compare(Grid a,Grid b,string stage)
    {
        foreach(var k in Keys) Equal(a.Snapshot(k,out _),b.Snapshot(k,out _),stage+k);
    }

    static int FullCount(Grid grid) => Keys.Count(k=>grid.Snapshot(k,out _) is FullChunk<byte>);

    static void Building(Site site,string id)
    {
        var compound=new MasterChunk<byte>(new size3(6,7,3));
        var pier=new FullChunk<byte>(new size3(3,7,3));
        for(int x=0;x<3;x++)
        for(int z=0;z<3;z++)
        for(int y=0;y<7;y++) pier[x,y,z]=2;
        compound.Place(pier,new int3(0,0,0));
        compound.Place(pier,new int3(3,0,0));
        var template=new VoxelTemplate<byte>("gate","1",compound);
        site.Master.PlaceInstance(template,id,Placed(93,34,93),VoxelChannel.Structure);
        foreach(int x in new[]{95,96})
        {
            var r=site.Master.Resolve(Placed(x,39,94),VoxelChannel.Structure);
            Check(r.InstanceId==id && r.Cell.Value==2,"compound ownership");
        }
    }

    static ChunkArchive<byte> Archive() =>
        new(new VoxelCodec<byte>("GTD1",1,1,(w,v)=>w.Write(v),r=>r.ReadByte()));

    static Site Reload(Site site,string directory)
    {
        var codec=Archive();
        var grid=site.Ground;
        var pit=(-2,-2);
        int failures=0;
        Check(!grid.TryUnload(pit,(k,c,v)=>{ failures++; return false; }) && failures==1 &&
              grid.TryRead(new int3(-90,10,-90),out byte value) && value==0,"dirty tile lost on failed save");
        Directory.CreateDirectory(directory);
        string FileFor(Key k)=>Path.Combine(directory,$"{k.Item1}_{k.Item2}.iff");
        var revisions=new Dictionary<Key,WorldRevision>();
        foreach(var k in Keys)
        {
            var tile=grid.Snapshot(k,out var revision);
            revisions[k]=revision;
            var bytes=codec.Encode(tile);
            File.WriteAllBytes(FileFor(k),bytes);
            var decoded=codec.Decode(File.ReadAllBytes(FileFor(k)));
            Check(decoded.GetType()==tile.GetType(),"IFF representation");
            Equal(tile,decoded,"IFF "+k);
        }
        var building=site.Master.Instances.Single();
        string state=Path.Combine(directory,"site.txt");
        File.WriteAllLines(state,new[]{building.InstanceId,building.Template.Id,building.Template.Version,
            building.Offset.ToString(),site.Removed.ToString(),site.Added.ToString(),site.Steps.ToString()});
        foreach(var key in Keys)
            Check(grid.TryUnload(key,(k,c,v)=>revisions[k].Equals(v)),"unload "+key);
        Check(grid.LoadedTileCount==0,"eviction");
        var loaded=NewGrid(k=>codec.Decode(File.ReadAllBytes(FileFor(k))));
        LoadAll(loaded);
        string[] fields=File.ReadAllLines(state);
        Check(fields[1]=="gate" && fields[2]=="1" && fields[3]==Placed(93,34,93).ToString(),"template metadata");
        var copy=new Site(loaded){Removed=int.Parse(fields[4]),Added=int.Parse(fields[5]),Steps=int.Parse(fields[6])};
        Building(copy,fields[0]);
        Check(fields[0]==building.InstanceId && copy.Removed==site.Removed && copy.Added==site.Added &&
              copy.Steps==site.Steps,"reloaded GTD state");
        Debug.Log("770 failed save retained, 16 IFF snapshots reloaded, building and ledger passed");
        return copy;
    }
}
