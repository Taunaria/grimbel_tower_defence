using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using taunaria.voxelnexus.core.chunk;
using Grid = taunaria.voxelnexus.core.chunk.LandscapeGridChunk<byte>;

public static partial class LandscapeCheck
{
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

    // Batch entry point. Reload SampleScene between independent checks.
    public static void Suite()
    {
        GapCheck.Run();
        PilotCheck.Run();
        KitCheck.Run();
        for(int trial=1;trial<=3;trial++)
        {
            Debug.Log("770 trial "+trial);
            Run();
        }
        Debug.Log("Landscape suite passed");
    }

    [MenuItem("Grimbel/Landscape 770")]
    static void RunFromMenu()
    {
        if(UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            Run();
    }

    public static void Run()
    {
        ProjectCheck.Run();
        var package=UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(VoxelNexus.Unity.HybridMesher).Assembly);
        Check(package.version=="0.2.0-rc.2" && package.source==UnityEditor.PackageManager.PackageSource.Registry,"expected registry rc.2");
        Directory.CreateDirectory("artifacts/770");
        Addresses();
        var heights=Heights();
        bool fault=false;
        var grid=NewGrid(k=>fault && k==(0,0)?throw new IOException("injected load"):Generate(k,heights,false));
        var dense=NewGrid(k=>Generate(k,heights,true));
        LoadAll(grid); LoadAll(dense);
        var site=new Site(grid);
        var control=new Site(dense);
        using var display=new Surface(true);
        using var reference=new Surface(false);
        int removed=0,added=0,steps=0;

        void Verify(string stage,bool all=false,bool building=false)
        {
            var g=site.Ground;
            double ms=display.Refresh(site,all,building);
            double baseline=reference.Refresh(control,true);
            display.Match(reference,stage);
            Compare(g,dense,stage);
            Check((site.Removed,site.Added,site.Steps)==(removed,added,steps),stage+" ledger");
            Debug.Log(FormattableString.Invariant($"770 {stage} tiles={display.Rebuilt} meshMs={display.MeshMs:F2} denseMeshMs={reference.MeshMs:F2} meshColliderMs={ms:F2} denseMs={baseline:F2} gridBytes={g.MemoryUsage.EstimatedTotalBytes} denseBytes={dense.MemoryUsage.EstimatedTotalBytes} full={FullCount(g)} peakRSS={System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64}"));
        }

        void Work(string name,Edit[] edits)
        {
            site.Commit(name,edits);
            var delta=ApplyDense(dense,edits);
            removed+=delta.removed; added+=delta.added; steps++;
            Verify(name);
        }

        Verify("warmup",true);
        Verify("start",true);
        Check(FullCount(grid)==0 && FullCount(dense)==16,"initial formats");
        var trench=Trench(heights).ToArray();
        int[] prior=display.Costs;
        Check(trench.Select(e=>e.Key).Distinct().Count()==6,"five seam crossings");
        display.Frame("before",32);
        display.Frame("rotated",122);
        Check(grid.LoadedTileCount==16 && grid.TakeInvalidated().Length==0 && site.Steps==0 &&
            prior.SequenceEqual(display.Costs),"plan or camera changed state");
        Compare(grid,dense,"preview");
        Work("trench",trench);
        Check(!prior.SequenceEqual(display.Costs) && removed==2160,"trench cost and volume");

        var plateau=new[]{new Edit(31,31,34),new Edit(32,31,34),new Edit(31,32,34),new Edit(32,32,34)};
        // The last tile is still pristine. A real loader exception follows
        // three staged edits, and a separate view races the second attempt.
        Check(grid.TryUnload((0,0)),"unload pristine tile");
        fault=true;
        try { site.Commit("missing",plateau); throw new Exception("missing load failure"); }
        catch(IOException e) when(e.Message=="injected load") { }
        finally { fault=false; }
        LoadAll(grid);
        void Unchanged()
        {
            Compare(grid,dense,"failed step");
            display.Match(reference,"failed step");
            Check((site.Steps,site.Removed,site.Added)==(steps,removed,added),"failed step charged");
        }
        Unchanged();
        var other=grid.CreateView(Size,Origin);
        try
        {
            site.Commit("conflict",plateau,()=>{
                byte old=other[96,31,96];
                other[96,31,96]=2;
                other[96,31,96]=old;
            });
            throw new Exception("stale edit accepted");
        }
        catch(InvalidOperationException e) when(e.Message=="stale revision") { }
        Unchanged();
        grid.TakeInvalidated(); // discard notifications of the reverted external edit
        Work("plateau",plateau);
        Check(display.Costs[4*(31+31*64)]>0,"foundation access");
        display.Frame("foundation",32);
        Work("pit",new[]{new Edit(2,2,8)});
        Check(FullCount(grid)==1 && grid.Snapshot((-2,-2),out _) is FullChunk<byte>,"only pit expands");
        Building(site,"gate-770"); Building(control,"gate-770");
        Verify("gate",building:true);
        Check(FullCount(grid)==1 && display.Costs[4*(31+31*64)]<0,"gate path");
        display.Frame("gate",32);
        var savedCosts=display.Costs;
        var save="artifacts/770/save-"+Guid.NewGuid().ToString("N");
        site=Reload(site,save);
        Verify("reloaded",true);
        Check(savedCosts.SequenceEqual(display.Costs) && FullCount(site.Ground)==1,"reload costs or representation");
        display.Frame("reloaded",32);
        Check(File.ReadAllBytes("artifacts/770/gate.png").SequenceEqual(
              File.ReadAllBytes("artifacts/770/reloaded.png")),"building frame changed on reload");
        display.Frame("side",122);
        site.Master.RemoveInstance("gate-770");
        control.Master.RemoveInstance("gate-770");
        Verify("removed",building:true);
        Check(site.Master.Instances.Count==0 && site.Ground[95,33,94]==1 &&
            display.Costs[4*(31+31*64)]>0,"foundation survives");
        display.Frame("removed",32);
        Check(File.ReadAllBytes("artifacts/770/foundation.png").SequenceEqual(
              File.ReadAllBytes("artifacts/770/removed.png")),"foundation changed on removal");
        Work("repair",new[]{new Edit(2,2,heights[2,2])});
        var full=(FullChunk<byte>)site.Ground.Snapshot((-2,-2),out _);
        Check(ChunkConverter.TryToLandscape(full,32,(byte)1,(byte)0,out var compact),"recompression");
        Equal(full,compact,"recompression");
        var archive=Archive();
        string path=Path.Combine(save,"repaired.iff");
        site.Ground.Snapshot((-2,-2),out var version);
        File.WriteAllBytes(path,archive.Encode(compact));
        var stored=archive.Decode(File.ReadAllBytes(path));
        Equal(full,stored,"stored repair");
        Check(site.Ground.TryUnload((-2,-2),(k,c,v)=>version.Equals(v)),"retire repaired tile");
        var ticket=site.Ground.BeginLoad((-2,-2));
        Check(site.Ground.CompleteLoad((-2,-2),ticket,stored),"install compact tile");
        Verify("compact",true);
        Check(FullCount(site.Ground)==0,"compact count");
        Debug.Log($"LandscapeCheck passed: seed 770, {steps} steps, removed={removed}, added={added}, 4718592 voxels, 16384 costs, 4096 rays per comparison");
    }
}
