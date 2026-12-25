using static Grimbel.Map.Words;
#if GTD_G7
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using VoxelNexus.Unity;
using Grimbel.Simulation;
using taunaria.voxelnexus.core.chunk;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // One section covers exactly nine columns and never splits a storage tile.
    // Quotes hold no live handles to the editor. Re-capture at the worker's tick
    // so unrelated edits on the same tile do not invalidate each other.
    internal sealed partial class MissionEarth : ICoopTerrain, IWaterGround
    {
        internal sealed class Section
        {
            public int Village, Cell, Height, Measure, Taken, Returned, FillTaken, FillReturned;
            public SoilProfile Profile;
            public readonly byte[] Bed=new byte[9];
            public bool Trench;
            public TerrainStep<byte> Step;
            public Task<SurfacePart[]> Prepared;
            public int Revision;
            public int Work => Math.Max(4,Step.Changes.Count);
        }

        internal sealed class Quote
        {
            public Brush Tool;
            public Section[] Parts;
            public string Focus => ToolId(Tool) + (Parts[0].Measure==0 ? "" : "."+Parts[0].Measure);
            public IEnumerable<WorkCommand> Commands(int id) => Parts.Select(part=>new WorkCommand {
                OrderId=id, Action=WorkAction.Add, Kind=WorkKind.Terrain,
                Cell=part.Cell, WorkSteps=part.Work, Priority=1 });
            public int Cost => Parts.Sum(p=>p.Taken);
            public int FillCost => Parts.Sum(p=>p.FillTaken);
            public int FillYield => Parts.Sum(p=>p.FillReturned);
            public int Yield => Parts.Sum(p=>p.Returned);
        }

        const int Datum=26; // L5 layer 32 is the mission's 1.50 m plain.
        static byte[,,] start;
        readonly GroundVolume volume;
        readonly LastGap basis=new();
        readonly Dictionary<(int id,int cell),Section> held=new();
        readonly Dictionary<int,Brush> names=new();
        byte[,] heights=new byte[Width*3,Depth*3], materials=new byte[Width*3,Depth*3];
        internal GroundSurface Surface { get; private set; }
        internal GameSimulation Game { get; private set; }
        readonly SoilProfile[] profiles = new SoilProfile[Count];
        public int HeightAt(int x,int z) => heights[x,z];
        public SoilProfile Current(int cell) => profiles[cell];
        public SoilProfile Target(int id,int cell) => held[(id,cell)].Profile;
        internal const int InitialFill=36;
        readonly int[] fillStock={InitialFill,0}, soilStock=new int[2];
        internal string Viewer;
        internal bool Lan => Viewer!=null;
        int Local => CoopOrders.Village(Game.Allies,Viewer);
        internal int Fill => fillStock[Local];
        internal int FreeFill => FreeFilling(Local);
        internal int Soil => soilStock[Local];
        internal int Reserved => ReservedSoil(Local);
        int ReservedSoil(int village) => held.Values.Where(p=>p.Village==village).Sum(p=>p.Taken);
        internal int FreeFilling(int village) => fillStock[village]-held.Values.Where(p=>p.Village==village).Sum(p=>p.FillTaken);
        internal int FreeSoil(int village) => soilStock[village]-ReservedSoil(village);
        internal int Revision => Game.Construction.TerrainRevision;
        internal int Free => Soil-Reserved;
        Func<string> failure;
        internal string Error => failure?.Invoke();
        internal string Name(int id) => BrushName(names[id]);

        static byte[,,] Load(LastGap map)
        {
            var cells=GroundVolume.Read(Path.Combine(Application.streamingAssetsPath,"L5"));
            for(int x=0;x<96;x++)
            for(int z=0;z<96;z++)
            {
                int cell=GroundVolume.SiteOf(x-48,z-48);
                int top=cell<0 ? 32 : Datum+map.Height(cell);
                for(int y=0;y<128;y++)
                {
                    if(cells[x,z,y]!=(y<32 ? 1 : 0)) throw new InvalidDataException("L5 flat erwartet");
                    if(y>=top) cells[x,z,y]=0;
                    else if(y>=32) cells[x,z,y]=1;
                }
            }
            return cells;
        }

        internal MissionEarth(MissionRules rules=null,byte[,,] cells=null,bool separate=false,CoopSeat allies=default)
        {
            volume=new GroundVolume(cells ?? (start??=Load(basis)));
            if(separate) fillStock[1]=InitialFill;
            Game=GameSimulation.CreateMission(758,new Materials(6,2),rules,separate,allies,this);
            for(int i=0;i<Count;i++) profiles[i]=new SoilProfile(Project(i,null,heights,materials));
        }

        // Checking archive rows only needs the terrain capabilities. Never advance that board.
        internal static ITerrainOrders ValidationGround() => new Forecast();

        // Stable, language-independent identifiers in the existing command focus field.
        internal static string ToolId(Brush tool) => tool switch
        {
            Brush.Graben=>"dig", Brush.Erdwall=>"bank", Brush.Rampe=>"ramp",
            Brush.Planieren=>"level", Brush.Glätten=>"smooth", Brush.Abtragen=>"cut",
            Brush.Aufschütten=>"raise", Brush.Füllung=>"fill", _=>throw new InvalidDataException()
        };

        static (Brush tool,int measure) Decode(string focus)
        {
            var fields=(focus ?? "").Split('.');
            var tool=fields[0] switch
            {
                "dig"=>Brush.Graben, "bank"=>Brush.Erdwall, "ramp"=>Brush.Rampe,
                "level"=>Brush.Planieren, "smooth"=>Brush.Glätten, "cut"=>Brush.Abtragen,
                "raise"=>Brush.Aufschütten, "fill"=>Brush.Füllung, _=>throw new InvalidDataException()
            };
            int measure=0;
            if(fields.Length>2 || fields.Length==2 && !int.TryParse(fields[1],out measure))
                throw new InvalidDataException();
            return (tool,measure);
        }

        // Old solo archives have no material layers. Reconstruct them in isolation.
        internal static MissionEarth Restore(SimulationSnapshot saved,bool lan=false)
        {
            var earth=new MissionEarth(saved.Mission.Rules,null,saved.Construction.Separate,saved.Allies);
            if(lan)
                earth.Viewer=CoopOrders.Host;
            var restored=GameSimulation.Restore(saved,LastGapMission.Version,earth);
            var commands=saved.Mission.Commands.Concat(saved.Pending).ToArray();
            if (restored.Construction.Water==null) throw new InvalidDataException();
            if (commands.Any(c=>c.Work.Kind==WorkKind.Terrain))
            {
                earth.Game.Paused=false;
                foreach (var command in commands)
                {
                    if (command.Step>saved.Step+1) throw new InvalidDataException();
                    earth.AdvanceTo(command.Step-1);
                    var work=command.Work;
                    if (work.Kind==WorkKind.Terrain && work.Action==WorkAction.Add)
                    {
                        var (tool,measure)=Decode(command.Focus);
                        var part=earth.Preview(tool,new[]{work.Cell},measure,village:work.Village).Parts[0];
                        part.Village=work.Village;
                        if (part.Work!=work.WorkSteps) throw new InvalidDataException();
                        earth.names[work.OrderId]=tool;
                        earth.held.Add((work.OrderId,work.Cell),part);
                    }
                    if(work.Action==WorkAction.Cancel && lan) earth.Cancel(work.OrderId);
                    earth.Game.Schedule(command);
                }
                earth.AdvanceTo(saved.Step);
                var expected=LastGap.Load(saved.Construction.Map);
                var actual=LastGap.Load(earth.Game.Construction.Capture().Map);
                if (!actual.Save(legacyWater:true).SequenceEqual(expected.Save(legacyWater:true)))
                    throw new InvalidDataException();
            }
            earth.Game=restored;
            return earth;
        }

        void AdvanceTo(long step)
        {
            while (Game.Step<step)
            {
                if (Game.Mission.Finished) throw new InvalidDataException();
                Game.Advance(SimulationTime.StepDuration);
            }
        }

        internal void Show(GapView land)
        {
            Surface=land.OpenGround();
            Surface.Apply(new GroundSurface.Samples(heights,materials),LastGap.Load(Game.Construction.Capture().Map));
        }

        internal void Prepare(ConstructionSnapshot board)
        {
            foreach(var worker in board.Workers)
            {
                if(worker.Section<0) continue;
                var order=board.Sections[worker.Section].Order;
                if(order.Kind!=WorkKind.Terrain || !held.TryGetValue((order.OrderId,order.Cell),out var part) ||
                    part.Prepared!=null && part.Revision==Surface.Published) continue;
                var h=(byte[,])heights.Clone();
                var m=(byte[,])materials.Clone();
                Project(part.Cell,part.Step,h,m);
                part.Revision=Surface.Published;
                part.Prepared=Surface.Prepare(new GroundSurface.Samples(h,m),part.Cell);
            }
        }

        internal void Hide()
        {
            Surface?.Dispose();
            Surface=null;
        }

        int Project(int cell,TerrainStep<byte> step,byte[,] h,byte[,] m)
        {
            int height=volume.Project(cell,step,h,m)-Datum;
            int x=cell%Width*3,z=cell/Width*3;
            for(int a=x;a<x+3;a++)
            for(int b=z;b<z+3;b++)
            {
                int value=h[a,b]-Datum;
                if(value<2 || value>20) throw Problem("missionEarth.height.limit.reached");
                h[a,b]=(byte)value;
            }
            return height;
        }

        internal bool Available(int cell,Brush tool)
        {
            if(tool==Brush.Stützmauer) return Slopes.Editable(cell);
            if(!GroundSession.Editable(cell) && !(cell==Gap && tool==Brush.Graben)) return false;
            if(Game.Construction.IsWall(cell) || held.Keys.Any(k=>k.cell==cell)) return false;
            if(tool==Brush.Graben && Game.Construction.IsTrench(cell)) return false;
            return cell!=Gap || !Game.Construction.Capture().Sections.Any(s=>s.Order.Kind==WorkKind.Wall &&
                s.State!=WorkState.Cancelled) && !Game.Capture().Pending.Any(p=>p.Work.Kind==WorkKind.Wall);
        }

        Section Plan(Brush tool,int cell,int measure)
        {
            if(measure!=0 && !(tool==Brush.Graben && measure is >=1 and <=4 ||
                tool==Brush.Planieren && measure is >=2 and <=20))
                throw Problem("missionEarth.height.limit.reached");
            int x=GroundVolume.X(cell),z=GroundVolume.Z(cell);
            var min=(x,z);
            var max=(x+3,z+3);
            TerrainOperation op=tool switch {
                Brush.Graben=>new TerrainOperation.Trench(new[]{min,(x+3,z)},3,measure==0 ? 3 : measure),
                Brush.Abtragen=>new TerrainOperation.Trench(new[]{min,(x+3,z)},3,1),
                Brush.Aufschütten=>new TerrainOperation.Raise(min,max,1),
                Brush.Erdwall or Brush.Füllung=>new TerrainOperation.Raise(min,max,2),
                Brush.Rampe=>new TerrainOperation.Ramp(min,max,31,33,false),
                Brush.Planieren=>new TerrainOperation.Plateau(min,max,measure==0 ? 32 : Datum+measure),
                Brush.Glätten=>new TerrainOperation.Smooth(min,max,1),
                _=>throw Problem("missionEarth.unknown.tool")
            };
            var step=volume.Plan(op,tool==Brush.Füllung ? (byte)2 : (byte)1).Whole();
            var part=new Section { Cell=cell, Step=step, Measure=measure };
            foreach(var change in step.Changes)
            {
                var p=change.Position;
                if(GroundVolume.SiteOf(p.X,p.Z)!=cell || change.Before>2 || change.After>2)
                    throw Problem("missionEarth.protected.material.or.tile");
                if(change.After==1) part.Taken++;
                if(change.Before==1) part.Returned++;
                if(change.After==2) part.FillTaken++;
                if(change.Before==2) part.FillReturned++;
            }
            var projected=new byte[Width*3,Depth*3];
            part.Height=Project(cell,step,projected,new byte[Width*3,Depth*3]);
            for(int i=0;i<9;i++) part.Bed[i]=projected[cell%Width*3+i%3,cell/Width*3+i/3];
            // A thin cap must not strengthen an exposed layer of ordinary soil.
            var changed=step.Changes.ToDictionary(c=>(c.Position.X,c.Position.Y,c.Position.Z),c=>c.After);
            int fill=0;
            for(int y=2;y<part.Height;y++)
            {
                bool solidFill=true;
                for(int a=x;a<x+3 && solidFill;a++)
                for(int b=z;b<z+3;b++)
                {
                    byte value=changed.TryGetValue((a,Datum+y,b),out var after) ? after : volume.At(a,Datum+y,b);
                    if(value!=2) { solidFill=false; break; }
                }
                if(solidFill) fill|=1<<y;
            }
            part.Profile=new SoilProfile(part.Height,fill);
            part.Trench=part.Height<=basis.Height(cell)-3;
            return part;
        }

        internal Quote Preview(Brush tool,int[] cells,int measure=0,bool inspect=false,int village=0)
        {
            if(cells.Length==0 || cells.Distinct().Count()!=cells.Length || cells.Any(c=>!Available(c,tool)))
                throw Problem("missionEarth.tile.protected.or.occupied");
            var quote=new Quote { Tool=tool, Parts=cells.Select(c=>Plan(tool,c,measure)).ToArray() };
            if(inspect) return quote;
            if(quote.FillCost>FreeFilling(village)) throw Problem("missionEarth.need.more.fill", ("amount", quote.FillCost-FreeFilling(village)));
            if(quote.Cost>FreeSoil(village)) throw Problem("missionEarth.need.more.soil", ("amount", quote.Cost-FreeSoil(village)));
            return quote;
        }

        OrderResult ICoopTerrain.Reserve(CoopRequest request,int id,int village,out WorkCommand[] orders,out string focus)
        {
            orders=null;
            focus=null;
            try
            {
                var tool=request.Kind==WorkKind.Trench ? Brush.Graben : Decode(request.Tool).tool;
                if(request.Kind==WorkKind.Terrain && ToolId(tool)!=request.Tool) return OrderResult.Invalid;
                if(request.Cells.Any(c=>!Available(c,tool))) return OrderResult.Occupied;
                if(request.Kind==WorkKind.Terrain && request.TerrainRevision!=Revision) return OrderResult.Changed;
                var quote=Preview(tool,request.Cells,request.Measure,inspect:true);
                if(quote.Cost>FreeSoil(village) || quote.FillCost>FreeFilling(village)) return OrderResult.Insufficient;
                orders=quote.Commands(id).ToArray();
                focus=quote.Focus;
                Reserve(id,quote,village);
                return OrderResult.Accepted;
            }
            catch(InvalidDataException) { return OrderResult.Invalid; }
        }

        internal void Reserve(int id,Quote quote,int village=0)
        {
            names.Add(id,quote.Tool);
            foreach(var part in quote.Parts)
            {
                part.Village=village;
                held.Add((id,part.Cell),part);
            }
            failure=null;
        }

        public void Cancel(int orderId)
        {
            foreach(var key in held.Keys.Where(k=>k.id==orderId).ToArray()) held.Remove(key);
        }

        public bool TryConfirm(int orderId,int cell,out int height,out bool trench)
        {
            height=0;
            trench=false;
            if(!held.TryGetValue((orderId,cell),out var part)) return false;
            try
            {
                var current=Plan(names[orderId],cell,part.Measure);
                if(!current.Step.Changes.SequenceEqual(part.Step.Changes) || current.Height!=part.Height)
                    throw Problem("missionEarth.ground.changed.replan");
                // A temporary flood must not cancel the very work that can drain it.
                if(!RouteOpen(Game,part))
                    throw Problem("missionEarth.last.route.blocked");
                var next=Game.Construction.PreviewSurface(cell,part.Height,part.Trench);
                var h=(byte[,])heights.Clone();
                var m=(byte[,])materials.Clone();
                Project(cell,current.Step,h,m);
                bool Commit() => volume.Commit(current.Step).Status==TerrainStatus.Applied;
                bool applied=Surface==null ? Commit() : Surface.Apply(new GroundSurface.Samples(h,m),next,cell,
                    Commit,part.Revision==Surface.Published ? part.Prepared : null);
                if(!applied)
                    throw Problem("missionEarth.tile.changed.replan");
                heights=h;
                materials=m;
                soilStock[part.Village]+=part.Returned-part.Taken;
                fillStock[part.Village]+=part.FillReturned-part.FillTaken;
                profiles[cell]=part.Profile;
                held.Remove((orderId,cell));
                height=part.Height;
                trench=part.Trench;
                return true;
            }
            catch(InvalidDataException e)
            {
                failure=Words.Reason(e);
                return false; // Construction cancels the rest and releases its reservations.
            }
        }

        static bool RouteOpen(GameSimulation game,Section part)
        {
            var route=game.Mission.Forecast(new[]{(part.Cell,part.Height,part.Trench)},dry:true);
            return route.NextCell(Entrance,AttackerKind.Walker)>=0 &&
                !game.Mission.Capture().Attackers.Any(a=>a.Active && a.Cell!=Goal && route.NextCell(a.Cell,a.Kind)<0);
        }

        internal GameSimulation ProjectOrder(Quote quote,int id,int sequence)
        {
            var state=Game.Capture();
            GameSimulation copy;
            // Smoothing reads neighbouring columns again at completion. Replay into
            // an independent voxel board so intervening edits can invalidate it.
            if((quote.Tool==Brush.Glätten && (held.Count>0 || quote.Parts.Length>1)) ||
                held.Keys.Any(k=>names[k.id]==Brush.Glätten))
            {
                var isolated=Restore(state,Lan);
                isolated.Viewer=Viewer;
                isolated.Reserve(id,isolated.Preview(quote.Tool,quote.Parts.Select(p=>p.Cell).ToArray(),quote.Parts[0].Measure,village:Local),Local);
                copy=isolated.Game;
            }
            else
            {
                var ground=(Forecast)Prediction();
                foreach(var part in quote.Parts) ground.Parts.Add((id,part.Cell),part);
                copy=ground.Simulation=GameSimulation.Restore(state,Game.RuleVersion,ground);
            }
            foreach(var command in quote.Commands(id))
            {
                var work=command;
                work.Village=Local;
                copy.Schedule(new PlanCommand { Step=copy.Step+1, Order=sequence++, Author=Viewer ?? "Spieler",
                    Settlement=state.Construction.Separate ? "Dorf "+(Local+1) : "Dorf", Focus=quote.Focus, Work=work });
            }
            return copy;
        }

        // Predictions may advance a private simulation. They never touch Unity or V5.
        sealed class Forecast : ISlopeOrders, IWaterGround
        {
            internal readonly Dictionary<(int,int),Section> Parts=new();
            internal SoilProfile[] Profiles;
            internal byte[,] Heights;
            internal GameSimulation Simulation;
            public int HeightAt(int x,int z) => Heights[x,z];
            public SoilProfile Current(int cell) => Profiles[cell];
            public SoilProfile Target(int id,int cell) => Parts[(id,cell)].Profile;
            public void Cancel(int id) { }
            public bool TryConfirm(int id,int cell,out int height,out bool trench)
            {
                var part=Parts[(id,cell)];
                height=part.Height;
                trench=part.Trench;
                if(Simulation!=null && !RouteOpen(Simulation,part)) return false;
                for(int i=0;i<9;i++) Heights[cell%Width*3+i%3,cell/Width*3+i/3]=part.Bed[i];
                Profiles[cell]=part.Profile;
                return true;
            }
        }

        public ITerrainOrders Prediction()
        {
            var copy=new Forecast { Profiles=(SoilProfile[])profiles.Clone(), Heights=(byte[,])heights.Clone() };
            foreach(var entry in held) copy.Parts.Add(entry.Key,entry.Value);
            return copy;
        }
    }
}
#endif
