#if GTD_V5 || GTD_G7
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Grimbel.Simulation;
using taunaria.mathtoad.core.mathematics;
using taunaria.voxelnexus.core.chunk;
using taunaria.voxelnexus.storage.iff;
using VoxelLab.Content;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal enum Brush { Graben, Erdwall, Rampe, Planieren, Glätten, Tausch, Bauplatz, Abtragen, Aufschütten, Füllung, Stützmauer }

    // Full cells, not densities. Keep the original materials even when the height is unchanged.
    internal sealed class GroundVolume : ITerrainProfile<byte>
    {
        static readonly size3 Tile = new(48,128,48);
        static readonly TerrainBounds Area = new(new int3(-48,0,-48),new int3(48,128,48));
        readonly LandscapeGridChunk<byte> grid = new(new size3(96,128,96),Tile,
            _ => throw new InvalidDataException("Kachel fehlt"),origin:Area.Min);
        readonly ITerrainEditor<byte> editor;
        readonly TerrainPlanner<byte> planner = new();
        public string ProfileId => "full-cells";
        public int Version => 1;
        public byte Air => 0;
        public bool IsAir(byte value) => value==0;
        public int MaterialId(byte value) => value;
        public byte At(int x,int y,int z) => grid.GetWorld(x,y,z);

        public static byte[,,] Read(string path)
        {
            var codec=new VoxelCodec<ulong>("SFDI",1,8,(w,v)=>w.Write(v),r=>r.ReadUInt64());
            var target=new ContentTarget("gtd","1","OSXPlayer","6000.3.21f1","builtin");
            var level=RuntimeExport<ulong>.Load(Path.GetFullPath(path),"gtd",target,codec).Level;
            if (level.Profile.LevelId!="L5" || level.Profile.LevelVersion!="1" ||
                level.Layout.ProfileId!="full-cells" || level.Layout.ProfileVersion!="1" ||
                !level.Layout.TileSize.Equals(Tile) || !level.Layout.Origin.Equals(Area.Min) ||
                !level.Layout.ViewSize.Equals(new size3(96,128,96)) || level.Profile.Grid.VoxelMeters!=1d/3 || level.Layout.VerticalMeters!=.25)
                throw new InvalidDataException("Falsches L5-Profil");
            var cells=new byte[96,96,128];
            for(int i=0;i<2;i++)
            for(int j=0;j<2;j++)
            {
                var chunk=level.ReadOriginalTile((i-1,j-1));
                for(int x=0;x<48;x++)
                for(int z=0;z<48;z++)
                for(int y=0;y<128;y++)
                {
                    ulong v=chunk[x,y,z];
                    if(v==0) continue;
                    if ((uint)v!=0x3f800000 || v>>32 is <1 or >3)
                        throw new InvalidDataException("Unbekanntes Bodenmaterial");
                    cells[i*48+x,j*48+z,y]=(byte)(v>>32);
                }
            }
            return cells;
        }

        public GroundVolume(byte[,,] cells)
        {
            for(int i=0;i<2;i++)
            for(int j=0;j<2;j++)
            {
                var chunk=new FullChunk<byte>(Tile);
                for(int x=0;x<48;x++)
                for(int z=0;z<48;z++)
                {
                    int top=0;
                    for(int y=0;y<128;y++)
                    {
                        byte v=cells[i*48+x,j*48+z,y];
                        if(v==0) continue;
                        if(top!=y || v>3) throw new InvalidDataException("Höhle oder Überhang");
                        chunk[x,y,z]=v;
                        top++;
                    }
                    if(top<16 || top>48) throw new InvalidDataException("Höhe außerhalb des Arbeitsbereichs");
                }
                var key=(i-1,j-1);
                if(!grid.CompleteLoad(key,grid.BeginLoad(key),chunk)) throw new InvalidDataException("L5-Kachel fehlt");
            }
            editor=grid.CreateTerrainEditor();
        }

        public TerrainPlan<byte> Plan(TerrainOperation op,byte fill,bool reference=false)
        {
            if(!reference && op is TerrainOperation.Stamp<byte>)
                throw new InvalidDataException("Stempel nur im Kartenvergleich");
            var request=new TerrainRequest<byte>(Guid.NewGuid(),1,ProfileId,Version,op,Area,
                op is TerrainOperation.ReplaceMaterial ? (31,33) : (16,48),
                new TerrainLimits(8192,4,10000000),fill);
            var read=planner.Describe(request,Tile);
            if(read.Status!=TerrainStatus.Ready) throw new InvalidDataException("Außerhalb der Karte");
            var input=editor.Capture(read);
            if(input.Status!=TerrainStatus.Ready || input.Input==null) throw new InvalidDataException("Kachel fehlt");
            var plan=planner.Plan(request,input.Input,this).Plan;
            if(plan==null || plan.Changes.Count==0) throw new InvalidDataException("Keine passende Änderung");
            return plan;
        }

        public TerrainCommitResult<byte> Commit(TerrainStep<byte> step) => editor.TryCommit(step);
        public static int X(int cell) => (cell%Width-14)*3;
        public static int Z(int cell) => (cell/Width-8)*3;
        public static int SiteOf(int x,int z) => Cell(14+(int)Math.Floor(x/3d),8+(int)Math.Floor(z/3d));

        public TerrainPlan<byte> Design(Brush brush,int cell,int length)
        {
            int x=X(cell),z=Z(cell);
            var min=(x,z);
            var max=(x+length*3,z+3);
            TerrainOperation op=brush switch {
                Brush.Graben=>new TerrainOperation.Trench(new[]{min,(x+length*3,z)},3,3),
                Brush.Erdwall=>new TerrainOperation.Raise(min,max,2),
                Brush.Planieren=>new TerrainOperation.Plateau(min,max,32),
                Brush.Bauplatz=>new TerrainOperation.Plateau(min,max,33),
                Brush.Rampe=>new TerrainOperation.Ramp(min,max,31,33,false),
                Brush.Glätten=>new TerrainOperation.Smooth(min,max,1),
                Brush.Tausch=>new TerrainOperation.ReplaceMaterial(min,max,1),
                _=>throw new InvalidDataException("Werkzeug unbekannt")
            };
            return Plan(op,brush==Brush.Tausch ? (byte)2 : (byte)1);
        }

        // Project each 3x3 group before accepting the bill. A hole cannot be
        // represented by the local height renderer, even under a solid top.
        public int Project(int cell,TerrainStep<byte> step,byte[,] heights,byte[,] materials)
        {
            var values=step?.Changes.ToDictionary(c=>(c.Position.X,c.Position.Y,c.Position.Z),c=>c.After);
            int total=0;
            for(int x=X(cell);x<X(cell)+3;x++)
            for(int z=Z(cell);z<Z(cell)+3;z++)
            {
                int top=16;
                byte material=At(x,15,z);
                for(int y=16;y<48;y++)
                {
                    byte v=values!=null && values.TryGetValue((x,y,z),out byte next) ? next : At(x,y,z);
                    if(v==0) continue;
                    if(y!=top) throw new InvalidDataException("Höhle oder Überhang");
                    top++;
                    material=v;
                }
                total+=top;
                if(heights==null) continue;
                heights[x+42,z+24]=(byte)top;
                materials[x+42,z+24]=material;
            }
            return (total+4)/9;
        }
    }
}
#endif
