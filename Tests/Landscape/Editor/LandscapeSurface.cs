using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using VoxelNexus.Unity;
using taunaria.voxelnexus.core.chunk;
using Clock = System.Diagnostics.Stopwatch;
using Key = System.ValueTuple<int, int>;
using Object = UnityEngine.Object;

public static partial class LandscapeCheck
{
    // Mesher input uses absolute sample coordinates in the view. GTD owns
    // path costs. Camera, physics and frame callbacks have no write path.
    sealed partial class Surface : IResolvedField, IDisposable
    {
        readonly Dictionary<Key,MeshCollider> parts=new();
        readonly int[] tops=new int[64*64];
        readonly int[] costs=new int[64*64*4];
        readonly GameObject root;
        readonly Material material;
        readonly Texture2D marks;
        // Only this test profile is a solid column below a single surface.
        // Store the upper edge once per sample for repeated gradient queries.
        byte[,] columns=new byte[Side,Side];
        Site site;
        public int[] Costs => (int[])costs.Clone();

        public Surface(bool visible)
        {
            root=new GameObject(visible?"GTD 770":"Dense");
            if(!visible) return;
            material=new Material(Shader.Find("Grimbel/Highland"));
            marks=new Texture2D(64,64,TextureFormat.RGBA32,false,true){filterMode=FilterMode.Point};
            marks.SetPixels(new Color[64*64]);
            for(int z=31;z<=32;z++)
            for(int x=31;x<=32;x++) marks.SetPixel(x,z,new Color(0,0,.5f,0));
            marks.Apply();
            material.SetTexture("_Cells",marks);
            material.SetFloat("_Grid",1);
        }

        public FieldSample Sample(Vector3Int p)
        {
            if ((uint)p.x>=Side || (uint)p.z>=Side || (uint)p.y>=Height) return new FieldSample(-1);
            if(p.x>=93 && p.x<99 && p.z>=93 && p.z<96 && p.y>=34 && p.y<41)
            {
                var cell=site.Master.Resolve(Placed(p.x,p.y,p.z),VoxelChannel.Structure);
                if(cell.Cell.Value==2) return new FieldSample(1,0,cell.InstanceId,true);
            }
            return new FieldSample(p.y<columns[p.x,p.z]?1:-1);
        }

        int Top(int x,int z)
        {
            // This fixture has no overhangs. Count the uppermost occupied sample.
            for(int y=41;y>=0;y--)
                if(Sample(new Vector3Int(x*3+1,y,z*3+1)).Inside) return y+1;
            return 0;
        }

        int Cost(int from,int x,int z)
        {
            if ((uint)x>=64 || (uint)z>=64) return -1;
            int dest=tops[x+64*z], rise=Math.Abs(tops[from]-dest);
            if(dest>34 || tops[from]>34 || rise>4) return -1;
            return 24+rise+(dest<31?18:0);
        }

        const int Halo=3;

        static SurfacePart BuildPart(Key key,IResolvedField field,byte[,] columns,bool gate)
        {
            int x=(key.Item1+2)*Tile, z=(key.Item2+2)*Tile;
            // Include the neighbouring columns along both axes. The gate
            // reaches Y=40. The map bottom is deliberately open.
            int low=34,high=0;
            for(int j=Math.Max(0,z-Halo);j<Math.Min(Side,z+Tile+Halo);j++)
            for(int i=Math.Max(0,x-Halo);i<Math.Min(Side,x+Tile+Halo);i++)
            {
                low=Math.Min(low,columns[i,j]);
                high=Math.Max(high,columns[i,j]);
            }
            if(gate && x<=98 && x+Tile>=93 && z<=95 && z+Tile>=93)
                high=41;
            var part=new HybridMesher(field).BuildRegion(new Vector3Int(x,low-1,z),
                new Vector3Int(Tile,high-low+1,Tile))[0];
            for(int i=0;i<part.Vertices.Count;i++)
            {
                Vector3 p=part.Vertices[i], n=part.Normals[i];
                part.Colors[i]=part.Sources[i/3]==null?Color.black:Color.red;
                part.Vertices[i]=new Vector3((p.x+.5f)/3,(p.y+.5f)/4,(p.z+.5f)/3);
                part.Normals[i]=new Vector3(n.x*3,n.y*4,n.z*3).normalized;
            }
            return part;
        }

