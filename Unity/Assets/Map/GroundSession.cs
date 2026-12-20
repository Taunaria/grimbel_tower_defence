#if GTD_V5 || GTD_G7
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using taunaria.voxelnexus.core.chunk;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // One writer per map. Several building jobs can compete with the current
    // earthwork. Its strips share a V5 read set and must finish in plan order.
    internal sealed class GroundSession : ITerrainOrders
    {
        [Serializable] internal struct Input
        {
            public long tick;
            public WorkAction action;
            public int id, cell, length;
            public WorkKind kind;
            public Brush brush;
        }

        [Serializable] sealed class Record
        {
            public string rules;
            public long step;
            public Input[] inputs;
        }

        internal sealed class Estimate
        {
            public IReadOnlyList<TerrainStep<byte>> Steps;
            public LastGapMission Route;
            public int Soil, Fill, Recovered, Returned, Work;
            public string Summary => $"+{Recovered} Erde  +{Returned} Füllung   ·   {Work*.1f:0.0} s";
        }

        public readonly GameSimulation Game;
        public readonly GroundVolume Ground;
        public readonly byte[,] Heights=new byte[Width*3,Depth*3], MaterialsTop=new byte[Width*3,Depth*3];
        public readonly HashSet<int> Dirty=new();
        public int Soil { get; private set; }
        public int Fill { get; private set; }=36;
        public int HeldSoil { get; private set; }
        public int HeldFill { get; private set; }
        public int Order { get; private set; }
        public int LastId { get; private set; }
        public int Revision { get; private set; }
        public string Error { get; private set; }
        readonly LastGap basis=new();
        readonly List<Input> history=new();
        readonly Dictionary<int,Brush> names=new();
        Estimate current;
        TerrainCommitResult<byte> last;
        int index, sequence;

        public GroundSession(byte[,,] cells)
        {
            Ground=new GroundVolume(cells);
            Game=GameSimulation.CreateGroundMission(this);
            for(int i=0;i<Count;i++)
            {
                if(Ground.Project(i,null,Heights,MaterialsTop)!=32)
                    throw new InvalidDataException("Die Mission benötigt die L5-Startkarte flat");
                Dirty.Add(i);
            }
        }

        // A suggestion only. Replay, cancellation and free play use the same commands.
        static readonly (Brush brush,int cell,int length)[] routePlan={
            (Brush.Graben,Cell(12,7),4), (Brush.Erdwall,Cell(16,7),1),
            (Brush.Rampe,Cell(12,6),1), (Brush.Bauplatz,Cell(13,6),1)
        };

        public (Brush brush,int cell,int length)? Suggestion()
        {
            if(Order!=0 || Game.Mission.Wave!=0 || history.Count>=routePlan.Length) return null;
            for(int i=0;i<history.Count;i++)
            {
                var input=history[i];
                if(input.kind!=WorkKind.Terrain || input.action!=WorkAction.Add ||
                    (input.brush,input.cell,input.length)!=routePlan[i]) return null;
            }
            return routePlan[history.Count];
        }

        public string Name(WorkCommand command) => command.Kind switch {
            WorkKind.Terrain=>names[command.OrderId].ToString(),
            WorkKind.Repair=>"Reparatur", WorkKind.Wall=>"Mauer", _=>"Balliste"
        };

        // Preserve the fixed bypass, scenery anchors and every building pad.
        public static bool Editable(int cell)
        {
            if((uint)cell>=Count || Site(cell)!=Plot.None || Pond(cell) || Wall(cell) ||
                cell==Gap || cell==Cell(20,12) || cell==Cell(19,13) ||
                cell==Cell(2,12) || cell==Cell(3,3)) return false;
            int x=cell%Width,z=cell/Width;
            return x>1 && x<Width-2 && z>1 && z<Depth-2 &&
                (!Road(cell) || (z==7 && x>4 && x<17));
        }

        int Target(int cell,TerrainStep<byte> step)
        {
            int height=basis.Height(cell)+Ground.Project(cell,step,null,null)-32;
            if(height<2 || height>20) throw new InvalidDataException("Höhengrenze erreicht");
            return height;
        }

        public Estimate Preview(Brush brush,int cell,int length)
        {
            if(Order!=0) throw new InvalidDataException("Erst laufende Erdarbeit beenden");
            if(length<1 || length>4 || !Editable(cell) || cell%Width+length>Width ||
                !Enumerable.Range(cell,length).All(Editable))
                throw new InvalidDataException("Bauwerk, Rand oder Umweg geschützt");
            var plan=Ground.Design(brush,cell,length);
            var bill=new Estimate { Steps=plan.Partition((x,z)=>GroundVolume.SiteOf(x,z)-cell) };
            var targets=new List<(int,int,bool)>();
            foreach(var step in bill.Steps)
            {
                int site=CellOf(step);
                if(site<cell || site>=cell+length || !Editable(site))
                    throw new InvalidDataException("Außerhalb der Auswahl");
                int height=Target(site,step);
                targets.Add((site,height,height<=basis.Height(site)-3));
                bill.Work+=Math.Max(4,step.Changes.Count);
                foreach(var m in step.Materials)
                {
                    if(m.MaterialId==1) { bill.Soil+=(int)m.Added; bill.Recovered+=(int)m.Removed; }
                    else if(m.MaterialId==2) { bill.Fill+=(int)m.Added; bill.Returned+=(int)m.Removed; }
                    else throw new InvalidDataException("Material geschützt");
                }
            }
            bill.Route=Game.Mission.Forecast(targets);
            if(bill.Route.NextCell(Entrance,AttackerKind.Walker)<0)
                throw new InvalidDataException("Letzter Weg gesperrt");
            return bill;
        }

        static int CellOf(TerrainStep<byte> step)
        {
            var p=step.Changes[0].Position;
            return GroundVolume.SiteOf(p.X,p.Z);
        }

        public int Submit(Input input)
        {
            var board=Game.Construction;
            if(Game.Mission.Finished) throw new InvalidDataException("Partie beendet");
            if(history.Count>=10000) throw new InvalidDataException("Auftragslimit erreicht");
            input.tick=Game.Step;
            if(input.action==WorkAction.Add)
            {
                input.id=LastId+1;
                if(input.kind==WorkKind.Terrain)
                {
                    var bill=Preview(input.brush,input.cell,input.length);
                    if(bill.Soil>Soil || bill.Fill>Fill)
                        throw new InvalidDataException("Zu wenig Erde oder Füllung");
                    Order=input.id;
                    names.Add(Order,input.brush);
                    index=0;
                    current=bill;
                    last=null;
                    HeldSoil=bill.Soil;
                    HeldFill=bill.Fill;
                    Soil-=HeldSoil;
                    Fill-=HeldFill;
                    foreach(var step in bill.Steps)
                        Send(new WorkCommand { OrderId=Order, Action=WorkAction.Add, Kind=input.kind,
                            Cell=CellOf(step), WorkSteps=Math.Max(4,step.Changes.Count), Priority=1 });
                }
                else
                {
                    bool repair=input.kind==WorkKind.Repair;
                    if(!repair && input.kind!=WorkKind.Wall && input.kind!=WorkKind.TowerUpgrade)
                        throw new InvalidDataException("Bauauftrag ungültig");
                    if(repair && (!board.TowerDamaged || board.RepairWood==0))
                        throw new InvalidDataException("Turm ist intakt");
                    if(board.Capture().Sections.Any(s=>s.Order.Kind==input.kind && s.State!=WorkState.Cancelled) ||
                        Game.Capture().Pending.Any(p=>p.Work.Action==WorkAction.Add && p.Work.Kind==input.kind))
                        throw new InvalidDataException("Bereits beauftragt");
                    Send(new WorkCommand { Action=input.action, OrderId=input.id, Kind=input.kind,
                        Cell=input.kind==WorkKind.Wall ? Gap : Tower, Priority=1, WorkSteps=repair ? 16 : 600,
                        Cost=repair ? default : new Materials(6,2) });
                }
                LastId=input.id;
            }
            else
            {
                if(input.action is not (WorkAction.Cancel or WorkAction.Pause or WorkAction.Resume or WorkAction.Prioritize)
                    || input.id<1 || input.id>LastId) throw new InvalidDataException("Auftrag unbekannt");
                Send(new WorkCommand { Action=input.action, OrderId=input.id, Priority=sequence+2, Urgent=true });
            }
            history.Add(input);
            Error=null;
            return input.id;
        }

        void Send(WorkCommand command) => Game.Schedule(new PlanCommand { Step=Game.Step+1,
            Order=sequence++, Author="Spieler", Settlement="Dorf", Work=command });

        public bool TryConfirm(int orderId,int cell,out int height,out bool trench)
        {
            height=0;
            trench=false;
            if(Order==0 || orderId!=Order || cell!=CellOf(current.Steps[index])) return false;
            var step=current.Steps[index];
            if(last!=null) step=last.ContinueWith(step);
            if(step==null) return false;
            height=Target(cell,step);
            trench=height<=basis.Height(cell)-3;
            // The protected bypass alone cannot help a walker already inside
            // the affected stretch. Check each partial commit at its actual tick.
            if(Game.Mission.Phase==MissionPhase.Attack)
            {
                var route=Game.Mission.Forecast(new[]{(cell,height,trench)});
                foreach(var unit in Game.Mission.Capture().Attackers)
                    if(unit.Active && unit.Cell!=Goal && route.NextCell(unit.Cell,unit.Kind)<0)
                    {
                        Error="Abbruch · Gegner eingeschlossen";
                        return false;
                    }
            }
            var result=Ground.Commit(step);
            if(result.Status!=TerrainStatus.Applied)
            {
                Error="Boden geändert · neu planen";
                return false;
            }
            foreach(var m in result.Materials)
            {
                if(m.MaterialId==1) { HeldSoil-=(int)m.Added; Soil+=(int)m.Removed; }
                else { HeldFill-=(int)m.Added; Fill+=(int)m.Removed; }
            }
            Ground.Project(cell,null,Heights,MaterialsTop);
            Dirty.Add(cell);
            Revision++;
            last=result;
            if(++index==current.Steps.Count) Order=0;
            return true;
        }

        public void Cancel(int orderId)
        {
            if(Order==0 || Order!=orderId) return;
            Soil+=HeldSoil;
            Fill+=HeldFill;
            Order=HeldSoil=HeldFill=0;
            current=null;
            last=null;
        }

        public string Save() => JsonUtility.ToJson(new Record {
            rules=Game.RuleVersion, step=Game.Step, inputs=history.ToArray() });

        public static GroundSession Load(byte[,,] cells,string json)
        {
            var r=JsonUtility.FromJson<Record>(json);
            if(r==null || r.rules!="last-gap-ground-1" || r.step<0 || r.step>100000 ||
                r.inputs==null || r.inputs.Length>10000) throw new InvalidDataException("Ungültiger Spielstand");
            var session=new GroundSession(cells);
            var game=session.Game;
            game.Paused=false;
            int i=0;
            while(true)
            {
                while(i<r.inputs.Length && r.inputs[i].tick==game.Step)
                {
                    var input=r.inputs[i++];
                    if(session.Submit(input)!=input.id) throw new InvalidDataException("Auftrag abweichend");
                }
                if(game.Step==r.step) break;
                if(game.Mission.Finished) throw new InvalidDataException("Spielstand nach Spielende");
                game.Advance(SimulationTime.StepDuration);
            }
            if(i!=r.inputs.Length) throw new InvalidDataException("Ungültige Reihenfolge");
            game.Paused=true;
            return session;
        }
    }
}
#endif
