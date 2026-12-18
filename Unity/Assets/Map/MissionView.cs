using System;
using System.Collections.Generic;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // Commands are ordered even when several are queued while the clock is stopped.
    public sealed class MissionView : IDisposable
    {
        private readonly GapView land;
        private readonly Camera camera;
        private readonly MissionHud hud;
        private readonly MissionModels models;
        private readonly List<int> stroke = new();
        private int sequence, nextId, priority;
        private bool grid;
        private float angle = -12;
        private float zoom = 1;
        private int hover = -1;
        private string notice;
        private int selected, pendingSelection;
        private int walkingSteps;
        private long elapsedTicks;
        private LastGapMission forecastRoute;
        private WorkKind tool;
        private readonly CoopSession session;
        private GameSimulation parkedHome;
        internal CoopSession Coop => parkedHome == null ? session : null;
        private string epoch;

        public GameSimulation Game { get; private set; }
        public ConstructionSnapshot Board { get; private set; }
        public MissionModels Models => models;

        public MissionView(GapView land, Camera camera)
        {
            this.land = land;
            this.camera = camera;
            session = CoopSession.Open();
            models = new MissionModels();
            hud = new MissionHud(camera);
        }

        public void Restart()
        {
            if (Coop is { Host: false } && Game != null) return;
            if (Coop is { Visit: true })
            {
                if (Game == null) DisplayGame(Coop.OpenHome());
                return;
            }
            Game = Coop is { ThawStep: > 0 } ? GameSimulation.CreateWeatherTrial(Coop.ThawStep) :
                Game == null ? GameSimulation.CreateMission(758, new Materials(6,2)) : Game.RestartMission();
            Coop?.Reset(Game);
            DisplayGame(Game);
        }

        internal void SwitchVillage()
        {
            if (session is not { Visit: true, Host: true }) return;
            if (parkedHome == null)
            {
                if (!session.SaveHome(Game)) return;
                parkedHome = Game;
                session.Current.Event = "Gastgeber auf Mission";
                DisplayGame(GameSimulation.CreateMission(758, new Materials(6,2)));
            }
            else
            {
                if (!session.SaveHome(parkedHome, Game)) { notice = session.Error; return; }
                var home = parkedHome;
                parkedHome = null;
                DisplayGame(home);
            }
        }

        private void DisplayGame(GameSimulation game)
        {
            Game = game;
            epoch = Coop?.Current.Epoch;
            sequence = nextId = selected = pendingSelection = walkingSteps = 0;
            priority = 1;
            elapsedTicks = 0;
            forecastRoute = null;
            grid = false;
            land.ShowGrid(false);
            stroke.Clear();
            tool = WorkKind.Wall;
            hover = -1;
            notice = "";
            Board = Game.IsHome ? CoopOrders.Project(Coop.Current.Snapshot) : Game.Construction.Capture();
            land.Display(LastGap.Load(Board.Map));
            models.Reset();
            Refresh(-1);
            Frame();
        }

        private void Send(WorkCommand command)
        {
            Game.Schedule(new PlanCommand { Step = Game.Step+1, Order = sequence++,
                Author = "Spieler", Settlement = "Dorf", Work = command });
        }

        private bool Available(WorkKind kind, int cell)
        {
            if ((uint)cell >= Count || Board.Sections.Any(s => s.Order.Cell == cell &&
                s.State != WorkState.Cancelled)) return false;
            if (Game.IsHome)
                return HomeVillage.Allows(WorkCommand.Build(1,kind,cell));
            return kind switch
            {
                WorkKind.TowerUpgrade => cell == Tower,
                WorkKind.Wall => cell == Gap,
                WorkKind.Trench => Site(cell) == Plot.None && !Pond(cell) && !Wall(cell) &&
                    cell != Entrance && !land.Map.IsTrench(cell),
                _ => false
            };
        }

        public bool Place(WorkKind kind, params int[] cells)
        {
            if (Coop != null)
            {
                Request(new CoopRequest { Action = WorkAction.Add, Kind = kind, Cells = cells });
                return true; // Submitted for host arbitration. Only a snapshot confirms placement.
            }
            if (Game.Mission.Finished || cells.Length == 0 || cells.Distinct().Count() != cells.Length ||
                cells.Any(c => !Available(kind,c)))
            {
                notice = "Bauplatz belegt oder ungeeignet";
                return false;
            }
            int id = ++nextId;
            if (Game.Paused) selected = id;
            else pendingSelection = id;
            foreach (int cell in cells) Send(WorkCommand.Build(id, kind, cell));
            Preview();
            return true;
        }

        public void Change(WorkAction action)
        {
            if (selected == 0 || Game.Mission?.Finished == true) return;
            if (Coop != null)
            {
                Request(new CoopRequest { Action = action, OrderId = selected });
                return;
            }
            Send(new WorkCommand { Action = action, OrderId = selected,
                Priority = ++priority, Urgent = action == WorkAction.Prioritize });
            Preview();
        }

        private void Request(CoopRequest request)
        {
            Coop.Submit(Game, request);
            if (Coop.Host) ShowOrders();
        }

        private void ShowOrders()
        {
            var before = Board.Sections.Length;
            Board = CoopOrders.Project(Coop.Current.Snapshot);
            if (Board.Sections.Length > before) selected = Board.Sections.Last().Order.OrderId;
            models.Sites(Board, land.Map, Game.Construction);
        }

        private void Adopt(CoopSession.State state, GameSimulation game)
        {
            if (epoch != state.Epoch)
            {
                epoch = state.Epoch;
                models.Reset();
                stroke.Clear();
                selected = 0;
                elapsedTicks = 0;
            }
            if (!state.Snapshot.Construction.Map.SequenceEqual(Board.Map))
                land.Display(LastGap.Load(state.Snapshot.Construction.Map));
            Game = game;
            walkingSteps = state.Walking;
            ShowOrders();
            models.Pose(state.Snapshot.Construction, Game, land.Map, state.Shot);
        }

        internal void SaveOrLoad(bool load)
        {
            if (!load && Game.IsHome) Coop.SaveHome(Game);
            else Coop.SaveOrLoad(load, Adopt);
        }

        // Show reservations and reasons for blocking before Start, without moving a worker
        // or modifying the authoritative map. All pending commands target the next tick.
        private void Preview()
        {
            notice = "";
            if (!Game.Paused) return;
            var forecast = GameSimulation.Restore(Game.Capture(), Game.RuleVersion);
            forecast.Paused = false;
            forecast.Advance(SimulationTime.StepDuration);
            Board = forecast.Construction.Capture();
            models.Sites(Board, land.Map, Game.Construction);
            forecastRoute = null;
            int first = -1;
            int limit = Game.Mission.Rules.BuildSeconds * SimulationTime.StepsPerSecond;
            var jobs = Board.Sections.Select((s,i)=>(s,i)).Where(j=>j.s.Order.OrderId==selected &&
                j.s.State!=WorkState.Cancelled).ToArray();
            if (jobs.Length==0) return;
            var predicted = Board;
            for (int tick = 1; tick <= limit; tick++)
            {
                if (jobs.Any(j=>predicted.Sections[j.i].Progress>0) && first<0) first=tick;
                if (jobs.All(j=>predicted.Sections[j.i].State==WorkState.Done))
                {
                    notice = $"Anmarsch {(first-1)*.1f:0.0} s   ·   fertig nach {tick*.1f:0.0} s";
                    forecastRoute=forecast.Mission;
                    return;
                }
                if (jobs.All(j=>predicted.Sections[j.i].State is WorkState.Paused or WorkState.MissingMaterials
                    or WorkState.Disabled or WorkState.NoAccess)) return;
                forecast.Advance(SimulationTime.StepDuration);
                predicted = forecast.Construction.Capture();
            }
            notice = "Bei Angriff noch nicht fertig";
        }

        public void Begin()
        {
            if (Coop is { Host: false }) return;
            Game.Paused = false;
            Coop?.Publish(Game, walkingSteps, -1);
            forecastRoute = null;
            notice = "";
        }

        public void Advance(TimeSpan elapsed)
        {
            if (Coop is { Host: false } || Game.Paused || Game.Mission?.Finished == true) return;
            // Keep fractional frame time outside the logical snapshots. Process all
            // ticks even on slow frames, including intermediate completions and shots.
            elapsedTicks += elapsed.Ticks;
            var step = SimulationTime.StepDuration;
            while (elapsedTicks >= step.Ticks && Game.Mission?.Finished != true)
            {
                elapsedTicks -= step.Ticks;
                var previous = Board.Workers;
                var change = Game.Advance(step)[0];
                if (pendingSelection!=0) { selected=pendingSelection; pendingSelection=0; }
                Board = Game.Construction.Capture();
                if (change.CompletedSections.Any(i => Board.Sections[i].Order.Kind == WorkKind.Trench))
                    land.Display(LastGap.Load(Board.Map));
                if (Board.Workers.Where((w,i) => w.NextCell >= 0 || w.Cell != previous[i].Cell).Any())
                    walkingSteps++;
                Refresh(change.Mission?.ShotTarget ?? -1);
                Coop?.Publish(Game, walkingSteps, change.Mission?.ShotTarget ?? -1);
            }
        }

        private void Refresh(int shot)
        {
            models.Sites(Board, land.Map, Game.Construction);
            models.Pose(Board, Game, land.Map, shot);
        }

        public bool HandleHud(Vector3 mouse, bool pressed) => hud.Input(mouse,pressed);

        // Both views stay on a confirmed checkpoint until the host requests the next one.
        internal long[] WeatherSteps => new long[] { 25, 26, 27, Coop.ThawStep-1, Coop.ThawStep,
            Coop.ThawStep+1, Coop.ThawStep+5, 85 };

        internal void NextWeatherStep()
        {
            if (!Coop.Host || !Coop.Connected) return;
            long target = WeatherSteps.FirstOrDefault(s => s > Game.Step);
            if (target == 0) { Restart(); return; }
            Begin();
            Advance(TimeSpan.FromTicks((target - Game.Step) * SimulationTime.StepDuration.Ticks));
            Game.Paused = true;
            Coop.Publish(Game, walkingSteps, Models.ShotTarget);
        }

        public void Update()
        {
            if (Coop != null)
            {
                if (Coop.Host && Input.GetKeyDown(KeyCode.F5)) SaveOrLoad(false);
                if (Coop.Host && Input.GetKeyDown(KeyCode.F9)) SaveOrLoad(true);
                if (!Coop.Host && Input.GetKeyDown(KeyCode.F8)) Coop.Disconnect();
                var previous = Coop.Current.Snapshot;
                Coop.Pump(Game, Adopt);
                if (Coop.Host && previous != Coop.Current.Snapshot) ShowOrders();
            }
            if (parkedHome != null) session.Pump(parkedHome, Adopt);
            if (session is { Visit: true, Host: true } && Input.GetKeyDown(KeyCode.H))
            {
                SwitchVillage();
                return;
            }
            if (Input.GetKeyDown(KeyCode.R)) Restart();
            if (Coop is { ThawStep: > 0 })
            {
                if (Input.GetKeyDown(KeyCode.Space)) NextWeatherStep();
                HandleHud(Input.mousePosition, Input.GetMouseButtonDown(0));
                Frame();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Space)) Begin();
            if (Input.GetKeyDown(KeyCode.G)) ToggleGrid();
            angle += (Input.GetKey(KeyCode.E) ? 1 : Input.GetKey(KeyCode.Q) ? -1 : 0)*Time.deltaTime*65;
            zoom = Mathf.Clamp(zoom - Input.mouseScrollDelta.y*.05f,.65f,1);
            var mouse = Input.mousePosition;
            bool over = HandleHud(mouse,Input.GetMouseButtonDown(0));
            if (Game.IsHome && !Coop.Host) { Frame(); return; }
            hover = over || Game.Mission?.Finished == true ? -1 : land.Pick(camera.ScreenPointToRay(mouse));
            land.Aim(hover);
            if (Input.GetMouseButtonDown(0) && hover >= 0)
            {
                notice = "";
                if (tool == WorkKind.Trench) stroke.Add(hover);
                else Place(tool,hover);
            }
            if (stroke.Count > 0)
            {
                if (hover >= 0 && !stroke.Contains(hover))
                {
                    // Fill skipped cells when the pointer crosses several in one frame.
                    int last=stroke[stroke.Count-1];
                    int x=last%Width, z=last/Width;
                    while (x!=hover%Width || z!=hover/Width)
                    {
                        if (Math.Abs(hover%Width-x)>Math.Abs(hover/Width-z)) x+=Math.Sign(hover%Width-x);
                        else z+=Math.Sign(hover/Width-z);
                        int cell=Cell(x,z);
                        if (!stroke.Contains(cell)) stroke.Add(cell);
                    }
                }
                if (Input.GetMouseButtonUp(0))
                {
                    if (!over) Place(WorkKind.Trench, stroke.ToArray());
                    stroke.Clear();
                }
            }
            Advance(TimeSpan.FromTicks((long)Math.Round(Time.deltaTime*TimeSpan.TicksPerSecond)));
            Frame();
        }

        private void ToggleGrid() => land.ShowGrid(grid = !grid);

        public void Frame()
        {
            float scale = hud.Layout();
            float side = MissionHud.Side * scale / camera.pixelWidth;
            float sin = Mathf.Abs(Mathf.Sin(angle*Mathf.Deg2Rad));
            float cos = Mathf.Abs(Mathf.Cos(angle*Mathf.Deg2Rad));
            camera.orthographicSize = zoom*.52f*Mathf.Max((Width*cos+Depth*sin+1)/(camera.aspect*(1-side)),
                ((Width*sin+Depth*cos)*.74f+3.5f)/.82f);
            camera.transform.rotation = Quaternion.Euler(47,angle,0);
            camera.transform.position = new Vector3(Width/2,1.8f,Depth/2) - camera.transform.forward*40
                + camera.transform.right*(camera.orthographicSize*camera.aspect*side);
            if (Coop is { ThawStep: > 0 })
            {
                land.ShowCrossing(Game.Construction.CrossingState);
                hud.DrawWeather(Game, Board, Coop, NextWeatherStep, WeatherSteps.Last());
                return;
            }
            var jobs = Board.Sections.Where(s=>s.State!=WorkState.Cancelled).GroupBy(s=>s.Order.OrderId).ToArray();
            if (!jobs.Any(j=>j.Key==selected)) selected = jobs.LastOrDefault()?.Key ?? 0;
            if (Game.IsHome)
            {
                hud.DrawVillage(Board, jobs, selected, tool, grid, Coop, kind => tool=kind,
                    id => selected=id, Change, ToggleGrid, SwitchVillage, Game.Paused, Begin);
                hud.Markers(Game,land.Map,tool,stroke,hover,Available,models,null);
                return;
            }
            hud.Draw(Game,Board,jobs,selected,walkingSteps,tool,grid,notice,
                (kind)=>{ tool=kind; notice=""; }, () => Place(tool,tool==WorkKind.Wall ? Gap : Tower),
                id=>{ selected=id; notice=""; }, Change, ToggleGrid, Game.Mission.Finished ? Restart : Begin,forecastRoute!=null,Coop,
                parkedHome == null ? null : SwitchVillage);
            hud.Markers(Game,land.Map,tool,stroke,hover,Available,models,forecastRoute);
        }

        public void Dispose()
        {
            session?.Dispose();
            models.Dispose();
            hud.Dispose();
        }
    }
}
