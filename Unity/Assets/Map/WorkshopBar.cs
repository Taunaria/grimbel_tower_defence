using System;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        void Header(GameSimulation game,ConstructionSnapshot board,bool grid,Action toggle,string title,int village=0)
        {
            BeginFrame();
            float x=left;
            Sign(x,0,270,59);
            Paint(Art.Pilze,x+7,9,47,40);
            Label(x+48,13,204,title,22,Paper,true,true);
            var m=game.Mission;
            if (m!=null)
            {
                Sign(x+277,0,237,59);
                Label(x+289,15,111,$"Welle {m.Wave}/2",20,Paper,true,true);
                Paint(Art.Kessel,x+403,10,39,39);
                Label(x+444,15,55,$"{m.Cauldron}/{m.Rules.CauldronHealth}",20,m.Cauldron<=1 ? Coral : Paper,true,true);
                string phase=m.Phase switch {
                    MissionPhase.Attack=>"Angriff", MissionPhase.Victory=>"Sieg", MissionPhase.Defeat=>"Niederlage",
                    _=>$"{Math.Max(0,Deadline(game)-game.Step)*.1:0.#} s bis Angriff" };
                Sign(x+520,0,223,59);
                Paint(Art.Sanduhr,x+536,11,30,37);
                Label(x+569,16,158,phase,18,Gold,true,true);
            }
            Panel(x+749,0,338,59);
            Paint(Art.Stein,x+775,7,31,24);
            Paint(Art.Holz,x+923,7,31,24);
            var stock=board.Stock(village);
            var local=board.Sections.Where(s=>s.Order.Village==village);
            Label(x+813,5,104,stock.Stone.ToString(),18,Paper,true);
            Label(x+961,5,105,stock.Wood.ToString(),18,Paper,true);
            Label(x+765,28,305,$"Reserviert  {local.Sum(s=>s.Reserved.Stone)} Stein  ·  {local.Sum(s=>s.Reserved.Wood)} Holz",14,Soft,true,true);
            Paint(title=="Wetterprobe" && game.Construction.CrossingState==Crossing.Ice ? Art.Frost : Art.Sonne,x+1100,9,41,41);
            var options=new Rect(x+1153,2,58,56);
            buttons.Add((options,()=>menu=true));
            Paint(options.Contains(cursor) ? Art.Auswahl : Art.Normal,options.x,2,56,56);
            Paint(Art.Optionen,options.x+11,13,34,34);
            menuItems=()=>{
                Option(5,Reduced ? "Bewegung aktivieren" : "Bewegung reduzieren",ToggleMotion);
                Option(0,grid ? "Raster aus   G" : "Raster ein   G",toggle);
                if (!game.IsHome) Option(1,paths ? "Wege aus" : "Wege ein",()=>paths=!paths);
            };
        }

        void Option(int slot,string label,Action action)
        {
            Button(width/2-239+244*(slot%2),height/2-74+45*(slot/2),234,43,label,()=>{
                Dismiss();
                action();
            });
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
            shields.Add(new Rect(left,dock-47,176,48));
            Paint(Art.Werkbank,left,dock,1220,128);
            DrawBuilder();
            Paint(Art.Pilze,left,dock+81,61,46);
            if (bookFocus && !Modal) FocusFrame(new Rect(left+157,dock+2,166,125));
            Paint(Art.Feldbuch,left+157,dock+2,166,125);
            Label(left+233,dock+39,75,"Feldbuch",15,Ink,true,true);
            Label(left+233,dock+61,75,"F1",14,Ink,true,true);
            buttons.Add((new Rect(left+157,dock+2,166,125),OpenBook));
        }

        void Primary(string name,string hint,Action action)
        {
            float x=left+1009,y=dock+13;
            var area=new Rect(x,y,202,79);
#if UNITY_EDITOR || GRIMBEL_PLAYTEST
            if (buttons.Any(button=>button.area.Overlaps(area)))
                throw new InvalidOperationException("Workshop action covers another control");
#endif
            buttons.Add((area,action));
            bool hover=area.Contains(cursor);
            Paint(Art.Start,x,y,202,79,hover && held ? Color.gray : Color.white);
            float top=y+22+(hover && held ? 2 : 0);
            Label(x+15,top+2,130,name,25,Ink,true,true);
            Label(x+15,top,130,name,25,Paper,true,true);
            if (name=="Pause")
            {
                Box(x+151,top+5,7,23,Gold);
                Box(x+164,top+5,7,23,Gold);
            }
            else
                for (int i=0;i<10;i++) Box(x+151+2*i,top+4+i*1.25f,2,25-i*2.5f,Gold);
            Box(x+41,y+79,120,21,new Color32(53,29,19,208));
            Label(x+10,y+78,182,hint,15,Paper,true,true);
        }

        void FocusFrame(Rect r)
        {
            Box(r.x,r.y,r.width,2,Mint);
            Box(r.x,r.yMax-2,r.width,2,Mint);
            Box(r.x,r.y,2,r.height,Mint);
            Box(r.xMax-2,r.y,2,r.height,Mint);
        }

        void Tile(int slot,Art icon,string title,bool active,Action click,string locked=null)
        {
            float x=left+343+slot*92,y=dock+13;
            var area=new Rect(x,y,82,102);
            bool hover=locked==null && area.Contains(cursor),pressed=hover && held;
            if (locked==null)
            {
                void Select()
                {
                    pressedSlot=slot;
                    pressedAt=Now;
                    click();
                }
                buttons.Add((area,Select));
                shortcuts[slot]=Select;
            }
            float glow=active && locked==null ? 8 : 0;
            float age=slot==pressedSlot && !Reduced && !Modal ? (float)(Now-pressedAt) : 1;
            float pulse=glow>0 && age<.30f ? 1-Mathf.SmoothStep(0,1,age/.30f) : 0;
            if (pulse>0)
                Paint(Art.Auswahl,x-10,y-10,102,102,new Color(1,.8f,.3f,pulse));
            Paint(locked!=null ? Art.Gesperrt : active ? Art.Auswahl : Art.Normal,
                x-glow,y-glow,82+2*glow,82+2*glow,hover ? Color.white : Color.Lerp(new Color(.88f,.88f,.88f),Color.white,pulse));
            float sink=pressed ? 1 : 1-Mathf.SmoothStep(0,1,age/.15f);
            Paint(icon,x+10,y+10+(Reduced ? 0 : 2*sink),62,62,
                locked!=null ? Color.gray : Color.Lerp(Color.white,Color.gray,sink));
            if (keyboardSlot==slot+1 && keys.Cell<0 && locked==null) FocusFrame(new Rect(x-3,y-3,88,88));
            Box(x,y,21,22,Ink);
            Label(x,y,21,(slot+1).ToString(),15,Gold,true,true);
            if (locked!=null)
            {
                Box(x+58,y,24,24,Ink);
                Label(x+58,y-2,24,"×",20,Coral,true,true);
            }
            Box(x-3,y+84,88,22,new Color32(53,29,19,208));
            Label(x-4,y+83,90,locked ?? title,16,locked!=null ? Coral : active ? Gold : Paper,true,true);
        }

        void Jobs(IGrouping<int,WorkSection>[] jobs,int selected,Action<int> select,Action<WorkAction> change,
            Func<WorkCommand,string> name,CoopSession coop=null,Construction live=null)
        {
            if (jobs.Length==0) return;
            int index=Array.FindIndex(jobs,j=>j.Key==selected);
            if (index<0) index=jobs.Length-1;
            var job=jobs[index];
            var part=job.FirstOrDefault(s=>s.State!=WorkState.Done) ?? job.First();
            int pct=(int)(100L*job.Sum(s=>s.Progress)/job.Sum(s=>s.Order.WorkSteps));
            var owner=coop==null ? null : CoopOrders.Owner(coop.Current.Snapshot,job.Key);
            float x=left+478,y=61;
            Panel(x,y,739,44);
            Button(x+6,y+4,39,36,"<",()=>select(jobs[(index+jobs.Length-1)%jobs.Length].Key));
            Button(x+694,y+4,39,36,">",()=>select(jobs[(index+1)%jobs.Length].Key));
            if(part.Order.Kind==WorkKind.Support && part.State==WorkState.Done)
            {
                var c=part.Order;
                string state=part.Remnant ? "Mauerrest" : "Stützmauer";
                Label(x+49,y+10,393,$"{state} ({c.Cell%LastGap.Width},{c.Cell/LastGap.Width}) → ({c.Foot%LastGap.Width},{c.Foot/LastGap.Width})",16,Paper,true,true);
                if(live.Loaded(part)) Label(x+445,y+10,244,"Trägt Hang · erst abflachen",16,Gold,true,true);
                else Button(x+480,y+4,200,36,"Stütze abreißen",()=>change(WorkAction.Dismantle));
                return;
            }
            bool edit=part.State!=WorkState.Done && (coop==null || owner==coop.Role);
            string who=owner==null ? "" : owner+" · ";
            Label(x+49,y+10,edit ? 304 : 640,$"{index+1}/{jobs.Length}   {who}{name(part.Order)}   ·   {State(part.State)}   {pct} %",16,Paper,true,true);
            if (!edit) return;
            bool pause=part.State==WorkState.Paused;
            Button(x+357,y+4,112,36,part.Order.Urgent ? "Vorrang !" : "Vorrang",()=>change(WorkAction.Prioritize));
            Button(x+470,y+4,109,36,pause ? "Weiter" : "Pause",()=>change(pause ? WorkAction.Resume : WorkAction.Pause));
            Button(x+580,y+4,112,36,"Abbruch",()=>change(WorkAction.Cancel));
        }

        void Connection(CoopSession coop,bool home,Action<bool> saveOrLoad)
        {
            if (coop==null) return;
            var state=coop.Current;
            string role=home && !coop.Host ? "Gast · Nur Ansicht" : coop.Role;
            if (coop.Host) menuItems+=()=>{
                Option(2,"Sichern   F5",()=>saveOrLoad(false));
                Option(3,"Laden   F9",()=>saveOrLoad(true));
            };
            else menuItems+=()=>Option(2,"Neu verbinden   F8",coop.Disconnect);
            if (keys.Cell<0 || coop.SaveError!=null)
            {
                Panel(left+5,61,469,43);
                string result=coop.Host ? state.HostResult : state.GuestResult;
                // Unity serializes unset snapshot strings as empty strings on guests.
                string status=coop.SaveError ?? coop.Error ?? (!coop.Connected ? "wartet" :
                    !string.IsNullOrEmpty(state.Event) ? state.Event :
                    !string.IsNullOrEmpty(result) ? result : "verbunden");
                Label(left+17,70,445,role+" · "+status,16,Paper,true,true);
            }
        }

        void Outcome(GameSimulation game,ConstructionSnapshot board)
        {
            bool won=game.Mission.Phase==MissionPhase.Victory;
            Panel(left+349,dock+7,648,112);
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
            Header(game,board,grid,toggle,home ? "Heimatdorf" : board.Separate ? (view.LocalVillage==0 ? "Miefburg" : "Pilzdorf") : "Die letzte Lücke",view.LocalVillage);
            BookContext(home ? BookMode.Home : BookMode.Classic,coop,board.Initial);
            Connection(coop,home,view.SaveOrLoad);
            if (coop==null && returnHome==null)
            {
                menuItems+=()=>Option(2,"Netzwerkspiel   N",view.OpenNetwork);
                if (jobs.Length==0 && keys.Cell<0)
                    Button(left+1020,63,190,43,"Netzwerkspiel   N",view.OpenNetwork);
            }
            if (coop?.Room!=null)
                menuItems+=()=>Option(4,"Partie verlassen",view.LeaveNetwork);
            if (home)
            {
                Label(left+290,16,205,$"Siegel   {coop.Current.Seals.Length}",18,Gold,true);
                if (!guest) Button(left+510,10,212,37,"Zur Mission   H",view.SwitchVillage);
                else
                {
                    menuItems+=()=>{
                        if (bookFocus) FocusFrame(new Rect(width/2+2,height/2-77,240,49));
                        Option(1,"Feldbuch   F1",()=>OpenBook(true));
                    };
                    Sign(left+365,dock+48,490,50);
                    Label(left+379,dock+60,462,"Q / E drehen     ·     Mausrad zoomen",18,Paper,true,true);
                    Overlay(game,true);
                    Trim();
                    return;
                }
            }
            if (returnHome!=null)
            {
                menuItems+=()=>Option(4,"Heimatdorf   H",returnHome);
                if (view.SaveError!=null) Label(left+10,68,430,view.SaveError,15,Coral,true);
            }
#if GTD_V5
            else if (coop==null)
                menuItems+=()=>Option(4,"Gelände spielen",()=>Ask("Partie verwerfen und Gelände starten?",
                    ()=>camera.GetComponent<GapView>().GroundRequested=true));
#endif
            Bench();
            bool end=game.Mission?.Finished==true;
            if (end) Outcome(game,board);
            else
            {
                string Lock(WorkKind kind) => !home && board.Sections.Any(s=>s.Order.Kind==kind && s.State!=WorkState.Cancelled) ? "Belegt" : null;
                string action=Title(tool)+" bauen";
                Func<WorkCommand,string> jobName=c=>Title(c.Kind);
                bool digging=tool==WorkKind.Trench;
#if GTD_G7
                if(view.Earth is { } earth)
                {
                    jobName=c=>c.Kind==WorkKind.Terrain ? earth.Name(c.OrderId) : Title(c.Kind);
                    if(digging) action=view.BrushTool+" bestätigen";
                    digging&=view.BrushTool==Brush.Graben;
                    float y=dock-44;
                    shields.Add(new Rect(left+339,y,653,43));
                    Panel(left+339,y,653,43);
                    Button(left+344,y+3,238,37,"Weitere Erdarbeiten",()=>more=true);
                    Label(left+588,y+10,398,$"Erde {earth.Free} frei · {earth.Reserved} reserviert · Füllung {earth.FreeFill}",16,Paper,true,true);
                    extraTools=()=>{
                        var tools=new[] { Brush.Abtragen,Brush.Aufschütten,Brush.Erdwall,Brush.Rampe,Brush.Planieren,Brush.Glätten,Brush.Füllung,Brush.Stützmauer };
                        for(int i=0;i<tools.Length;i++)
                        {
                            var brush=tools[i];
                            Button(width/2-239+244*(i%2),height/2-74+45*(i/2),234,42,brush.ToString(),
                                ()=>{ Dismiss(); view.ChooseEarth(brush); },tool==WorkKind.Trench && view.BrushTool==brush);
                        }
                    };
                }
#endif
                Tile(0,Art.Graben,"Graben",digging,()=>choose(WorkKind.Trench));
                Tile(1,Art.Mauer,"Mauer",tool==WorkKind.Wall,()=>choose(WorkKind.Wall),Lock(WorkKind.Wall));
                Tile(2,Art.Balliste,"Balliste",tool==WorkKind.TowerUpgrade,()=>choose(WorkKind.TowerUpgrade),Lock(WorkKind.TowerUpgrade));
                float x=left+638;
                Paint(Art.Pergament,x,dock+6,353,113);
                Label(x+10,dock+13,333,detail,16,Ink,true,true);
                Label(x+10,dock+39,333,timing,15,Ink,true,true);
                if (valid) Button(x+14,dock+68,325,38,action,confirm,true);
                else if (view.MaterialBlocked)
                {
                    // Explain a blocked attempt locally. Never submit the disabled order.
                    var area=new Rect(x+14,dock+68,325,38);
                    buttons.Add((area,()=>Builder.Offer(BuilderEvent.Shortage)));
                    Label(x+10,dock+72,333,"Bau gesperrt · Material fehlt",15,Ink,true,true);
                }
                else Label(x+10,dock+72,333,tool==WorkKind.Trench ? "Freie Felder ziehen" :
                    game.Construction.IsWall(Gap) ? "Lücke geschlossen" : "Lücke offen",15,Ink,false,true);
                Jobs(jobs,selected,select,view.Change,jobName,coop,game.Construction);
            }
            if (guest) Label(left+1010,dock+43,191,"Zeit beim Gastgeber",17,Soft,true,true);
            else Primary(end ? "Neustart" : game.Paused ? game.Step==0 ? "Start" : "Weiter" : "Pause",
                end ? "R" : "Leertaste",start);
        }

        public void DrawWeather(GameSimulation game,ConstructionSnapshot board,CoopSession coop,bool soon,
            Action next,long last,Action toggle,bool grid,Action<bool> saveOrLoad)
        {
            Header(game,board,grid,toggle,"Wetterprobe");
            BookContext(BookMode.Weather,coop,board.Initial);
            Connection(coop,false,saveOrLoad);
            Bench();
            bool ice=game.Construction.CrossingState==Crossing.Ice;
            string status=soon ? "!  Eis taut gleich" : ice ? "Eis trägt" :
                game.Step>=coop.ThawStep ? "!  Getaut · gesperrt" : "Wasser · gesperrt";
            var p=Project(MissionModels.Point(Gap));
            float wx=Mathf.Clamp(p.x-119,0,width-238),wy=Mathf.Clamp(p.y-68,106,dock-50);
            Panel(wx,wy,238,46);
            Paint(soon || game.Step>=coop.ThawStep ? Art.Tauwetter : ice ? Art.Frost : Art.Graben,wx+12,wy+6,36,34);
            Label(wx+49,wy+9,178,status,17,ice && !soon ? Mint : Gold,true,true);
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
            SpeechBubble(null);
            Overlay(game);
            Trim();
        }
    }
}
