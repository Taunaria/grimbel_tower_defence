#if GTD_V5 || GTD_G7
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Grimbel.Simulation;
using UnityEngine;
using VoxelNexus.Unity;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // #812's local rebuild, clipped to the 22 x 16 mission. Rendering tiles
    // are four game fields wide, independent of the four L5 storage chunks.
    internal sealed class GroundSurface : IDisposable
    {
        const int Tile=12, Halo=3, W=Width*3, D=Depth*3;
        internal readonly Dictionary<(int x,int z),MeshFilter> Tiles=new();
        readonly GapView land;
        GroundSession owner;
        Task<SurfacePart[]> work;
        (int x,int z)[] keys;
        int requested;
        public int Discarded { get; private set; }
        public int Published { get; private set; }
        public int LastTiles { get; private set; }

        internal sealed class Samples : IResolvedField
        {
            readonly byte[,] heights,materials;
            public Samples(byte[,] heights,byte[,] materials)
            {
                this.heights=heights;
                this.materials=materials;
            }

            public Samples(GroundSession session)
            {
                heights=(byte[,])session.Heights.Clone();
                materials=(byte[,])session.MaterialsTop.Clone();
                var basis=new LastGap();
                for(int x=0;x<W;x++)
                for(int z=0;z<D;z++)
                    heights[x,z]=(byte)(heights[x,z]-32+basis.Height(Cell(x/3,z/3)));
            }

            public FieldSample Sample(Vector3Int p)
            {
                if((uint)p.x>=W || (uint)p.z>=D || p.y<0) return new FieldSample(-1);
                // One shader and collider per tile. The top material is encoded in vertex colors below.
                return new FieldSample(p.y<heights[p.x,p.z] ? 1 : -1);
            }

            public SurfacePart Build((int x,int z) key)
            {
                int x=key.x*Tile,z=key.z*Tile;
                int left=x==0 ? -1 : x, top=z==0 ? -1 : z;
                int high=0;
                for(int i=Math.Max(0,x-Halo);i<Math.Min(W,x+Tile+Halo);i++)
                for(int j=Math.Max(0,z-Halo);j<Math.Min(D,z+Tile+Halo);j++)
                    high=Math.Max(high,heights[i,j]);
                var part=new HybridMesher(this).BuildRegion(new Vector3Int(left,-1,top),
                    new Vector3Int(Math.Min(x+Tile,W)-left,high+1,Math.Min(z+Tile,D)-top))[0];
                for(int i=0;i<part.Vertices.Count;i++)
                {
                    Vector3 p=part.Vertices[i],n=part.Normals[i];
                    int sx=Math.Clamp((int)(p.x+.5f),0,W-1),sz=Math.Clamp((int)(p.z+.5f),0,D-1);
                    part.Colors[i]=materials[sx,sz] switch { 2=>Color.blue,3=>Color.green,_=>Color.black };
                    part.Vertices[i]=new Vector3((p.x+.5f)/3,(p.y+.5f)/4,(p.z+.5f)/3);
                    part.Normals[i]=new Vector3(n.x*3,n.y*4,n.z*3).normalized;
                }
                return part;
            }
        }

        public GroundSurface(GapView land,Material material)
        {
            this.land=land;
            for(int x=0;x*Tile<W;x++)
            for(int z=0;z*Tile<D;z++)
            {
                var obj=new GameObject($"Erdreich {x}/{z}");
                obj.AddComponent<MeshRenderer>().sharedMaterial=material;
                obj.AddComponent<MeshCollider>();
                Tiles.Add((x,z),obj.AddComponent<MeshFilter>());
            }
        }

        public int Pick(Ray ray)
        {
            float nearest=100;
            int cell=-1;
            foreach(var tile in Tiles.Values)
                if(tile.GetComponent<MeshCollider>().Raycast(ray,out var hit,nearest))
                {
                    nearest=hit.distance;
                    cell=Cell(Mathf.FloorToInt(hit.point.x),Mathf.FloorToInt(hit.point.z));
                }
            return cell;
        }

        // All Unity access stays in this main-thread pump. Retain the dirty
        // union until a successful switch, including edits made during work.
        public bool Pump(GroundSession session)
        {
            if(work!=null)
            {
                if(!work.IsCompleted) return false;
                var completed=work;
                work=null;
                var data=completed.GetAwaiter().GetResult();
                if(owner==session && requested==session.Revision)
                {
                    Publish(data,LastGap.Load(session.Game.Construction.Capture().Map));
                    session.Dirty.Clear();
                    Published=requested;
                    LastTiles=keys.Length;
                }
                else Discarded++;
            }
            if(session.Dirty.Count==0) return true;
            keys=Affected(session.Dirty);
            owner=session;
            requested=session.Revision;
            var copy=new Samples(session);
            var batch=keys;
            work=Task.Run(()=>batch.Select(copy.Build).ToArray());
            return false;
        }

        (int,int)[] Affected(IEnumerable<int> cells)
        {
            var dirty=new HashSet<(int,int)>();
            foreach(int cell in cells)
            {
                int x=cell%Width*3,z=cell/Width*3;
                for(int i=Math.Max(0,x-Halo)/Tile;i<=Math.Min(W-1,x+2+Halo)/Tile;i++)
                for(int j=Math.Max(0,z-Halo)/Tile;j<=Math.Min(D-1,z+2+Halo)/Tile;j++)
                    dirty.Add((i,j));
            }
            return Tiles.Keys.Where(dirty.Contains).ToArray();
        }

        // The worker gets immutable arrays and tile keys. All Unity objects stay
        // on the main thread. A job can be dropped on cancellation or replanning.
        internal Task<SurfacePart[]> Prepare(Samples samples,int cell)
        {
            var batch=Affected(new[]{cell});
            // A single cell and its halo touch at most four tiles. Each Build owns
            // its mesher. WhenAll preserves key order even if tiles finish out of order.
            return Task.WhenAll(batch.Select(key=>Task.Run(()=>samples.Build(key))));
        }

        // The regular mission has a single writer. Finish mesh and collider staging
        // inside its tick, then allow V5 to accept or reject the exact read set.
        internal bool Apply(Samples samples,LastGap next,int cell=-1,Func<bool> commit=null,
            Task<SurfacePart[]> prepared=null)
        {
            keys=cell<0 ? Tiles.Keys.ToArray() : Affected(new[]{cell});
            var data=prepared?.GetAwaiter().GetResult() ?? keys.Select(samples.Build).ToArray();
            if(!Publish(data,next,commit)) return false;
            Published=next.Revision;
            LastTiles=keys.Length;
            return true;
        }

        void Set(int i,Mesh mesh)
        {
            var tile=Tiles[keys[i]];
            tile.sharedMesh=mesh;
            tile.GetComponent<MeshCollider>().sharedMesh=mesh;
        }

        bool Publish(SurfacePart[] data,LastGap next,Func<bool> commit=null)
        {
            var prior=land.Map;
            var old=keys.Select(k=>Tiles[k].sharedMesh).ToArray();
            var staged=new Mesh[data.Length];
            bool done=false;
            try
            {
                for(int i=0;i<data.Length;i++) staged[i]=data[i].ToMesh(keys[i].ToString());
                for(int i=0;i<data.Length;i++) Set(i,staged[i]);
                Physics.SyncTransforms();
                land.Present(next);
                done=commit==null || commit();
                if(done && land.Mission!=null)
                {
                    foreach(var key in keys)
                        land.Mission.Plants.Replant(next,key,Tiles[key].GetComponent<MeshCollider>());
                    land.Mission.Plants.Publish();
                }
                return done;
            }
            finally
            {
                if(!done)
                {
                    for(int i=0;i<data.Length;i++) Set(i,old[i]);
                    Physics.SyncTransforms();
                    land.Present(prior);
                }
                foreach(var mesh in done ? old : staged) GapView.Release(mesh);
            }
        }

        public void Dispose()
        {
            // An orphaned task holds only immutable arrays and has no publication callback.
            foreach(var tile in Tiles.Values)
            {
                if(!tile) continue;
                tile.gameObject.SetActive(false);
                GapView.Release(tile.sharedMesh);
                GapView.Release(tile.gameObject);
            }
            Tiles.Clear();
        }
    }
}
#endif
