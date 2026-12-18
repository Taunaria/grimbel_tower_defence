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
        int shot=-1;
        bool grid;

        public GroundView(GapView land,Camera camera,Material material,byte[,,] cells)
        {
            this.land=land;
            this.camera=camera;
            start=cells;
            hud=new MissionHud(camera);
            Surface=new GroundSurface(land,material);
            Restart();
        }

        public void Restart() => Bind(new GroundSession(start));
        public void Load(string data) => Bind(GroundSession.Load(start,data));

        void Bind(GroundSession next)
        {
            Session=next;
            Ready=false;
            Snapshot=null;
            Hover=-1;
            models.Reset();
            land.ShowGrid(grid=false);
            elapsed=0;
            shot=-1;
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
                Notice=save ? "Gelände gespeichert" : "Geladen · Pause";
            }
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                Notice="Spielstand nicht verfügbar";
                Debug.LogWarning(e.Message);
            }
        }

        public void Choose(Brush brush,int length)
        {
            Tool=brush;
            Length=length;
            CellSelected=-1;
            Bill=null;
            pendingNotice=false;
            Notice="Startfeld auf der Karte wählen";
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
            CellSelected=cell;
            Bill=null;
            try
            {
                Bill=Session.Preview(Tool,cell,Length);
                Notice=Bill.Summary;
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
                Bill=null;
                CellSelected=-1;
                Snapshot=null;
                pendingNotice=true;
                Notice=Game.Paused ? "Vorgemerkt · mit Leertaste starten" : "Für nächsten Takt vorgemerkt";
            }
            catch(InvalidDataException e) { pendingNotice=false; Notice=e.Message; }
        }

        public void Toggle() { if(Game.Mission.Finished) Restart(); else Game.Paused=!Game.Paused; }
        public void Advance(TimeSpan span)
        {
            if(Game.Paused || Game.Mission.Finished) return;
            elapsed+=span.Ticks;
            var step=SimulationTime.StepDuration;
            while(elapsed>=step.Ticks && !Game.Mission.Finished)
            {
                elapsed-=step.Ticks;
                if(pendingNotice) { Notice=""; pendingNotice=false; }
                int revision=Session.Revision;
                var change=Game.Advance(step)[0];
                shot=change.Mission.Value.ShotTarget;
                if(Session.Revision!=revision)
                {
                    Bill=null;
                    CellSelected=-1;
                    Notice="Abschnitt übernommen";
                }
            }
        }

        public void Update()
        {
            if(Input.GetKeyDown(KeyCode.R)) Restart();
            if(Input.GetKeyDown(KeyCode.F5)) SaveFile(true);
            if(Input.GetKeyDown(KeyCode.F9)) SaveFile(false);
            if(Input.GetKeyDown(KeyCode.Space)) Toggle();
            if(Input.GetKeyDown(KeyCode.G)) land.ShowGrid(grid=!grid);
            if(Input.GetKeyDown(KeyCode.Escape)) Choose(Tool,Length);
            Angle+=(Input.GetKey(KeyCode.E) ? 1 : Input.GetKey(KeyCode.Q) ? -1 : 0)*Time.deltaTime*65;
            zoom=Mathf.Clamp(zoom-Input.mouseScrollDelta.y*.05f,.65f,1);
            Vector3 mouse=Input.mousePosition;
            bool pressed=Input.GetMouseButtonDown(0);
            bool over=hud.Input(mouse,pressed && Ready);
            int hover=over || !Ready ? -1 : Surface.Pick(camera.ScreenPointToRay(mouse));
            Hover=hover;
            land.Aim(hover);
            if(pressed && hover>=0 && !Game.Mission.Finished) Preview(hover);
            Advance(TimeSpan.FromTicks((long)Math.Round(Time.deltaTime*TimeSpan.TicksPerSecond)));
            Frame();
        }

        public void Frame()
        {
            float side=MissionHud.Side*hud.Layout()/camera.pixelWidth;
            float sin=Mathf.Abs(Mathf.Sin(Angle*Mathf.Deg2Rad)),cos=Mathf.Abs(Mathf.Cos(Angle*Mathf.Deg2Rad));
            camera.orthographicSize=zoom*.52f*Mathf.Max((Width*cos+Depth*sin+1)/(camera.aspect*(1-side)),
                ((Width*sin+Depth*cos)*.74f+3.5f)/.82f);
            camera.transform.rotation=Quaternion.Euler(47,Angle,0);
            camera.transform.position=new Vector3(Width/2,1.8f,Depth/2)-camera.transform.forward*40+
                camera.transform.right*(camera.orthographicSize*camera.aspect*side);
            Ready=Surface.Pump(Session);
            if(!Ready) { hud.Building(); return; }
            if(Snapshot==null || Snapshot.Step!=Game.Step) Snapshot=Game.Capture();
            var board=Snapshot.Construction;
            models.Sites(board,land.Map,Game.Construction);
            models.Pose(board,Game,land.Map,shot);
            shot=-1;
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
