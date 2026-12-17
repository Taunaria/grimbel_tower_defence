using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using VoxelNexus.Unity;
using Clock = System.Diagnostics.Stopwatch;
using Key = System.ValueTuple<int, int>;
using Object = UnityEngine.Object;

public static partial class LandscapeCheck
{
    [Serializable]
    sealed class Metrics
    {
        public string scenario, mode;
        public int trial, raw, tiles, triangles, discarded, published, columns, revision;
        public long gridBytes, meshBytes, snapshotBytes, peakRSS;
        public double select, field, mesh, upload, collider, paths, main, block, latency;

        public void Segment(Clock clock)
        {
            double ms=clock.Elapsed.TotalMilliseconds;
            main+=ms;
            block=Math.Max(block,ms);
        }
    }

    sealed partial class Surface
    {
        // Only the owner edits or drains the grid. Pending columns accumulate
        // until publication, even if a newer request supersedes a worker.
        readonly HashSet<(int x,int z)> pending=new();
        readonly int owner=Thread.CurrentThread.ManagedThreadId;
        int requested;
        // A loaded game may have exactly the same section/revision numbers.
        // Jobs from a retired binding must neither publish nor drain its successor.
        object binding = new();
        bool rebuilding;

        void RetireBinding()
        {
            binding = new object();
            pending.Clear();
            rebuilding = false;
        }

        public void Invalidate(IEnumerable<(int x,int z)> columnsChanged,bool building)
        {
            Check(owner==Thread.CurrentThread.ManagedThreadId,"invalidate thread");
            requested++;
            pending.UnionWith(columnsChanged);
            // Old and new footprints coincide for the fixed gate in #770.
            if(building)
                for(int z=93;z<96;z++)
                for(int x=93;x<99;x++) pending.Add((x,z));
        }

        static Key[] Regions(IEnumerable<(int x,int z)> changed)
        {
            var result=new HashSet<Key>();
            foreach(var (x,z) in changed)
            {
                for(int j=Math.Max(0,z-Halo)/Tile;j<=Math.Min(Side-1,z+Halo)/Tile;j++)
                for(int i=Math.Max(0,x-Halo)/Tile;i<=Math.Min(Side-1,x+Halo)/Tile;i++)
                    result.Add((i-2,j-2));
            }
            return Keys.Where(result.Contains).ToArray();
        }

        // Private value data only. Capture the entire structure volume used by
        // Sample, including empty cells. No mutable master/view reaches a task.
        sealed class Snapshot : IResolvedField
        {
            public readonly byte[,] heights;
            readonly FieldSample[,,] gate=new FieldSample[6,7,3];
            readonly bool hasGate;
            public Snapshot(Surface surface)
            {
                heights=(byte[,])surface.columns.Clone();
                foreach(var (x,z) in surface.pending)
                {
                    int top=34;
                    while(top>0 && surface.site.Ground[x,top-1,z]==0) top--;
                    heights[x,z]=(byte)top;
                }
                hasGate=surface.site.Master.Instances.Count>0;
                if(!hasGate) return;
                for(int z=0;z<3;z++)
                for(int x=0;x<6;x++)
                for(int y=0;y<7;y++)
                    gate[x,y,z]=surface.Sample(new Vector3Int(x+93,y+34,z+93));
            }

            public FieldSample Sample(Vector3Int p)
            {
                if((uint)p.x>=Side || (uint)p.z>=Side || (uint)p.y>=Height) return new FieldSample(-1);
                if(hasGate && (uint)(p.x-93)<6 && (uint)(p.z-93)<3 && (uint)(p.y-34)<7)
                    return gate[p.x-93,p.y-34,p.z-93];
                return new FieldSample(p.y<heights[p.x,p.z]?1:-1);
            }

            public (SurfacePart[] parts,double ms) Build(Key[] keys)
            {
                var timer=Clock.StartNew();
                var result=keys.Select(k=>BuildPart(k,this,heights,hasGate)).ToArray();
                return (result,timer.Elapsed.TotalMilliseconds);
            }
        }

