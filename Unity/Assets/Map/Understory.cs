using System;
using System.Collections.Generic;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // Four terrain tiles share one draw mesh. Each keeps its own anchors so
    // transient visibility (orders, actors and UI) never rerolls the vegetation.
    internal sealed class Understory : IDisposable
    {
        const int Side=4;
        readonly Dictionary<(int,int),Tile> tiles=new();
        readonly Dictionary<(int,int),Batch> batches=new();
        readonly bool[] hidden=new bool[Count];
        readonly Material paint;
        uint seed;
        float zoom=1;

        internal Understory(Material material) => paint=material;

        internal void Begin(GameSimulation game)
        {
            seed=game.Seed;
            foreach(char c in game.MapId) seed=unchecked(seed*16777619u ^ c);
            Array.Clear(hidden,0,Count);
        }

        // Hash coordinates directly, including the coarse patch they belong to.
        // Removal, traversal order and the simulation's random stream are independent.
        static uint Mix(uint n)
        {
            unchecked
            {
                n=(n ^ (n>>16))*0x7feb352du;
                n=(n ^ (n>>15))*0x846ca68bu;
                return n ^ (n>>16);
            }
        }

        internal void Classic(LastGap map,LastGap prior,MeshCollider ground)
        {
            for(int z=0;z<Depth;z+=Side)
            for(int x=0;x<Width;x+=Side)
            {
                if(prior!=null && !Changed()) continue;
                Replant(map,(x/Side,z/Side),ground);
                bool Changed()
                {
                    for(int j=Math.Max(0,z-1);j<Math.Min(Depth,z+Side+1);j++)
                    for(int i=Math.Max(0,x-1);i<Math.Min(Width,x+Side+1);i++)
                    {
                        int c=Cell(i,j);
                        if(map.Height(c)!=prior.Height(c) || map.IsTrench(c)!=prior.IsTrench(c) ||
                            map.HasPondWater(c)!=prior.HasPondWater(c)) return true;
                    }
                    return false;
                }
            }
            Publish();
        }

        internal void Publish() => Show(zoom);

        internal void Replant(LastGap map,(int x,int z) key,MeshCollider ground)
        {
            if(!tiles.TryGetValue(key,out var tile))
            {
                var block=(key.x/2,key.z/2);
                if(!batches.TryGetValue(block,out var batch))
                    batches.Add(block,batch=new Batch(block,paint));
                tile=batch.Parts[key.x%2+2*(key.z%2)];
                tiles.Add(key,tile);
            }
            tile.Clear();
            int left=key.x*Side, bottom=key.z*Side;
            for(int z=bottom;z<Math.Min(Depth,bottom+Side);z++)
            for(int x=left;x<Math.Min(Width,left+Side);x++)
            {
                int i=Cell(x,z);
                if(Road(i) || Wall(i) || Site(i)!=Plot.None || map.IsTrench(i) || map.HasPondWater(i) ||
                    i==Cell(3,3) || (x>=18 && z>=9 && z<=12)) continue;
                bool edge=x<2 || x>=Width-2 || z<2 || z>=Depth-2;
                bool oak=i==Cell(2,12) || i==Cell(19,13);
                bool verge=Road(Cell(x+1,z)) || Road(Cell(x-1,z)) || Road(Cell(x,z-1)) || Road(Cell(x,z+1));
                uint cluster=Mix(seed ^ (uint)(x/3+37*(z/2)));
                uint roll=Mix(seed ^ ((uint)i+1)*7919u);
                if(!oak && roll%100 >= (edge ? 72 : verge ? 34 : cluster%4==0 ? 56 : 8)) continue;
                var at=new Vector3(x+.5f+((roll>>8 & 15)-7.5f)*.022f,8,z+.5f+((roll>>12 & 15)-7.5f)*.022f);
                if(oak) at=new Vector3(x+.5f,8,z+.5f);
                if(!ground.Raycast(new Ray(at,Vector3.down),out var hit,10) || hit.normal.y<.94f) continue;
                // Reject unsupported footprints at cuts, banks and the lip of a ramp.
                bool Supported(float dx,float dz) =>
                    ground.Raycast(new Ray(at+new Vector3(dx,0,dz),Vector3.down),out var side,10) &&
                    Mathf.Abs(side.point.y-hit.point.y)<.022f;
                if(!Supported(-.24f,-.24f) || !Supported(-.24f,.24f) ||
                    !Supported(.24f,-.24f) || !Supported(.24f,.24f)) continue;
                tile.Plant(i,hit.point,roll,oak,verge);
            }
        }

        internal void Reserve(int cell)
        {
            if((uint)cell<Count) hidden[cell]=true;
        }

        internal void Mask(ConstructionSnapshot board,Attacker[] enemies)
        {
            Array.Clear(hidden,0,Count);
            foreach(var w in board.Workers) { Reserve(w.Cell); Reserve(w.NextCell); }
            if(enemies!=null)
                foreach(var e in enemies)
                    if(e.OnMap) { Reserve(e.Cell); Reserve(e.NextCell); }
            foreach(var job in board.Sections)
            {
                if(job.Removed || job.State==WorkState.Cancelled ||
                   job.State==WorkState.Done && job.Order.Kind is WorkKind.Terrain or WorkKind.Trench) continue;
                Reserve(job.Order.Cell);
                if(job.Order.Kind==WorkKind.Support) Reserve(job.Order.Foot);
            }
        }

        internal void Show(float scale)
        {
            zoom=scale;
            foreach(var batch in batches.Values) batch.Show(hidden,scale);
        }

#if GRIMBEL_PLAYTEST
        internal int Check(LastGap map)
        {
            var cells=new HashSet<int>();
            foreach(var batch in batches.Values) batch.Check(map,cells,hidden,zoom);
            if(cells.Count==0) throw new InvalidOperationException("No vegetation");
            return cells.Count;
        }

        internal int Triangles
        {
            get
            {
                int count=0;
                foreach(var batch in batches.Values) count+=batch.Triangles;
                return count;
            }
        }

        // Compare world geometry independently of local hover, zoom and HUD masks.
        internal string Fingerprint()
        {
            using var stream=new System.IO.MemoryStream();
            using var writer=new System.IO.BinaryWriter(stream);
            for(int z=0;z<Depth;z+=Side)
            for(int x=0;x<Width;x+=Side)
                tiles[(x/Side,z/Side)].Write(writer);
            using var sha=System.Security.Cryptography.SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-","");
        }
#endif

        public void Dispose()
        {
            foreach(var batch in batches.Values) batch.Dispose();
            batches.Clear();
            tiles.Clear();
        }

        sealed class Batch : IDisposable
        {
            readonly GameObject root;
            readonly Mesh mesh=new() { name="Waldsaum" };
            internal readonly Tile[] Parts={new(),new(),new(),new()};
            readonly List<Vector3> displayed=new();
            readonly List<Vector2> wind=new();
            readonly List<Color> colors=new();
            readonly List<int> indices=new();
            float lastZoom;

            internal Batch((int,int) key,Material material)
            {
                root=new GameObject("Waldsaum "+key);
                root.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=material;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                mesh.MarkDynamic();
            }

#if GRIMBEL_PLAYTEST
            internal int Triangles => (int)mesh.GetIndexCount(0)/3;

            internal void Check(LastGap map,HashSet<int> cells,bool[] hidden,float zoom)
            {
                int expected=0, vertex=0;
                foreach(var part in Parts)
                foreach(var g in part.Groups)
                {
                    bool visible=!hidden[g.cell] && (!g.fine || zoom<.98f);
                    for(int i=g.start;i<g.end;i++,vertex++)
                        if(visible && (expected>=indices.Count || indices[expected++]!=vertex))
                            throw new InvalidOperationException("Vegetation index "+g.cell);
                    if(g.fine) continue;
                    var ray=new Ray(g.pivot+Vector3.up*6,Vector3.down);
                    if(!cells.Add(g.cell) || Road(g.cell) || Wall(g.cell) || Site(g.cell)!=Plot.None ||
                        map.IsTrench(g.cell) || map.HasPondWater(g.cell) ||
                        !Physics.Raycast(ray,out var hit,10) || Mathf.Abs(hit.point.y-g.pivot.y-.026f)>.002f)
                        throw new InvalidOperationException("Vegetation anchor "+g.cell);
                }
                if(vertex!=mesh.vertexCount || Triangles*3!=expected || root.activeSelf!=(expected!=0) || root.GetComponent<Collider>())
                    throw new InvalidOperationException("Vegetation visibility "+root.name);
            }
#endif

            internal void Show(bool[] hidden,float zoom)
            {
                bool rebuild=false, changed=false;
                foreach(var part in Parts)
                {
                    rebuild |= part.Dirty;
                    changed |= part.UpdateMask(hidden);
                }
                bool resize=rebuild || lastZoom!=zoom;
                if(!resize && !changed) return;
                if(rebuild)
                {
                    // Compute normals on all original facets, before zoom or masking.
                    displayed.Clear();
                    colors.Clear();
                    wind.Clear();
                    indices.Clear();
                    foreach(var part in Parts)
                    {
                        displayed.AddRange(part.Vertices);
                        colors.AddRange(part.Colors);
                        wind.AddRange(part.Wind);
                        part.Dirty=false;
                    }
                    for(int i=0;i<displayed.Count;i++) indices.Add(i);
                    mesh.Clear();
                    mesh.SetVertices(displayed);
                    mesh.SetColors(colors);
                    mesh.SetUVs(0,wind);
                    mesh.SetTriangles(indices,0);
                    mesh.RecalculateNormals();
                }

                indices.Clear();
                if(resize) displayed.Clear();
                int offset=0;
                foreach(var part in Parts)
                {
                    foreach(var g in part.Groups)
                    {
                        float size=g.fine ? Mathf.SmoothStep(0,1,(.98f-zoom)/.22f) : 1;
                        bool visible=size>0 && !hidden[g.cell];
                        for(int j=g.start;j<g.end;j++)
                        {
                            if(resize) displayed.Add(Vector3.LerpUnclamped(g.pivot,part.Vertices[j],size));
                            if(visible) indices.Add(offset+j);
                        }
                    }
                    offset+=part.Vertices.Count;
                }
                if(resize) mesh.SetVertices(displayed);
                mesh.SetTriangles(indices,0,false);
                root.SetActive(indices.Count>0);
                lastZoom=zoom;
            }

            public void Dispose()
            {
                if(root) root.SetActive(false);
                GapView.Release(root);
                GapView.Release(mesh);
            }
        }

        sealed class Tile
        {
            internal readonly List<Vector3> Vertices=new();
            internal readonly List<Vector2> Wind=new();
            internal readonly List<Color> Colors=new();
            internal readonly List<(int cell,int start,int end,Vector3 pivot,bool fine)> Groups=new();
            internal bool Dirty;
            uint mask;

            // At most two groups per cell in a 4x4 tile. Keep masks separate
            // so that different tiles never alias a bit in the combined mesh.
            internal bool UpdateMask(bool[] hidden)
            {
                uint next=0;
                for(int i=0;i<Groups.Count;i++)
                    if(hidden[Groups[i].cell]) next|=1u<<i;
                bool changed=next!=mask;
                mask=next;
                return changed;
            }

#if GRIMBEL_PLAYTEST
            internal void Write(System.IO.BinaryWriter writer)
            {
                writer.Write(Groups.Count);
                foreach(var group in Groups)
                {
                    writer.Write(group.cell);
                    writer.Write(group.end-group.start);
                    for(int i=group.start;i<group.end;i++)
                    {
                        var v=Vertices[i];
                        writer.Write(v.x); writer.Write(v.y); writer.Write(v.z);
                        writer.Write(Colors[i].r); writer.Write(Colors[i].g); writer.Write(Colors[i].b);
                    }
                }
            }
#endif

            internal void Clear()
            {
                Dirty=true;
                Vertices.Clear();
                Wind.Clear();
                Colors.Clear();
                Groups.Clear();
            }

            // Flat, hand-tinted facets. Only leaf tips receive the village wind.
            void Face(Vector3 a,Vector3 b,Vector3 c,Color tint,Vector2 breeze=default)
            {
                Vertices.Add(a); Vertices.Add(b); Vertices.Add(c);
                Colors.Add(tint); Colors.Add(tint); Colors.Add(tint);
                Wind.Add(default); Wind.Add(default); Wind.Add(breeze);
            }

            static Vector3 Direction(float angle) => new(Mathf.Cos(angle),0,Mathf.Sin(angle));

            void Cushion(Vector3 at,float radius,float height,Color tint,float angle)
            {
                var top=at+Vector3.up*height;
                var prev=at+Direction(angle)*radius;
                for(int j=1;j<=6;j++)
                {
                    var p=at+Direction(angle+j*Mathf.PI/3)*radius;
                    var a=Vector3.Lerp(prev,top,.33f)+Vector3.up*height*.32f;
                    var b=Vector3.Lerp(p,top,.33f)+Vector3.up*height*.32f;
                    Face(prev,a,p,tint*.68f);
                    Face(a,b,p,tint*.78f);
                    Face(a,top,b,tint*(.94f+.055f*(j%3)));
                    prev=p;
                }
            }

            void Leaves(Vector3 at,float angle,float height,bool fern)
            {
                for(int j=0;j<(fern ? 7 : 5);j++)
                {
                    var axis=Direction(angle+j*2.4f);
                    var width=Vector3.Cross(axis,Vector3.up)*(fern ? .045f : .024f);
                    var tip=at+axis*(fern ? .17f : .066f)+Vector3.up*height*(1-j*.081f);
                    var mid=(at+tip)*.5f+Vector3.up*(fern ? .068f : .017f);
                    var tint=Color.Lerp(new Color(.07f,.21f,.028f),new Color(.49f,.69f,.065f),.22f+.16f*(j%4));
                    var breeze=height>.15f ? new Vector2(height*.085f,angle) : default;
                    Face(at,mid+width,mid,tint*.64f);
                    Face(at,mid,mid-width,tint*.78f);
                    Face(mid,mid+width,tip,tint,breeze);
                    Face(mid-width,mid,tip,tint*1.22f,breeze);
                }
            }

            internal void Plant(int cell,Vector3 point,uint roll,bool oak,bool verge)
            {
                int start=Vertices.Count;
                float angle=(roll>>16)*(2*Mathf.PI/65536);
                var axis=Direction(angle);
                var at=point-Vector3.up*.026f;
                var moss=new Color(.18f,.34f,.038f);
                var stone=new Color(.37f,.31f,.23f);
                if(oak)
                {
                    for(int i=0;i<5;i++)
                    {
                        var dir=Direction(angle+i*1.26f);
                        var width=Vector3.Cross(dir,Vector3.up)*.077f;
                        var bark=new Color(.28f,.103f,.032f);
                        var tip=at+dir*.39f;
                        var neck=at+Vector3.up*.22f;
                        Face(at-width,neck,tip,bark);
                        Face(neck,at+width,tip,bark*.72f);
                    }
                }
                else if(verge)
                {
                    Cushion(at-axis*.12f,.084f,.078f,stone,angle);
                    Cushion(at-axis*.022f,.061f,.063f,stone*1.31f,angle);
                    Leaves(at+axis*.09f,angle,.17f,false);
                }
                else
                {
                    int kind=(int)(roll>>20)%7;
                    if(kind<=2) Leaves(at,angle,.22f+(roll%7)*.014f,kind==0);
                    else
                    {
                        Cushion(at-axis*.045f,.155f,.105f,kind==3 ? stone : moss,angle);
                        if(kind==4)
                        {
                            var stem=at+axis*.11f;
                            Cushion(stem,.046f,.16f,new Color(.93f,.73f,.39f),angle);
                            Cushion(stem+Vector3.up*.118f,.096f,.089f,new Color(.83f,.19f,.032f),angle);
                        }
                        else Leaves(at+axis*.12f,angle,.20f,false);
                    }
                }
                Groups.Add((cell,start,Vertices.Count,at,false));
                start=Vertices.Count;
                Cushion(at-axis*.195f,.061f,.067f,verge ? stone : moss*1.34f,angle);
                Leaves(at+Vector3.Cross(axis,Vector3.up)*.15f,angle+.8f,.14f,false);
                Groups.Add((cell,start,Vertices.Count,at,true));
            }
        }
    }
}
