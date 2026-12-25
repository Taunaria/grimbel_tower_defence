#if GTD_G7
using System;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal sealed partial class MissionEarth
    {
        // The water bed already stores all nine column heights per field.
        // On L5 the only non-soil layers are placed fill. Keep even buried fill.
        const string GroundFormat="GTD/L5/1/full-cells/1/earth/1";

        const string LanFormat="GTD/L5/1/full-cells/1/lan/1";

        // A LAN packet already carries its clock in the enclosing snapshot. Keep
        // the ground payload stable between edits, even while water is flowing.
        internal string Packet() => Convert.ToBase64String(CaptureGround(0,0));

        internal static GameSimulation RestoreLan(SimulationSnapshot saved,string packet,MissionEarth reuse=null)
        {
            if(string.IsNullOrEmpty(packet) || saved?.Construction==null || saved.Mission?.Rules==null)
                throw new InvalidDataException("Missing LAN terrain.");
            if(reuse!=null)
            {
                // Only used on the guest after checking epoch, payload and order log.
                var game=GameSimulation.Restore(saved,LastGapMission.Version,reuse);
                if(reuse.Revision!=game.Construction.TerrainRevision || game.Construction.Water==null)
                    throw new InvalidDataException("Inconsistent LAN terrain.");
                reuse.Game=game;
                return game;
            }
            return Restore(saved,Convert.FromBase64String(packet),out _,out _,true).Game;
        }

        internal byte[] CaptureGround(long elapsed,int walking)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write(Lan ? LanFormat : GroundFormat);
            writer.Write(Lan ? (long)Revision : Game.Step);
            writer.Write(elapsed);
            writer.Write(walking);
            writer.Write(soilStock[0]);
            writer.Write(fillStock[0]);
            if(Game.Construction.Separate)
            {
                writer.Write(soilStock[1]);
                writer.Write(fillStock[1]);
            }
            for(int i=0;i<SurfaceWater.Size;i++)
            {
                int x=i%SurfaceWater.Columns, z=i/SurfaceWater.Columns, mask=0;
                for(int y=2;y<heights[x,z];y++)
                    if(volume.At(x-42,y+Datum,z-24)==2) mask|=1<<y;
                if(mask==0) continue;
                writer.Write((ushort)i);
                writer.Write(mask);
            }
            writer.Write(ushort.MaxValue);
            // Stable order also lets the reader verify the reconstructed quotes.
            writer.Write(held.Count);
            foreach(var pair in held.OrderBy(p=>p.Key.id).ThenBy(p=>p.Key.cell))
            {
                writer.Write(pair.Key.id);
                writer.Write(pair.Key.cell);
                if(Lan) writer.Write(pair.Value.Village);
                writer.Write(pair.Value.Taken);
                writer.Write(pair.Value.FillTaken);
                writer.Write(pair.Value.Bed);
            }
            return stream.ToArray();
        }

        internal static MissionEarth Restore(SimulationSnapshot saved,byte[] record,out long elapsed,out int walking,bool lan=false)
        {
            elapsed=walking=0;
            if(record==null) return Restore(saved);
            using var reader=new BinaryReader(new MemoryStream(record));
            if(reader.ReadString()!=(lan ? LanFormat : GroundFormat)) throw new InvalidDataException("Incompatible terrain.");
            var map=LastGap.Load(saved.Construction.Map);
            if(reader.ReadInt64()!=(lan ? map.Revision : saved.Step))
                throw new InvalidDataException("Incompatible terrain.");
            elapsed=reader.ReadInt64();
            walking=reader.ReadInt32();
            if(elapsed<0 || elapsed>=SimulationTime.StepDuration.Ticks || walking<0 || walking>saved.Step)
                throw new InvalidDataException("Invalid mission clock.");
            int soil=reader.ReadInt32(), fill=reader.ReadInt32();
            bool separate=saved.Construction.Separate;
            int otherSoil=separate ? reader.ReadInt32() : 0;
            int otherFill=separate ? reader.ReadInt32() : 0;
            if(map.Water==null) throw new InvalidDataException();
            var masks=new int[SurfaceWater.Size];
            int last=-1;
            while(true)
            {
                int i=reader.ReadUInt16();
                if(i==ushort.MaxValue) break;
                if(i<=last || i>=masks.Length) throw new InvalidDataException();
                masks[i]=reader.ReadInt32();
                last=i;
            }

            var basis=new LastGap();
            var cells=(byte[,,])(start??=Load(basis)).Clone();
            int available=0, remaining=InitialFill*(separate ? 2 : 1);
            for(int i=0;i<masks.Length;i++)
            {
                int x=i%SurfaceWater.Columns,z=i/SurfaceWater.Columns,cell=Cell(x/3,z/3);
                int top=map.Water.Bed(i)/SurfaceWater.Layer;
                int original=basis.Height(cell);
                if((masks[i]&~((1<<top)-4))!=0 ||
                    (!Slopes.Editable(cell) && cell!=Gap && (top!=original || masks[i]!=0)))
                    throw new InvalidDataException("Invalid material column.");
                for(int y=2;y<Math.Max(top,original);y++)
                {
                    byte value=(byte)(y>=top ? 0 : (masks[i]&(1<<y))!=0 ? 2 : 1);
                    cells[x+6,z+24,Datum+y]=value;
                    if(y<original) available++;
                    if(value==1) available--;
                    if(value==2) remaining--;
                }
            }
            if((long)soil+otherSoil!=available || (long)fill+otherFill!=remaining || soil<0 || fill<0 || otherSoil<0 || otherFill<0)
                throw new InvalidDataException("Invalid earth balance.");

            var earth=new MissionEarth(saved.Mission.Rules,cells);
            if(lan) earth.Viewer=CoopOrders.Host;
            earth.soilStock[0]=soil;
            earth.fillStock[0]=fill;
            earth.soilStock[1]=otherSoil;
            earth.fillStock[1]=otherFill;
            earth.Game=GameSimulation.Restore(saved,LastGapMission.Version,earth);
            for(int cell=0;cell<Count;cell++)
            {
                int height=earth.profiles[cell].Height;
                if(height!=map.Height(cell) || map.IsTrench(cell)!=(height<=basis.Height(cell)-3))
                    throw new InvalidDataException("Inconsistent surface.");
                int solid=(1<<height)-4;
                for(int k=0;k<9;k++)
                    solid&=masks[SurfaceWater.First(cell)+k%3+k/3*SurfaceWater.Columns];
                earth.profiles[cell]=new SoilProfile(height,solid);
            }

            var orders=saved.Mission.Commands.Concat(saved.Pending)
                .Where(c=>c.Work.Action==WorkAction.Add && c.Work.Kind==WorkKind.Terrain)
                .ToDictionary(c=>(c.Work.OrderId,c.Work.Cell),c=>Decode(c.Focus));
            foreach(var pair in orders) earth.names[pair.Key.OrderId]=pair.Value.tool;
            var open=saved.Construction.Sections.Where(s=>s.State is not (WorkState.Done or WorkState.Cancelled))
                .Select(s=>s.Order).Concat(saved.Pending.Select(c=>c.Work));
            foreach(var work in open.Where(w=>w.Kind==WorkKind.Terrain && w.Action==WorkAction.Add))
            {
                if(lan && saved.Pending.Any(c=>c.Work.Action==WorkAction.Cancel && c.Work.OrderId==work.OrderId)) continue;
                var key=(work.OrderId,work.Cell);
                if(!orders.TryGetValue(key,out var spec)) throw new InvalidDataException("Missing terrain order.");
                // A smoothing quote reads neighbours that may have changed since ordering.
                // Recreate that original read set, never silently reprice an old quote.
                if(spec.tool==Brush.Glätten)
                {
                    earth=Restore(saved,lan);
                    break;
                }
                var part=earth.Preview(spec.tool,new[]{work.Cell},spec.measure,village:work.Village).Parts[0];
                part.Village=work.Village;
                if(work.WorkSteps!=part.Work) throw new InvalidDataException();
                earth.held.Add(key,part);
            }
            if(!record.SequenceEqual(earth.CaptureGround(elapsed,walking)))
                throw new InvalidDataException("Inconsistent terrain reservations.");
            return earth;
        }
    }
}
#endif