        public async Task Rebuild(Metrics stats,Clock segment,Action supersede=null)
        {
            Check(owner==Thread.CurrentThread.ManagedThreadId && !rebuilding, "one rebuild per binding");
            rebuilding = true;
            var active = binding;
            try { await BuildPending(active, stats, segment, supersede); }
            finally { if (binding == active) rebuilding = false; }
        }

        async Task BuildPending(object active, Metrics stats, Clock segment, Action supersede)
        {
            while(true)
            {
                Check(owner==Thread.CurrentThread.ManagedThreadId,"capture thread");
                var timer=Clock.StartNew();
                int revision=requested;
                var raw=site.Ground.TakeInvalidated();
                stats.raw+=raw.Length;
                // Unattributed changes need a complete refresh. In the isolated
                // workload every writer otherwise uses the one commit path.
                if(raw.Length!=0 && pending.Count==0)
                    for(int z=0;z<Side;z++)
                    for(int x=0;x<Side;x++) pending.Add((x,z));
                var keys=Regions(pending);
                stats.select+=timer.Elapsed.TotalMilliseconds;
                stats.columns=pending.Count;
                timer.Restart();
                var snapshot=new Snapshot(this);
                stats.field+=timer.Elapsed.TotalMilliseconds;
                stats.snapshotBytes+=snapshot.heights.Length;
                var job=Task.Run(()=>snapshot.Build(keys));
                supersede?.Invoke();
                supersede=null;
                bool suspended=!job.IsCompleted;
                if(suspended) stats.Segment(segment);
                var result=await job;
                if(suspended) segment.Restart();
                Check(owner==Thread.CurrentThread.ManagedThreadId,"publish thread");
                stats.mesh+=result.ms;
                stats.tiles+=keys.Length;
                stats.triangles+=result.parts.Sum(p=>p.Indices.Count/3);
                if (active != binding)
                {
                    stats.discarded++;
                    return;
                }
                if(revision!=requested)
                {
                    stats.discarded++;
                    continue;
                }
                Publish(keys,result.parts,snapshot,stats);
                pending.Clear();
                stats.revision=revision;
                stats.published=keys.Length;
                stats.Segment(segment);
                return;
            }
        }

        // No callbacks or suspension during the switch. Restore the last
        // complete surface if staging or collider assignment fails.
        void Publish(Key[] keys,SurfacePart[] data,Snapshot snapshot,Metrics stats)
        {
            var timer=Clock.StartNew();
            var next=new Mesh[keys.Length];
            var old=keys.Select(k=>parts[k].sharedMesh).ToArray();
            var priorTops=(int[])tops.Clone();
            var priorCosts=Costs;
            var priorColumns=columns;
            bool done=false;
            try
            {
                for(int i=0;i<keys.Length;i++) next[i]=data[i].ToMesh(keys[i].ToString());
                stats.upload+=timer.Elapsed.TotalMilliseconds;
                timer.Restart();
                columns=snapshot.heights;
                UpdatePaths(keys);
                stats.paths+=timer.Elapsed.TotalMilliseconds;
                timer.Restart();
                for(int i=0;i<keys.Length;i++) SetMesh(parts[keys[i]],next[i]);
                Physics.SyncTransforms();
                done=true;
            }
            finally
            {
                if(!done)
                {
                    columns=priorColumns;
                    priorTops.CopyTo(tops,0);
                    priorCosts.CopyTo(costs,0);
                    for(int i=0;i<keys.Length;i++) SetMesh(parts[keys[i]],old[i]);
                    Physics.SyncTransforms();
                }
                foreach(var mesh in done?old:next) if(mesh) Object.DestroyImmediate(mesh);
            }
            stats.collider+=timer.Elapsed.TotalMilliseconds;
        }

        static void SetMesh(MeshCollider col,Mesh mesh)
        {
            col.sharedMesh=col.GetComponent<MeshFilter>().sharedMesh=mesh;
        }

        public long MeshBytes => parts.Values.Sum(c=>UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(c.sharedMesh));
    }
}
