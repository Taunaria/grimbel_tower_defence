using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Clock = System.Diagnostics.Stopwatch;

// Included in the disposable test projects only. Both hosts run the same code.
public static partial class LandscapeCheck
{
#if UNITY_EDITOR
    public static void Benchmark() => RunBenchmark();
#else
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CheckArguments()
    {
        if(!Environment.GetCommandLineArgs().Contains("-landscape783")) return;
        Application.runInBackground=true;
        Camera.main.GetComponent<Grimbel.Map.GapView>().enabled=false;
        RunBenchmark();
    }
#endif

    static bool Preview => Environment.GetCommandLineArgs().Contains("-view783");

    static async void RunBenchmark()
    {
        int exit=1;
        var references=new Dictionary<string,Surface>();
        try
        {
            Debug.Log($"783 host={Application.platform} unity={Application.unityVersion} cpu={SystemInfo.processorType} seed=770");
            for(int trial=0;trial<=(Preview?0:10);trial++)
                await Trial(trial,references);
            Debug.Log("Landscape 783 passed");
            exit=0;
        }
        catch(Exception e) { Debug.LogException(e); }
        finally
        {
            foreach(var surface in references.Values) surface.Dispose();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(exit);
#else
            Application.Quit(exit);
#endif
        }
    }

    // Optional visual replay in the dedicated player. Outside measurement.
    static async Task Show(string stage)
    {
        var eye=Camera.main;
        eye.orthographic=true;
        eye.orthographicSize=4;
        var target=stage switch
        {
            "pit" or "repair" => new Vector3(2.5f,7,2.5f),
            "trench" => new Vector3(16,8,8),
            "burst" => new Vector3(16,8,16),
            _ => new Vector3(32,8.5f,32)
        };
        var timer=Clock.StartNew();
        while(timer.Elapsed.TotalSeconds<4)
        {
            eye.transform.rotation=Quaternion.Euler(38,32+22*(float)timer.Elapsed.TotalSeconds,0);
            eye.transform.position=target-eye.transform.forward*18;
            await Task.Yield();
        }
    }

    static async Task Trial(int trial,Dictionary<string,Surface> references)
    {
        var heights=Heights();
        Site Create(bool full)
        {
            var grid=NewGrid(k=>Generate(k,heights,full));
            LoadAll(grid);
            return new Site(grid);
        }
        var control=Create(true);
        var baseline=Create(false);
        var candidate=Create(false);
        using var before=new Surface(false);
        using var after=new Surface(Preview);
        before.Refresh(baseline,true);
        after.Refresh(candidate,true);
        int sequence=0;
        async Task Stage(string name,Edit[] edits,Edit[] follow=null)
        {
            bool building=name=="gate" || name=="removed";
            void ChangeGate(Site s)
            {
                if(name=="gate") Building(s,"gate-770");
                if(name=="removed") s.Master.RemoveInstance("gate-770");
            }

            // Recreate dense voxels independently on every trial. The topology
            // and collider oracle for each deterministic end state is built once.
            ChangeGate(control);
            ApplyDense(control.Ground,edits);
            if(follow!=null) ApplyDense(control.Ground,follow);
            if(!references.TryGetValue(name,out var reference))
            {
                reference=new Surface(false);
                references.Add(name,reference);
                reference.Refresh(control,true);
            }
            sequence+=follow==null?1:2;
            async Task Measure(bool local)
            {
                await Task.Yield();
                var site=local?candidate:baseline;
                var surface=local?after:before;
                var stats=new Metrics{scenario=name,trial=trial,mode=local?"local":"before"};
                void Commit(Edit[] work)
                {
                    if(building) ChangeGate(site);
                    var dirty=building?new HashSet<(int,int)>():site.Commit(name,work);
                    if(local) surface.Invalidate(dirty,building);
                    else
                    {
                        stats.columns+=dirty.Count;
                        surface.Refresh(site,buildingChanged:building,stats:stats);
                    }
                }
                var elapsed=Clock.StartNew();
                var segment=Clock.StartNew();
                Commit(edits);
                if(local)
                {
                    await surface.Rebuild(stats,segment,follow==null?null:()=>Commit(follow));
                }
                else
                {
                    if(follow!=null) Commit(follow);
                    stats.Segment(elapsed);
                    stats.published=stats.tiles;
                    stats.revision=sequence;
                }
                stats.latency=elapsed.Elapsed.TotalMilliseconds;
                stats.gridBytes=site.Ground.MemoryUsage.EstimatedTotalBytes;
                stats.meshBytes=surface.MeshBytes;
                stats.peakRSS=System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64;
                Check(stats.revision==sequence,name+" stale publication");
                if(local)
                {
                    Check(stats.discarded==(follow==null?0:1),"stale result count");
                    if(name=="pit" || name=="repair") Check(stats.published==1,"pit footprint");
                    if(name=="plateau") Check(stats.published==4,"diagonal footprint");
                }
                Compare(site.Ground,control.Ground,name);
                surface.Match(reference,name);
                Debug.Log("783 row "+JsonUtility.ToJson(stats));
            }
            if(Preview)
            {
                await Measure(true);
                await Show(name);
                return;
            }
            await Measure(trial%2==1);
            await Measure(trial%2==0);
            Check((candidate.Removed,candidate.Added,candidate.Steps)==
                  (baseline.Removed,baseline.Added,baseline.Steps),"duplicate charge");
        }
        await Stage("trench",Trench(heights).ToArray());
        await Stage("plateau",new[]{new Edit(31,31,34),new Edit(32,31,34),new Edit(31,32,34),new Edit(32,32,34)});
        await Stage("pit",new[]{new Edit(2,2,8)});
        await Stage("gate",Array.Empty<Edit>());
        await Stage("removed",Array.Empty<Edit>());
        await Stage("repair",new[]{new Edit(2,2,heights[2,2])});
        await Stage("burst",new[]{new Edit(15,15,28),new Edit(14,15,29)},
            new[]{new Edit(15,15,27),new Edit(16,16,28)});
    }
}
