using static Grimbel.Map.Words;
#if GTD_V5
using System;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal sealed class GroundView : IDisposable
    {
        readonly byte[,,] start;
        readonly Camera camera;
        readonly GapView land;
        readonly MissionModels models=new();
        readonly MissionHud hud;
#if GRIMBEL_PLAYTEST
        internal MissionHud Hud => hud;
#endif
        readonly string savePath=Path.Combine(Application.persistentDataPath,"last-gap-ground-1.json");
        internal readonly GroundSurface Surface;
        internal GroundSession Session { get; private set; }
        public GameSimulation Game=>Session.Game;
        public GroundSession.Estimate Bill { get; private set; }
        public int CellSelected { get; private set; }=-1;
        public int Selected;
        public int Hover { get; private set; }=-1;
        public SimulationSnapshot Snapshot { get; private set; }
        bool pendingNotice;
        public Brush Tool { get; private set; }
        public int Length { get; private set; }=1;
        public bool Ready { get; private set; }
        public string Notice { get; private set; }
        public float Angle=-12;
        float zoom=1;
        long elapsed;
        LastGap confirmedMap;
        bool grid;
        public bool Grid=>grid;
        public void ToggleGrid() => land.ShowGrid(grid=!grid);
        public WorkKind Kind { get; private set; }
        public string Timing { get; private set; }
        public bool CanBuild { get; private set; }
        public int Number=>Kind==WorkKind.Wall ? 2 : Kind==WorkKind.TowerUpgrade ? 3 :
            Tool==Brush.Graben ? 1 : Tool==Brush.Erdwall ? 4 : Tool==Brush.Rampe ? 5 : 0;

        public void Select(int n)
        {
            if(n<1 || n>5) return;
            Choose(n==4 ? Brush.Erdwall : n==5 ? Brush.Rampe : Brush.Graben,Length);
            if(n!=2 && n!=3) return;
            Kind=n==2 ? WorkKind.Wall : WorkKind.TowerUpgrade;
            Notice=n==2 ? T("groundView.wall.in.the.gap") : T("groundView.ballista.on.the.watchtower");
            Forecast();
        }

        string WorkTime => T("groundView.s.work", ("seconds", (Bill?.Work ?? WorkCommand.Build(1,Kind,0).WorkSteps)*.1));
        long projectedFinish, forecastAt;
        void Forecast()
        {
            CanBuild=false;
            try
            {
                // Replay into a private terrain volume. No preview may reserve real material.
                var copy=GroundSession.Load(start,Session.Save());
                int id=copy.Submit(new GroundSession.Input { action=WorkAction.Add, kind=Kind,
                    brush=Tool, cell=CellSelected, length=Length });
                forecastAt=Game.Step;
                Timing=MissionView.Estimate(copy.Game,id,out projectedFinish);
                if(projectedFinish<0) Timing=WorkTime+" · "+Timing;
                CanBuild=true;
            }
            catch(InvalidDataException e) { Timing=e.Message; }
        }

        public GroundView(GapView land,Camera camera,Material material,byte[,,] cells)
        {
            this.land=land;
            this.camera=camera;
            start=cells;
            hud=new MissionHud(camera);
            models.SuppressGestures=()=>hud.SuppressGestures;
            Surface=new GroundSurface(land,material);
            Restart();
        }

        public void Restart() => Bind(new GroundSession(start));
        public void Load(string data) => Bind(GroundSession.Load(start,data));

        void Bind(GroundSession next)
        {
            hud.Reset();
            Session=next;
            Ready=false;
            Snapshot=null;
            Hover=-1;
            models.Reset();
            land.ShowGrid(grid=false);
            elapsed=0;
            confirmedMap=LastGap.Load(Game.Construction.Capture().Map);
            Selected=Session.LastId;
            Choose(Brush.Graben,1);
            Frame();
        }

        public void SaveFile(bool save) => SaveFile(save,savePath);

        internal void SaveFile(bool save,string savePath)
        {
            try
            {
                if(save)
                {
                    File.WriteAllText(savePath+".tmp",Session.Save());
                    if(File.Exists(savePath)) File.Replace(savePath+".tmp",savePath,null);
                    else File.Move(savePath+".tmp",savePath);
                }
                else Load(File.ReadAllText(savePath));
                pendingNotice=false;
                Notice=save ? T("groundView.terrain.saved") : T("groundView.loaded.paused");
            }
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                Notice=T("groundView.save.unavailable");
                Debug.LogWarning(e.Message);
            }
        }

        public void Choose(Brush brush,int length)
        {
            hud.Keys.Clear();
            Timing=T("groundView.tiles.east.no.cost.until");
            CanBuild=false;
            Kind=WorkKind.Terrain;
            Tool=brush;
            Length=length;
            CellSelected=-1;
            Bill=null;
            pendingNotice=false;
            Notice=T("groundView.choose.starting.tile.on.map", ("tool", BrushName(brush)));
        }

        public void Suggest()
        {
            if(Session.Suggestion() is not { } next) return;
            Choose(next.brush,next.length);
            Preview(next.cell);
        }

        public void Preview(int cell)
        {
            pendingNotice=false;
            if(Kind!=WorkKind.Terrain) return;
            CellSelected=cell;
            CanBuild=false;
            Timing="";
            Bill=null;
            try
            {
                Bill=Session.Preview(Tool,cell,Length);
                Notice=T("groundView.soil.fill", ("tool", BrushName(Tool)), ("cost", Bill.Soil), ("recovered", Bill.Recovered), ("fill", Bill.Fill), ("returned", Bill.Returned));
                Forecast();
            }
            catch(InvalidDataException e) { pendingNotice=false; Notice=e.Message; }
        }

        public void Place(WorkKind kind)
        {
            if(kind==WorkKind.Terrain && Bill==null) return;
            Issue(new GroundSession.Input { action=WorkAction.Add, kind=kind, brush=Tool,
                cell=CellSelected, length=Length });
        }

        public void Change(WorkAction action) =>
            Issue(new GroundSession.Input { action=action, id=Selected });

        void Issue(GroundSession.Input input)
        {
            try
            {
                Selected=Session.Submit(input);
                models.Interrupt();
                if (input.action==WorkAction.Add) hud.Builder.Offer(BuilderEvent.Build);
                CanBuild=false;
                Timing="";
                Bill=null;
                CellSelected=-1;
                Snapshot=null;
                pendingNotice=true;
                Notice=T("groundView.order.queued");
            }
            catch(InvalidDataException e) { pendingNotice=false; Notice=e.Message; }
        }

        public void Toggle() { if(Game.Mission.Finished) AskRestart(); else Game.Paused=!Game.Paused; }
        public void Advance(TimeSpan span)
        {
            if (Game.Paused) return;
            if (Game.Mission?.Finished==true) { models.FinishEffects(span); return; }
            elapsed+=span.Ticks;
            var step=SimulationTime.StepDuration;
            while(elapsed>=step.Ticks && !Game.Mission.Finished)
            {
                elapsed-=step.Ticks;
                if(pendingNotice) { Notice=""; pendingNotice=false; }
                int revision=Session.Revision;
                var change=Game.Advance(step)[0];
                // Preserve intermediate hits and completions even across a slow frame.
                Snapshot=Game.Capture();
                if (change.CompletedSections.Count>0) hud.CheckCompletion(Snapshot.Construction,change.CompletedSections);
                if (Session.Revision!=revision) confirmedMap=LastGap.Load(Snapshot.Construction.Map);
                models.Pose(Snapshot.Construction,Game,confirmedMap,change.Mission.Value.ShotTarget);
                if(CanBuild && !Game.Mission.Finished)
                {
                    if(Game.Mission.Phase==MissionPhase.Attack) Timing=WorkTime+T("groundView.under.attack");
                    else if(projectedFinish>=0)
                    {
                        long duration=projectedFinish-forecastAt;
                        Timing=Game.Step+duration<MissionHud.Deadline(Game) ? T("groundView.about.s.ready.before.attack", ("seconds", duration*.1)) : T("groundView.about.s.ready.after.attack", ("seconds", duration*.1));
                    }
                }
                if(Session.Revision!=revision)
                {
                    Bill=null;
                    CellSelected=-1;
                    CanBuild=false;
                    Timing="";
                    Notice=T("groundView.pick.next.target");
                }
            }
        }

        internal bool HandleHud(Vector3 mouse,bool pressed) => hud.Input(mouse,pressed && Ready);

        void AskRestart() => hud.Ask(T("groundView.discard.terrain.game.and.restart"),Restart);

        public void Update()
        {
            bool modal=hud.ReadOverlay();
            Vector3 mouse=Input.mousePosition;
            bool pressed=Input.GetMouseButtonDown(0);
            bool over=HandleHud(mouse,pressed && (!modal || hud.Modal));
            if(!modal && !hud.Modal && Ready)
            {
                if(Input.GetKeyDown(KeyCode.R)) AskRestart();
                if(Input.GetKeyDown(KeyCode.F5)) SaveFile(true);
                if(Input.GetKeyDown(KeyCode.F9)) SaveFile(false);
                if(Input.GetKeyDown(KeyCode.Space)) Toggle();
                if(Input.GetKeyDown(KeyCode.G)) ToggleGrid();
                if(Input.GetKeyDown(KeyCode.Escape) || (!over && Input.GetMouseButtonDown(1))) Choose(Tool,Length);
                Angle+=(Input.GetKey(KeyCode.E) ? 1 : Input.GetKey(KeyCode.Q) ? -1 : 0)*Time.deltaTime*65;
                if(!over) zoom=Mathf.Clamp(zoom-Input.mouseScrollDelta.y*.05f,.65f,1);
                Hover=over ? -1 : Surface.Pick(camera.ScreenPointToRay(mouse));
                land.Aim(Hover);
                if(!Game.Mission.Finished)
                {
                    hud.ReadKeys();
                    if(!hud.Modal && pressed && Hover>=0) Preview(Hover);
                }
            }
            Advance(TimeSpan.FromTicks((long)Math.Round(Time.deltaTime*TimeSpan.TicksPerSecond)));
            Frame();
        }

        public void Frame()
        {
            hud.FrameCamera(Angle,zoom,true);
            land.SetTerrainZoom(zoom);
            Ready=Surface.Pump(Session);
            if(!Ready) { hud.Building(); return; }
            if(Snapshot==null || Snapshot.Step!=Game.Step) Snapshot=Game.Capture();
            var board=Snapshot.Construction;
            models.Sites(board,land.Map,Game.Construction);
            models.Pose(board,Game,land.Map,-1);
            models.Render(Game.Mission.Finished ? 1 : elapsed/(float)SimulationTime.StepDuration.Ticks);
            models.Audio?.Flush(camera,Game.Step,Game.Paused ? 0 : hud.EffectLevel*.01f);
            models.Village(land,Game,elapsed,false);
            hud.Observe(Game,null,false);
            if (hud.SuppressGestures) models.Interrupt();
            hud.GroundPanel(this,board,land.Map,models);
        }

        public void Dispose()
        {
            Surface.Dispose();
            hud.Dispose();
            models.Dispose();
        }
    }
}
#endif