        public double Refresh(Site next,bool all=false,bool buildingChanged=false,Metrics stats=null)
        {
            if (all) RetireBinding();
            else Check(!rebuilding && pending.Count == 0, "overlapping synchronous refresh");
            stats ??= new Metrics();
            var phase=Clock.StartNew();
            site=next;
            var dirty=new HashSet<Key>(site.Ground.TakeInvalidated());
            stats.raw+=dirty.Count;
            if(buildingChanged) { dirty.Add((-1,-1)); dirty.Add((0,-1)); }
            // HybridMesher needs a three-sample halo. Conservatively include
            // every adjacent tile, including diagonals, in a single batch.
            var changed=Keys.Where(k=>all || dirty.Any(d=>
                Math.Abs(d.Item1-k.Item1)<=1 && Math.Abs(d.Item2-k.Item2)<=1)).ToArray();
            stats.select+=phase.Elapsed.TotalMilliseconds;
            stats.tiles+=changed.Length;
            var timer=Clock.StartNew();
            // Populate the entire dirty set before sampling across any seam.
            foreach(var (tx,tz) in changed)
            for(int z=(tz+2)*Tile;z<(tz+3)*Tile;z++)
            for(int x=(tx+2)*Tile;x<(tx+3)*Tile;x++)
            {
                int top=34;
                while(top>0 && site.Ground[x,top-1,z]==0) top--;
                columns[x,z]=(byte)top;
            }
            stats.field+=timer.Elapsed.TotalMilliseconds;
            var meshTimer=new Clock();
            foreach(var key in changed)
            {
                meshTimer.Start();
                phase.Restart();
                var part=BuildPart(key,this,columns,site.Master.Instances.Count>0);
                stats.mesh+=phase.Elapsed.TotalMilliseconds;
                stats.triangles+=part.Indices.Count/3;
                phase.Restart();
                Mesh mesh=part.ToMesh(key.ToString());
                meshTimer.Stop();
                stats.upload+=phase.Elapsed.TotalMilliseconds;
                phase.Restart();
                if(!parts.TryGetValue(key,out var col))
                {
                    var obj=new GameObject(key.ToString());
                    obj.transform.SetParent(root.transform,false);
                    col=parts[key]=obj.AddComponent<MeshCollider>();
                    obj.AddComponent<MeshFilter>();
                    if(material) obj.AddComponent<MeshRenderer>().sharedMaterial=material;
                }
                var old=col.sharedMesh;
                col.sharedMesh=col.GetComponent<MeshFilter>().sharedMesh=mesh;
                if(old) Object.DestroyImmediate(old);
                stats.collider+=phase.Elapsed.TotalMilliseconds;
            }
            phase.Restart();
            Physics.SyncTransforms();
            stats.collider+=phase.Elapsed.TotalMilliseconds;
            timer.Stop();
            phase.Restart();
            UpdatePaths(changed);
            stats.paths+=phase.Elapsed.TotalMilliseconds;
            MeshMs=meshTimer.Elapsed.TotalMilliseconds;
            Rebuilt=changed.Length;
            return timer.Elapsed.TotalMilliseconds;
        }

        void UpdatePaths(IEnumerable<Key> changed)
        {
            foreach(var (tx,tz) in changed)
            for(int z=(tz+2)*16;z<(tz+3)*16;z++)
            for(int x=(tx+2)*16;x<(tx+3)*16;x++) tops[x+64*z]=Top(x,z);
            for(int i=0;i<tops.Length;i++)
            {
                int x=i%64,z=i/64;
                costs[4*i]=Cost(i,x-1,z); costs[4*i+1]=Cost(i,x+1,z);
                costs[4*i+2]=Cost(i,x,z-1); costs[4*i+3]=Cost(i,x,z+1);
            }
        }

        public double MeshMs {get; private set;}
        public int Rebuilt {get; private set;}

        public void Match(Surface reference,string stage)
        {
            Check(costs.SequenceEqual(reference.costs),stage+" directed costs");
            foreach(var key in Keys)
            {
                var a=parts[key]; var b=reference.parts[key];
                var m=a.sharedMesh; var n=b.sharedMesh;
                Check(m.vertices.SequenceEqual(n.vertices) && m.normals.SequenceEqual(n.normals) &&
                    m.triangles.SequenceEqual(n.triangles),stage+" geometry "+key);
                // One ray per metre, including both sides of each interior seam.
                for(int z=0;z<16;z++)
                for(int x=0;x<16;x++)
                {
                    var ray=new Ray(new Vector3((key.Item1+2)*16+x+.51f,35,(key.Item2+2)*16+z+.52f),Vector3.down);
                    Check(a.Raycast(ray,out var u,40) && b.Raycast(ray,out var v,40) &&
                        Math.Abs(u.distance-v.distance)<.0001f,stage+" collider "+key+" "+x+","+z);
                }
            }
        }

        public void Frame(string name,float yaw,string directory = "artifacts/770")
        {
            var eye=Camera.main;
            var old=RenderTexture.active;
            var target=new RenderTexture(960,640,24);
            var image=new Texture2D(960,640,TextureFormat.RGB24,false);
            try
            {
                eye.orthographic=true;
                eye.orthographicSize=4;
                eye.transform.rotation=Quaternion.Euler(38,yaw,0);
                eye.transform.position=new Vector3(32,8.5f,32)-eye.transform.forward*18;
                eye.targetTexture=target;
                eye.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,960,640),0,0);
                image.Apply();
                Check(image.GetPixels32().Distinct().Take(8).Count()==8,"empty frame");
                File.WriteAllBytes(Path.Combine(directory, name+".png"),image.EncodeToPNG());
            }
            finally
            {
                eye.targetTexture=null;
                RenderTexture.active=old;
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(target);
            }
        }

        public void Dispose()
        {
            RetireBinding();
            foreach(var col in parts.Values) Object.DestroyImmediate(col.sharedMesh);
            Object.DestroyImmediate(root);
            if(material) Object.DestroyImmediate(material);
            if(marks) Object.DestroyImmediate(marks);
        }
    }
}
