using static Grimbel.Map.Words;
using System;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        void Header(GameSimulation game,ConstructionSnapshot board,bool grid,Action toggle,string title,int village=0,bool weather=false)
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
                Label(x+289,15,111,T("workshopBar.wave", ("wave", m.Wave)),20,Paper,true,true);
                Paint(Art.Kessel,x+403,10,39,39);
                Label(x+444,15,55,T("workshopBar.cauldron.health", ("health", m.Cauldron), ("maximum", m.Rules.CauldronHealth)),20,m.Cauldron<=1 ? Coral : Paper,true,true);
                string phase=m.Phase switch {
                    MissionPhase.Attack=>T("workshopBar.attack"), MissionPhase.Victory=>T("workshopBar.victory"), MissionPhase.Defeat=>T("workshopBar.defeat"),
                    _=>T("workshopBar.s.until.attack", ("seconds", Math.Max(0,Deadline(game)-game.Step)*.1)) };
                if (m.ReturnBlocked) phase=T("workshopBar.return.blocked");
                else if (m.WaitingForPath) phase=T("workshopBar.wait.path");
                Sign(x+520,0,223,59);
                Paint(Art.Sanduhr,x+536,11,30,37);
                Label(x+569,16,158,phase,18,Gold,true,true);
            }
            if (Settings.resources)
            {
                Panel(x+749,0,338,59);
                Paint(Art.Stein,x+775,7,31,24);
                Paint(Art.Holz,x+923,7,31,24);
                var stock=board.Stock(village);
                var local=board.Sections.Where(s=>s.Order.Village==village);
                Label(x+813,5,104,stock.Stone.ToString(),18,Paper,true);
                Label(x+961,5,105,stock.Wood.ToString(),18,Paper,true);
                Label(x+765,28,305,T("workshopBar.reserved.stone.wood", ("stone", local.Sum(s=>s.Reserved.Stone)), ("wood", local.Sum(s=>s.Reserved.Wood))),14,Soft,true,true);
            }
            Paint(weather && game.Construction.CrossingState==Crossing.Ice ? Art.Frost : Art.Sonne,x+1100,9,41,41);
            var options=new Rect(x+1153,2,58,56);
            buttons.Add((options,OpenWorkshop));
            Paint(options.Contains(cursor) ? Art.Auswahl : Art.Normal,options.x,2,56,56);
            Paint(Art.Optionen,options.x+11,13,34,34);
            if (gearFocus && !Modal) FocusFrame(options);
            menuItems=()=>{
                Option(5,Reduced ? T("workshopBar.enable.motion") : T("workshopBar.reduce.motion"),ToggleMotion);
                Option(0,grid ? T("workshopBar.grid.off.g") : T("workshopBar.grid.on.g"),toggle);
                if (!game.IsHome) Option(1,paths ? T("workshopBar.routes.off") : T("workshopBar.routes.on"),()=>paths=!paths);
            };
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
            Label(left+233,dock+39,75,T("workshopBar.field.guide"),15,Ink,true,true);
            Label(left+233,dock+61,75,"F1",14,Ink,true,true);
            buttons.Add((new Rect(left+157,dock+2,166,125),OpenBook));
        }

        void Primary(string name,string hint,Action action,bool pauseIcon=false)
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
            if (pauseIcon)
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
            string key=slot<3 ? Shortcut(slot) : (slot+1).ToString();
            float keyWidth=Mathf.Max(21,Mathf.Min(72,10+key.Length*9));
            Box(x,y,keyWidth,22,Ink);
            Label(x,y,keyWidth,key,15,Gold,true,true);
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
                string state=part.Remnant ? T("workshopBar.ruins") : T("workshopBar.retaining.wall");
                Label(x+49,y+10,393,T("workshopBar.support.location", ("state", state), ("x", c.Cell%LastGap.Width), ("y", c.Cell/LastGap.Width), ("toX", c.Foot%LastGap.Width), ("toY", c.Foot/LastGap.Width)),16,Paper,true,true);
                if(live.Loaded(part)) Label(x+445,y+10,244,T("workshopBar.supports.slope.level.first"),16,Gold,true,true);
                else if(coop==null || owner==coop.Role) Button(x+480,y+4,200,36,T("workshopBar.remove.support"),()=>change(WorkAction.Dismantle));
                return;
            }
            bool edit=part.State!=WorkState.Done && (coop==null || owner==coop.Role);
            string who=owner==null ? "" : Words.Role(owner)+" · ";
            Label(x+49,y+10,edit ? 304 : 640,!Settings.progress ? name(part.Order) : T("workshopBar.job.progress", ("index", index+1), ("total", jobs.Length), ("owner", who), ("job", name(part.Order)), ("state", State(part.State)), ("percent", pct)),16,Paper,true,true);
            if (!edit) return;
            bool pause=part.State==WorkState.Paused;
            Button(x+357,y+4,112,36,part.Order.Urgent ? T("workshopBar.priority") : T("workshopBar.set.priority"),()=>change(WorkAction.Prioritize));
            Button(x+470,y+4,109,36,pause ? T("workshopBar.resume") : T("workshopBar.pause"),()=>change(pause ? WorkAction.Resume : WorkAction.Pause));
            Button(x+580,y+4,112,36,T("workshopBar.cancel"),()=>change(WorkAction.Cancel));
        }

        void Connection(CoopSession coop,bool home,Action<bool> saveOrLoad)
        {
            if (coop==null) return;
            var state=coop.Current;
            string role=home && !coop.Host ? T("workshopBar.guest.view.only") : Words.Role(coop.Role);
            if (coop.Host) menuItems+=()=>{
                Option(2,T("workshopBar.save.f"),()=>saveOrLoad(false));
                Option(3,T("workshopBar.load.f"),()=>saveOrLoad(true));
            };
            else menuItems+=()=>Option(2,T("workshopBar.reconnect.f"),coop.Disconnect);
            if (keys.Cell<0 || coop.SaveError!=null)
            {
                Panel(left+5,61,469,43);
                string result=coop.Host ? state.HostResult : state.GuestResult;
                // Unity serializes unset snapshot strings as empty strings on guests.
                string status=coop.SaveError ?? coop.Error ?? (!coop.Connected ? T("workshopBar.waiting") :
                    !string.IsNullOrEmpty(state.Event) ? Words.Feedback(state.Event) :
                    !string.IsNullOrEmpty(result) ? Words.Feedback(result) : T("workshopBar.connected"));
                Label(left+17,70,445,role+" · "+status,16,Paper,true,true);
            }
        }

        void Outcome(GameSimulation game,ConstructionSnapshot board)
        {
            bool won=game.Mission.Phase==MissionPhase.Victory;
            Panel(left+349,dock+7,648,112);
            Label(left+376,dock+20,600,won ? T("workshopBar.victory.the.cauldron.survived.both") : T("workshopBar.defeat.the.cauldron.was.destroyed"),23,won ? Mint : Coral,true,true);
            var done=board.Sections.Where(s=>s.State==WorkState.Done).GroupBy(s=>s.Order.Kind);
            string summary=string.Join("    ",done.Select(g=>T("workshopBar.completed", ("count", g.Count()), ("job", Title(g.Key)))));
            Label(left+364,dock+67,624,summary=="" ? T("workshopBar.no.completed.work") : summary,17,Paper,true,true);
        }

        public void Draw(MissionView view,IGrouping<int,WorkSection>[] jobs,int selected,WorkKind tool,
            bool grid,string detail,string timing,bool valid,Action<WorkKind> choose,Action confirm,
            Action<int> select,Action toggle,Action start,Action returnHome)
        {
            var game=view.Game;
            var coop=view.Coop;
            var board=view.Board;
            bool home=game.IsHome,guest=coop is { Host:false };
            Header(game,board,grid,toggle,home ? T("workshopBar.home.village") : board.Separate ? (view.LocalVillage==0 ? T("workshopBar.miefburg") : T("workshopBar.mushroom.village")) : T("workshopBar.the.last.gap"),view.LocalVillage);
            waterBook=game.Construction.Water!=null;
            if(waterBook) wading=game.Mission.Rules.Wading;
            BookContext(home ? BookMode.Home : BookMode.Classic,coop,board.Initial);
            Connection(coop,home,view.SaveOrLoad);
            if (!home && coop==null && returnHome==null)
            {
                menuItems+=()=>Option(2,T("workshopBar.network.game.n"),view.OpenNetwork);
                if (view.CanUseSolo) menuItems+=()=>Option(3,T("solo.title"),()=>OpenSolo(view,MenuFlow.Page.Solo));
                if (jobs.Length==0 && keys.Cell<0)
                    Button(left+1020,63,190,43,T("workshopBar.network.game.n"),view.OpenNetwork);
            }
            if (coop?.Room!=null)
                menuItems+=()=>Option(4,T("workshopBar.leave.game"),view.LeaveNetwork);
            if (home)
            {
                Label(left+290,16,205,T("workshopBar.seals", ("count", view.VillageSeals)),18,Gold,true);
                if (coop==null)
                {
                    Button(left+510,10,212,37,T("home.return"),()=>leaveVillage());
                    if (keys.Cell<0)
                    {
                        Panel(left+5,61,469,43);
                        Label(left+18,70,442,T("home.profile",("name",view.LocalSaves.Active.Name)),17,Paper,true,true);
                    }
                }
                else if (!guest) Button(left+510,10,212,37,T("workshopBar.to.mission.h"),view.SwitchVillage);
                else
                {
                    menuItems+=()=>Option(1,T("workshopBar.field.guide.f"),OpenBook);
                    Sign(left+365,dock+48,490,50);
                    Label(left+379,dock+60,462,T("workshopBar.q.e.rotate.wheel.to"),18,Paper,true,true);
                    Overlay(game,true);
                    Trim();
                    return;
                }
            }
            if (returnHome!=null)
            {
                menuItems+=()=>Option(4,T("workshopBar.home.village.h"),returnHome);
                if (view.SaveError!=null) Label(left+10,68,430,view.SaveError,15,Coral,true);
            }
#if GTD_V5
            else if (!home && coop==null)
                menuItems+=()=>Option(4,T("workshopBar.play.terrain"),()=>Ask(T("workshopBar.discard.game.and.start.terrain"),
                    ()=>camera.GetComponent<GapView>().GroundRequested=true));
#endif
            Bench();
            DrawExtras(game);
            bool end=game.Mission?.Finished==true;
            if (end) Outcome(game,board);
            else
            {
                string Lock(WorkKind kind) => !home && board.Sections.Any(s=>s.Order.Kind==kind && s.State!=WorkState.Cancelled) ? T("workshopBar.occupied") : null;
                string action=T("workshopBar.build", ("tool", Title(tool)));
                Func<WorkCommand,string> jobName=c=>Title(c.Kind);
                bool digging=tool==WorkKind.Trench;
#if GTD_G7
                if(view.Earth is { } earth)
                {
                    jobName=c=>c.Kind==WorkKind.Terrain ? earth.Name(c.OrderId) : Title(c.Kind);
                    if(digging) action=T("workshopBar.confirm", ("tool", BrushName(view.BrushTool)));
                    digging&=view.BrushTool==Brush.Graben;
                    float y=dock-44;
                    shields.Add(new Rect(left+339,y,653,43));
                    Panel(left+339,y,653,43);
                    Button(left+344,y+3,238,37,T("workshopBar.more.earthworks"),()=>more=true);
                    if(tool==WorkKind.Trench && view.BrushTool is Brush.Graben or Brush.Planieren)
                        EarthControls(view,y);
                    else Label(left+588,y+10,398,T("workshopBar.soil.free.reserved.fill", ("free", earth.Free), ("reserved", earth.Reserved), ("fill", earth.FreeFill)),16,Paper,true,true);
                    if(Survey!=null) SurveyPanel(view);
                    extraTools=()=>{
                        var tools=new[] { Brush.Abtragen,Brush.Aufschütten,Brush.Erdwall,Brush.Rampe,Brush.Planieren,Brush.Glätten,Brush.Füllung,Brush.Stützmauer };
                        for(int i=0;i<tools.Length;i++)
                        {
                            var brush=tools[i];
                            Button(width/2-239+244*(i%2),height/2-74+45*(i/2),234,42,BrushName(brush),
                                ()=>{ Dismiss(); view.ChooseEarth(brush); },tool==WorkKind.Trench && view.BrushTool==brush);
                        }
                    };
                }
#endif
                Tile(0,Art.Graben,T("workshopBar.trench"),digging,()=>choose(WorkKind.Trench));
                Tile(1,Art.Mauer,T("workshopBar.wall"),tool==WorkKind.Wall,()=>choose(WorkKind.Wall),Lock(WorkKind.Wall));
                Tile(2,Art.Balliste,T("workshopBar.ballista"),tool==WorkKind.TowerUpgrade,()=>choose(WorkKind.TowerUpgrade),Lock(WorkKind.TowerUpgrade));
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
                    Label(x+10,dock+72,333,T("workshopBar.cannot.build.missing.materials"),15,Ink,true,true);
                }
                else if (Settings.hints) Label(x+10,dock+72,333,tool==WorkKind.Trench ? T("workshopBar.drag.across.empty.tiles") :
                    home && coop==null ? T("home.hint") : game.Construction.IsWall(Gap) ? T("workshopBar.gap.closed") : T("workshopBar.gap.open"),15,Ink,false,true);
                Jobs(jobs,selected,select,view.Change,jobName,coop,game.Construction);
            }
            if (guest) Label(left+1010,dock+43,191,T("workshopBar.host.sets.time"),17,Soft,true,true);
            else Primary(end ? T("workshopBar.restart") : game.Paused ? game.Step==0 ? T("workshopBar.start") : T("workshopBar.resume") : T("workshopBar.pause"),
                end ? "R" : T("workshopBar.space"),start,!end && !game.Paused);
        }

        public void DrawWeather(GameSimulation game,ConstructionSnapshot board,CoopSession coop,bool soon,
            Action next,long last,Action toggle,bool grid,Action<bool> saveOrLoad)
        {
            Header(game,board,grid,toggle,T("workshopBar.weather.trial"),weather:true);
            BookContext(BookMode.Weather,coop,board.Initial);
            Connection(coop,false,saveOrLoad);
            Bench();
            bool ice=game.Construction.CrossingState==Crossing.Ice;
            string status=soon ? T("workshopBar.ice.thawing.soon") : ice ? T("workshopBar.ice.holds") :
                game.Step>=coop.ThawStep ? T("workshopBar.thawed.closed") : T("workshopBar.water.closed");
            var p=Project(MissionModels.Point(Gap));
            float wx=Mathf.Clamp(p.x-119,0,width-238),wy=Mathf.Clamp(p.y-68,106,dock-50);
            Panel(wx,wy,238,46);
            Paint(soon || game.Step>=coop.ThawStep ? Art.Tauwetter : ice ? Art.Frost : Art.Graben,wx+12,wy+6,36,34);
            Label(wx+49,wy+9,178,status,17,ice && !soon ? Mint : Gold,true,true);
            Box(p.x-6,p.y-20,12,12,soon ? Coral : Mint).rectTransform.localRotation=Quaternion.Euler(0,0,45);
            Label(left+360,dock+25,632,T("workshopBar.west.bank.trench", ("state", board.Sections.Length==0 ? T("workshopBar.weather.waiting") : State(board.Sections[0].State))),21,Paper,true,true);
            Label(left+360,dock+65,632,Diagnostic ? T("workshopBar.freeze.thaw.test.assumes.a", ("freeze", MissionRules.FrostStep), ("thaw", coop.ThawStep)) :
                T("workshopBar.during.a.thaw.only.goblins"),16,Soft,false,true);
            if (coop.Host) Primary(game.Step==last ? T("workshopBar.restart") : T("workshopBar.resume"),T("workshopBar.space"),next);
            else Label(left+1010,dock+43,191,T("workshopBar.host.sets.time"),17,Soft,true,true);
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
