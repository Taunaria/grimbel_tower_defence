#if GTD_V5
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Grimbel.Map;
using taunaria.mathtoad.core.mathematics;
using taunaria.voxelnexus.core.chunk;
using static taunaria.voxelnexus.core.chunk.TerrainOperation;
using UnityEngine;

public static class L5Check
{
    static void Check(bool ok,string detail)
    {
        if(!ok) throw new InvalidDataException(detail);
    }

    // Independent invocation of all parameter sets in the pinned #815 manifest.
    static TerrainOperation Operation(int n)
    {
        switch(n)
        {
            case 1: case 2: return new Ramp((-2,-1),(3,2),n==1?31:33,n==1?33:31,false);
            case 8: case 9: return new Ramp((-1,-2),(2,3),n==8?31:33,n==8?33:31,true);
            case 3: case 4: return new Smooth((-1,-1),(2,2),n-2);
            case 10: return new Smooth((0,0),(1,1),1);
            case 5: case 11: return new ReplaceMaterial((-1,-1),(1,1),1);
            default:
                var cells=new List<(int3,byte)> { (new int3(0,0,0),0),(new int3(-1,1,1),2) };
                if(n>=12)
                {
                    cells.Add((new int3(2,1,1),2));
                    cells.Add((new int3(1,1,-1),2));
                    cells.Add((new int3(-1,1,-1),2));
                }
                return new Stamp<byte>(new int3(0,31,0),cells,n>=12 ? (n-12)/2 : 1,n%2==1);
        }
    }

    public static void Run()
    {
        var path=Environment.GetEnvironmentVariable("GTD_L5");
        var starts=new Dictionary<string,byte[,,]>();
        foreach(string name in new[]{"flat","filter","peak"})
        {
            var cells=GroundVolume.Read(Path.Combine(path,name));
            starts.Add(name,cells);
            for(int x=0;x<96;x++)
            for(int z=0;z<96;z++)
            for(int y=0;y<128;y++)
            {
                bool center=x==48 && z==48;
                int expected=center && name=="filter" && y==31 ? 3 : y<(center && name=="peak"?37:32) ? 1 : 0;
                Check(cells[x,z,y]==expected,name);
            }
        }
        int count=0;
        for(int n=1;n<=19;n++)
        {
            var volume=new GroundVolume(starts[n is 3 or 4 or 10 ? "peak" : n==11 ? "filter" : "flat"]);
            var op=Operation(n);
            if(op is Stamp<byte>)
            {
                bool rejected=false;
                try { volume.Plan(op,2); }
                catch(InvalidDataException) { rejected=true; }
                Check(rejected,"unsupported stamp");
            }
            var plan=volume.Plan(op,2,true);
            var result=volume.Commit(plan.Whole());
            Check(result.Status==TerrainStatus.Applied && result.Materials.SequenceEqual(plan.Materials),"commit");
            count+=result.Changes.Count;
            var expected=GroundVolume.Read(Path.Combine(path,$"step-{n:D2}"));
            for(int x=0;x<96;x++)
            for(int z=0;z<96;z++)
            for(int y=0;y<128;y++)
                if(volume.At(x-48,y,z-48)!=expected[x,z,y])
                    throw new InvalidDataException($"L5 {n} at {x-48},{y},{z-48}");
            Debug.Log($"G4 L5 {n} changes={result.Changes.Count}");
        }
        Check(count==86,"incomplete cases");
        var invalid=starts["flat"];
        invalid[0,0,22]=0;
        try { new GroundVolume(invalid); }
        catch(InvalidDataException)
        {
            Debug.Log("G4 L5 PASS starts=3 steps=19 cells=1179648 changes=86 hole and stamps rejected");
            return;
        }
        throw new InvalidDataException("hole accepted");
    }
}
#endif
