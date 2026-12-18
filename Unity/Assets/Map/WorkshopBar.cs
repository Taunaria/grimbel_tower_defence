using System;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        void Header(GameSimulation game,ConstructionSnapshot board,bool grid,Action toggle,string title)
        {
            BeginFrame();
            float x=left;
            Sign(x,1,266,55);
            Art(x+3,4,43,51,54,13,51,67);
            Label(x+44,12,204,title,22,Paper,true,true);
            var m=game.Mission;
            if (m!=null)
            {
                Sign(x+276,1,247,55);
                Label(x+291,14,113,$"Welle {m.Wave}/2",20,Paper,true,true);
                Art(x+409,10,42,37,691,24,53,45);
                Label(x+451,13,54,$"{m.Cauldron}/{m.Rules.CauldronHealth}",20,m.Cauldron<=1 ? Coral : Paper,true,true);
                string phase=m.Phase switch {
                    MissionPhase.Attack=>"Angriff", MissionPhase.Victory=>"Sieg", MissionPhase.Defeat=>"Niederlage",
                    _=>$"{Math.Max(0,Deadline(game)-game.Step)*.1:0.#} s bis Angriff" };
                Sign(x+531,1,226,55);
                Art(x+547,9,30,38,945,21,36,48);
                Label(x+583,15,159,phase,18,Gold,true,true);
            }
            Sign(x+765,1,257,55);
            Art(x+789,7,30,25,1156,25,47,39);
            Art(x+894,7,30,26,1248,23,47,42);
            Label(x+824,6,60,board.Free.Stone.ToString(),18,Paper,true);
            Label(x+936,6,61,board.Free.Wood.ToString(),18,Paper,true);
            Label(x+790,27,207,$"Reserviert   {board.Sections.Sum(s=>s.Reserved.Stone)} Stein   ·   {board.Sections.Sum(s=>s.Reserved.Wood)} Holz",13,Soft,true,true);
            Button(x+1032,9,85,38,grid ? "G   Aus" : "G   Raster",toggle,grid);
            if (!game.IsHome)
                Button(x+1125,9,91,38,paths ? "Wege aus" : "Wege",()=>paths=!paths,paths);
            if (paths && m!=null)
            {
                Panel(x+790,161,416,30);
                Label(x+797,115,402,"Türkis · Fußweg     Gold · Kletterer     Weiß · Plan",14,Paper,true,true);
            }
        }

        internal static long Deadline(GameSimulation game)
        {
            var m=game.Mission;
            return m.PhaseStart+SimulationTime.StepsPerSecond*
                (m.Phase==MissionPhase.Recovery ? m.Rules.RecoverySeconds : m.Rules.BuildSeconds);
        }

        void Bench()
        {
            shields.Add(new Rect(left,dock,1220,128));
            shields.Add(new Rect(left,dock-58,185,59));
            Art(left+320,dock,728,124,659,779,13,176);
            Art(left,dock-55,176,55,42,700,246,79);
            Art(left,dock,343,126,42,779,479,183);
            shields.Add(new Rect(left+1006,dock-17,211,144));
            buttons.Add((new Rect(left+165,dock+5,177,116),()=>book=true));
        }

        void Primary(string name,string hint,Action action)
        {
            float x=left+1006,y=dock;
#if UNITY_EDITOR || GRIMBEL_PLAYTEST
            var frame=new Rect(x,y-17,211,144);
            if (buttons.Any(button=>button.area.Overlaps(frame)))
                throw new InvalidOperationException("Workshop action covers another control");
#endif
            Art(x,y-17,211,144,1265,750,281,213);
            // Retain the brass frame and arrow when changing phase.
            Art(x+43,y+37,93,42,1314,836,14,56);
            if (action!=null)
            {
                var area=new Rect(x+6,y+19,195,76);
                buttons.Add((area,action));
                if (area.Contains(cursor)) Box(area.x,area.y,area.width,area.height,new Color(1,1,.6f,.14f));
            }
            Label(x+22,y+41,117,name,24,Paper,true,true);
            Label(x+12,y+94,182,hint,14,Paper,true,true);
        }

        void Tile(int slot,int icon,string title,bool active,Action click)
        {
            float x=left+352+slot*92,y=dock+10;
            var area=new Rect(x,y,85,105);
            buttons.Add((area,click));
            if (active || area.Contains(cursor))
            {
                Box(x-3,y-3,91,85,active ? Gold : Soft);
                Box(x-1,y-1,87,81,Ink);
            }
            int u=icon switch { 1=>535, 2=>681, 3=>828, 4=>975, _=>1124 };
            Art(x,y,85,79,u+5,795,106,100);
            Box(x,y,24,24,Ink);
            Label(x,y,24,(slot+1).ToString(),16,Gold,true,true);
            Label(x-2,y+80,89,title,16,active ? Gold : Paper,true,true);
        }

        void Jobs(IGrouping<int,WorkSection>[] jobs,int selected,Action<int> select,Action<WorkAction> change,
            Func<WorkCommand,string> name,CoopSession coop=null)
        {
            if (jobs.Length==0) return;
            int index=Array.FindIndex(jobs,j=>j.Key==selected);
            if (index<0) index=jobs.Length-1;
            var job=jobs[index];
            var part=job.FirstOrDefault(s=>s.State!=WorkState.Done) ?? job.First();
            int pct=(int)(100L*job.Sum(s=>s.Progress)/job.Sum(s=>s.Order.WorkSteps));
            var owner=coop==null ? null : CoopOrders.Owner(coop.Current.Snapshot,job.Key);
            float x=left+854,y=dock-104;
            Panel(x,y,360,81);
            Button(x+6,y+6,32,31,"<",()=>select(jobs[(index+jobs.Length-1)%jobs.Length].Key));
            Button(x+322,y+6,32,31,">",()=>select(jobs[(index+1)%jobs.Length].Key));
            string who=owner==null || owner!=coop.Role || part.State==WorkState.Done ? "" : owner+" · ";
            Label(x+40,y+9,280,$"{index+1}/{jobs.Length}   {who}{name(part.Order)}   ·   {State(part.State)}   {pct} %",15,Paper,true,true);
            if (part.State!=WorkState.Done && (coop==null || owner==coop.Role))
            {
                bool pause=part.State==WorkState.Paused;
                Button(x+6,y+43,114,31,part.Order.Urgent ? "Vorrang !" : "Vorrang",()=>change(WorkAction.Prioritize));
                Button(x+124,y+43,110,31,pause ? "Weiter" : "Pause",()=>change(pause ? WorkAction.Resume : WorkAction.Pause));
                Button(x+238,y+43,116,31,"Abbruch",()=>change(WorkAction.Cancel));
            }
            else Label(x+8,y+43,344,owner==null ? "Abgeschlossen" : "Auftrag von "+owner,16,Mint,true,true);
        }

        void Connection(CoopSession coop,bool home)
        {
            if (coop==null) return;
            var state=coop.Current;
            string role=home && !coop.Host ? "Gast · Nur Ansicht" : coop.Role;
            Panel(left+8,61,1204,39);
            Label(left+19,68,263,role+(coop.Connected ? " · verbunden" : " · wartet"),16,Mint,true);
            Label(left+287,69,240,coop.Host ? "F5 Speichern   ·   F9 Laden" : "F8 Neu verbinden",15,Soft);
            string result=home ? state.HostResult : $"Gastgeber {state.HostResult ?? "–"}   /   Gast {state.GuestResult ?? "–"}";
            Label(left+532,69,662,coop.Error ?? state.Event ?? result,15,Paper,true,true);
        }

        void Outcome(GameSimulation game,ConstructionSnapshot board)
        {
            bool won=game.Mission.Phase==MissionPhase.Victory;
            Label(left+376,dock+20,600,won ? "Sieg   ·   Der Kessel hält beide Wellen!" : "Niederlage   ·   Der Kessel wurde zerstört",23,won ? Mint : Coral,true,true);
            var done=board.Sections.Where(s=>s.State==WorkState.Done).GroupBy(s=>s.Order.Kind);
            string summary=string.Join("    ",done.Select(g=>$"{g.Count()} × {Title(g.Key)}"));
            Label(left+364,dock+67,624,summary=="" ? "Keine Arbeiten abgeschlossen" : summary,17,Paper,true,true);
        }

        public void Draw(MissionView view,IGrouping<int,WorkSection>[] jobs,int selected,WorkKind tool,
            bool grid,string detail,string timing,bool valid,Action<WorkKind> choose,Action confirm,
            Action<int> select,Action toggle,Action start,Action returnHome)
        {
            var game=view.Game;
            var coop=view.Coop;
            var board=view.Board;
            bool home=game.IsHome,guest=coop is { Host:false };
            Header(game,board,grid,toggle,home ? "Heimatdorf" : "Die letzte Lücke");
            Connection(coop,home);
            if (home)
            {
                Label(left+290,16,205,$"Siegel   {coop.Current.Seals.Length}",18,Gold,true);
                if (!guest) Button(left+510,10,212,37,"Zur Mission   H",view.SwitchVillage);
                else
                {
                    Sign(left+365,dock+48,490,50);
                    Label(left+379,dock+60,462,"Q / E drehen     ·     Mausrad zoomen",18,Paper,true,true);
                    Overlay(game,true);
                    Trim();
                    return;
                }
            }
            if (returnHome!=null)
            {
                Button(left+12,63,180,35,"Heimatdorf   H",returnHome);
                if (view.SaveError!=null) Label(left+206,68,263,view.SaveError,15,Coral,true);
            }
#if GTD_V5
            else if (coop==null)
                Button(left+12,63,180,35,"Gelände spielen",()=>Ask("Partie verwerfen und Gelände starten?",
                    ()=>camera.GetComponent<GapView>().GroundRequested=true));
#endif
            Bench();
            bool end=game.Mission?.Finished==true;
            if (end) Outcome(game,board);
            else
            {
                Tile(0,1,"Graben",tool==WorkKind.Trench,()=>choose(WorkKind.Trench));
                Tile(1,2,"Mauer",tool==WorkKind.Wall,()=>choose(WorkKind.Wall));
                Tile(2,3,"Balliste",tool==WorkKind.TowerUpgrade,()=>choose(WorkKind.TowerUpgrade));
                float x=left+638;
                Panel(x,dock+9,353,106);
                Label(x+10,dock+13,333,detail,16,Paper,true,true);
                Label(x+10,dock+39,333,timing,15,valid ? Mint : Gold,true,true);
                if (valid) Button(x+14,dock+68,325,38,Title(tool)+" bauen",confirm,true);
                else Label(x+10,dock+72,333,tool==WorkKind.Trench ? "Freie Felder ziehen" :
                    game.Construction.IsWall(Gap) ? "Lücke geschlossen" : "Lücke offen",15,Soft,false,true);
                Jobs(jobs,selected,select,view.Change,c=>Title(c.Kind),coop);
            }
            if (guest) Label(left+1010,dock+43,191,"Zeit beim Gastgeber",17,Soft,true,true);
            else Primary(end ? "Neustart" : game.Paused ? game.Step==0 ? "Start" : "Weiter" : "Pause",
                end ? "R" : "Leertaste",start);
        }

        public void DrawWeather(GameSimulation game,ConstructionSnapshot board,CoopSession coop,
            Action next,long last,Action toggle,bool grid)
        {
            Header(game,board,grid,toggle,"Wetterprobe");
            Connection(coop,false);
            Bench();
            bool ice=game.Construction.CrossingState==Crossing.Ice;
            bool soon=ice && coop.ThawStep-game.Step<=1;
            string status=soon ? "!  Eis taut gleich" : ice ? "Eis trägt" :
                game.Step>=coop.ThawStep ? "!  Getaut · gesperrt" : "≈  Wasser · gesperrt";
            var p=Project(MissionModels.Point(Gap));
            Panel(p.x-100,p.y-57,200,35);
            Label(p.x-96,p.y-53,192,status,17,ice && !soon ? Mint : Gold,true,true);
            if (ice && !soon)
                for (int i=0;i<3;i++)
                    Box(p.x-67,p.y-41,19,3,Mint).rectTransform.localRotation=Quaternion.Euler(0,0,i*60);
            Box(p.x-6,p.y-20,12,12,soon ? Coral : Mint).rectTransform.localRotation=Quaternion.Euler(0,0,45);
            Label(left+360,dock+25,632,"Graben am Westufer    ·    "+(board.Sections.Length==0 ? "Wartet" : State(board.Sections[0].State)),21,Paper,true,true);
            Label(left+360,dock+65,632,Diagnostic ? $"Frost {MissionRules.FrostStep}   ·   Tauwetter {coop.ThawStep}   ·   Testannahme: Ausstieg bleibt frei" :
                "Bei Tauwetter dürfen nur noch Goblins und Gegner auf dem Eis ans Ufer.",16,Soft,false,true);
            if (coop.Host) Primary(game.Step==last ? "Neustart" : "Weiter","Leertaste",next);
            else Label(left+1010,dock+43,191,"Zeit beim Gastgeber",17,Soft,true,true);
            if (paths || Diagnostic)
            {
                void Trace(int cell,int index,Color color,float offset)
                {
                    foreach (var i in WeatherPath(game,cell,index))
                    {
                        var at=Project(MissionModels.Point(i)+Vector3.forward*offset);
                        Box(at.x-3,at.y-3,6,6,color).rectTransform.localRotation=Quaternion.Euler(0,0,45);
                    }
                }
                var unit=game.Mission.Capture().Attackers.FirstOrDefault();
                if (board.Workers[0].Section>=0) Trace(board.Workers[0].Cell,0,Gold,.29f);
                Trace(unit.Active ? unit.Cell : Entrance,-1,Mint,-.29f);
            }
            Overlay(game);
            Trim();
        }
    }
}
