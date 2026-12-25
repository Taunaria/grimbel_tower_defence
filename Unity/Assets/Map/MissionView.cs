using static Grimbel.Map.Words;
using System;
using System.Collections.Generic;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // Commands are ordered even when several are queued while the clock is stopped.
    public sealed partial class MissionView : IDisposable
    {
        private readonly GapView land;
        private readonly Camera camera;
        private readonly MissionHud hud;
        private readonly MissionModels models;
        private readonly List<int> stroke = new();
        private int sequence, nextId, priority;
        private bool grid, dragging;
        private int[] proposal=Array.Empty<int>();
        internal bool MaterialBlocked { get; private set; }
        private string estimate;
        private long estimateStep;
        private int estimateOrders;
        internal MissionHud Hud => hud;
        internal string SaveError => parkedHome==null ? null : session.Error;
        private float angle = -12;
        private float zoom = 1;
        private int hover = -1;
        private Func<string> noticeText;
        private int selected, pendingSelection;
        private int walkingSteps;
        private long elapsedTicks;
        private LastGapMission forecastRoute;
        private WorkKind tool;
        private CoopSession session;
        internal LanRoom Network { get; private set; }
        private bool previousBackground;
#if GTD_G7
        MissionEarth terrain;
        internal MissionEarth Earth => Game?.Construction?.Earth as MissionEarth;
        internal Brush BrushTool { get; private set; }
        internal void ChooseEarth(Brush brush)
        {
            Choose(WorkKind.Trench);
            BrushTool=brush;
        }

        (string,string,bool) SupportOffer(int[] cells)
        {
            if(cells.Length!=2 || !Slopes.Neighbours(cells[0],cells[1]))
                return (T("missionView.retaining.wall"),T("missionView.drag.from.high.to.low"),false);
            int high=cells[0],foot=cells[1];
            if(!Slopes.Editable(high) || !Slopes.Editable(foot)) return (T("missionView.retaining.wall"),T("missionView.protected.tile"),false);
            bool Here(WorkCommand c) => c.Kind==WorkKind.Support &&
                (c.Cell==high && c.Foot==foot || c.Cell==foot && c.Foot==high);
            if(Board.Sections.Any(s=>Here(s.Order) && !s.Removed && !s.Remnant && s.State!=WorkState.Cancelled) ||
                Game.Capture().Pending.Any(p=>p.Work.Action==WorkAction.Add && Here(p.Work)))
                return (T("missionView.retaining.wall"),T("missionView.edge.occupied"),false);
            return (T("missionView.support", ("x", high%Width), ("y", high/Width), ("toX", foot%Width), ("toY", foot/Width)),
                T("missionView.stone.s.work", ("stone", Slopes.Stone), ("seconds", Slopes.Ticks*.1)),true);
        }

        internal bool PlaceEarth(Brush brush,params int[] cells) => PlaceMeasured(brush,cells,0);

        bool PlaceMeasured(Brush brush,int[] cells,int measure)
        {
            if(Earth==null || Game.Mission.Finished) return false;
            if(Coop?.Room!=null)
            {
                bool support=brush==Brush.Stützmauer;
                Request(new CoopRequest { Action=WorkAction.Add, Kind=support ? WorkKind.Support : WorkKind.Terrain,
                    Cells=cells, Tool=support ? null : MissionEarth.ToolId(brush), Measure=measure,
                    TerrainRevision=Survey?.Revision ?? Earth.Revision, Epoch=epoch });
                return true;
            }
            if(brush==Brush.Stützmauer)
            {
                if(!SupportOffer(cells).Item3) return false;
                int support=++nextId;
                if(Game.Paused) selected=support;
                else pendingSelection=support;
                Send(Slopes.Support(support,cells[0],cells[1]));
                Preview();
                hud.Builder.Offer(BuilderEvent.Build);
                return true;
            }
            MissionEarth.Quote quote;
            try { quote=Earth.Preview(brush,cells,measure); }
            catch(System.IO.InvalidDataException e) { noticeText=Words.Reason(e); return false; }
            int id=++nextId;
            Earth.Reserve(id,quote);
            if(Game.Paused) selected=id;
            else pendingSelection=id;
            foreach(var command in quote.Commands(id)) Send(command,quote.Focus);
            Preview();
            hud.Builder.Offer(BuilderEvent.Build);
            return true;
        }

#endif
        ITerrainOrders Prediction()
        {
#if GTD_G7
            return Earth?.Prediction();
#else
            return null;
#endif
        }

        private GameSimulation solo;
        private (int sequence, int id, int priority, long ticks, int walking) soloState;
        private GameSimulation parkedHome;
        internal CoopSession Coop => parkedHome == null ? session : null;
        private string epoch;

        public GameSimulation Game { get; private set; }
        internal int LocalVillage => CoopOrders.Village(Game.Allies, Coop?.Role);
        public ConstructionSnapshot Board { get; private set; }
        public MissionModels Models => models;

        internal Understory Plants { get; }

        public MissionView(GapView land, Camera camera)
        {
            this.land = land;
            Plants=land.CreateUnderstory();
            this.camera = camera;
            session = CoopSession.Open();
            models = new MissionModels();
            hud = new MissionHud(camera);
            models.SuppressGestures=()=>hud.SuppressGestures || Coop is { Connected:false } ||
                Game.Construction.CrossingState==Crossing.Ice && Coop?.ThawStep==Game.Step+1;
        }

        public void Restart()
        {
            if (Coop is { Host: false } && Game != null) return;
            if (Coop is { Visit: true })
            {
                if (Game == null) DisplayGame(Coop.OpenHome());
                return;
            }
            if (session==null) StartSoloParty();
#if GTD_G7
            if (session?.Room is { } room)
            {
                Earth?.Hide();
                var ground=new MissionEarth(room.Options.Rules(),separate:room.Lineup.Separate,allies:room.Lineup.Allies)
                    { Viewer=session.Role };
                session.Reset(ground.Game);
                DisplayGame(ground.Game);
                return;
            }
            if (session==null)
            {
                terrain?.Hide();
                terrain=new MissionEarth(Game?.Mission?.Rules);
                DisplayGame(terrain.Game);
                return;
            }
#endif
            Game = Coop is { ThawStep: > 0 } ? GameSimulation.CreateWeatherTrial(Coop.ThawStep) :
                Game == null ? GameSimulation.CreateMission(758, new Materials(6,2), Coop?.Room?.Options.Rules(),
                    Coop?.Room?.Lineup.Separate == true, Coop?.Room?.Lineup.Allies ?? default) : Game.RestartMission();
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
                session.Current.Event = "coop.away";
                DisplayGame(GameSimulation.CreateMission(758, new Materials(6,2)));
            }
            else
            {
                if (!session.SaveHome(parkedHome, Game)) { noticeText = () => session.Error; return; }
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
            hud.Reset();
            Choose(WorkKind.Wall);
            hover = -1;
            noticeText=null;
            Board = Game.IsHome ? CoopOrders.Project(Coop?.Current.Snapshot ?? Game.Capture()) : Game.Construction.Capture();
            Plants.Begin(game);
            land.Display(LastGap.Load(Board.Map),newWorld:true);
#if GTD_G7
            Earth?.Show(land);
#endif
            models.Reset();
            Refresh(-1);
            models.Render(0);
            Frame();
        }

        private void Send(WorkCommand command,string focus=null)
        {
            models.Interrupt();
            Game.Schedule(new PlanCommand { Step = Game.Step+1, Order = sequence++,
                Author = "Spieler", Settlement = "Dorf", Focus = focus, Work = command });
        }

        private bool Available(WorkKind kind, int cell)
        {
#if GTD_G7
            if (kind==WorkKind.Trench && Earth!=null) return Earth.Available(cell,BrushTool);
#endif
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
#if GTD_G7
            if (kind==WorkKind.Trench && Earth!=null) return PlaceEarth(Brush.Graben,cells);
#endif
            if (campaign!=null)
                return VillageOrder(new CoopRequest { Action=WorkAction.Add, Kind=kind, Cells=cells });
            if (Game.Mission.Finished || cells.Length == 0 || cells.Distinct().Count() != cells.Length ||
                cells.Any(c => !Available(kind,c)))
            {
                noticeText = () => T("missionView.site.occupied.or.unsuitable");
                return false;
            }
            int id = ++nextId;
            if (Game.Paused) selected = id;
            else pendingSelection = id;
            foreach (int cell in cells) Send(WorkCommand.Build(id, kind, cell));
            Preview();
            hud.Builder.Offer(BuilderEvent.Build);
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
            if (campaign!=null)
            {
                VillageOrder(new CoopRequest { Action=action, OrderId=selected });
                return;
            }
            Send(new WorkCommand { Action = action, OrderId = selected,
                Priority = ++priority, Urgent = action == WorkAction.Prioritize });
            Preview();
        }

        private void Request(CoopRequest request)
        {
            models.Interrupt();
            Coop.Submit(Game, request);
            if (Coop.Host)
            {
                ShowOrders();
                if (request.Action==WorkAction.Add && Coop.Current.HostResult==CoopSession.Shortage)
                    hud.Builder.Offer(BuilderEvent.Shortage);
            }
        }

        private void ShowOrders()
        {
            var before = Board.Sections.Length;
            Board = CoopOrders.Project(Coop.Current.Snapshot,Game.Construction.Earth as ICoopTerrain);
            sequence = Coop.Current.Snapshot.Pending.Length;
            nextId = Board.Sections.Select(s=>s.Order.OrderId).DefaultIfEmpty().Max();
            if (Board.Sections.Length > before)
            {
                models.Interrupt();
                var latest = Board.Sections.LastOrDefault(s=>s.Order.Village==LocalVillage);
                if (latest!=null) selected = latest.Order.OrderId;
                for (int i=before;i<Board.Sections.Length;i++)
                    if (CoopOrders.Owner(Coop.Current.Snapshot,Board.Sections[i].Order.OrderId)==Coop.Role)
                    {
                        hud.Builder.Offer(BuilderEvent.Build);
                        break;
                    }
            }
            models.Sites(Board, land.Map, Game.Construction);
        }

        private void Adopt(CoopSession.State state, GameSimulation game)
        {
            if (!Coop.Connected)
            {
                hud.ForgetReactions();
                models.Reset();
            }
            else if (epoch==state.Epoch && game.Step>Game.Step)
                hud.CheckGuestCompletion(Board,state.Snapshot.Construction);
            if (epoch != state.Epoch)
            {
                epoch = state.Epoch;
                models.Reset();
                hud.Reset();
                Choose(WorkKind.Wall);
                selected = 0;
                elapsedTicks = 0;
            }
#if GTD_G7
            if (game.Construction.Earth is MissionEarth ground)
            {
                if (ground!=Earth)
                {
                    Earth?.Hide();
                    ClearSurvey();
                    ground.Show(land);
                }
                else if (!state.Snapshot.Construction.Map.SequenceEqual(Board.Map))
                    land.Present(LastGap.Load(state.Snapshot.Construction.Map));
            }
            else
#endif
            if (!state.Snapshot.Construction.Map.SequenceEqual(Board.Map))
                land.Display(LastGap.Load(state.Snapshot.Construction.Map));
            if (Game.Step!=game.Step) elapsedTicks=0;
            Game = game;
            walkingSteps = state.Walking;
            ShowOrders();
            models.Pose(state.Snapshot.Construction, Game, land.Map, state.Shot);
            models.Render(Game.Paused || Game.Mission?.Finished==true ? 1 : 0);
        }

        internal void SaveOrLoad(bool load)
        {
            if (Coop.Archive != null) hud.OpenSaves(Coop,load,(entry,confirm)=>Coop.Load(entry,Adopt,confirm));
            else if (!load && Game.IsHome) Coop.SaveHome(Game);
            else Coop.SaveOrLoad(load, Adopt);
        }

        // Show reservations and reasons for blocking before Start, without moving a worker
        // or modifying the authoritative map. All pending commands target the next tick.
        private void Preview()
        {
            noticeText=null;
            estimate=null;
            if (!Game.Paused) return;
            var forecast = GameSimulation.Restore(Game.Capture(), Game.RuleVersion, Prediction());
            forecast.Paused = false;
            forecast.Advance(SimulationTime.StepDuration);
            Board = forecast.Construction.Capture();
            models.Sites(Board, land.Map, Game.Construction);
            forecastRoute = null;
            int first = -1;
            long limit = MissionHud.Deadline(Game)-Game.Step;
            var jobs = Board.Sections.Select((s,i)=>(s,i)).Where(j=>j.s.Order.OrderId==selected &&
                j.s.State!=WorkState.Cancelled).ToArray();
            if (jobs.Length==0) return;
            var predicted = Board;
            for (int tick = 1; tick <= limit; tick++)
            {
                if (jobs.Any(j=>predicted.Sections[j.i].Progress>0) && first<0) first=tick;
                if (jobs.All(j=>predicted.Sections[j.i].State==WorkState.Done))
                {
                    float travel=(first-1)*.1f, total=tick*.1f;
                    noticeText=()=>T("missionView.travel.s.done.in.s", ("travel", travel), ("total", total));
                    forecastRoute=forecast.Mission;
                    return;
                }
                if (jobs.All(j=>predicted.Sections[j.i].State is WorkState.Paused or WorkState.MissingMaterials
                    or WorkState.Disabled or WorkState.NoAccess)) return;
                forecast.Advance(SimulationTime.StepDuration);
                predicted = forecast.Construction.Capture();
            }
            noticeText = () => T("missionView.unfinished.when.attack.starts");
        }

        public void Begin()
        {
            if (Coop is { Host: false }) return;
            Game.Paused = false;
            Coop?.Publish(Game, walkingSteps, -1);
            forecastRoute = null;
            noticeText=null;
        }

        public void Advance(TimeSpan elapsed)
        {
            if (Game.Paused) return;
            if (Game.Mission?.Finished==true) { models.FinishEffects(elapsed); return; }
            if (Coop is { Host: false })
            {
                // A guest may interpolate up to the latest host position, never past it.
                long duration=SimulationTime.StepDuration.Ticks;
                elapsedTicks=Math.Min(duration,elapsedTicks+elapsed.Ticks);
                models.Render(elapsedTicks/(float)duration);
                return;
            }
            // Keep fractional frame time outside the logical snapshots. Process all
            // ticks even on slow frames, including intermediate completions and shots.
            elapsedTicks += elapsed.Ticks;
            var step = SimulationTime.StepDuration;
            while (elapsedTicks >= step.Ticks && Game.Mission?.Finished != true)
            {
                elapsedTicks -= step.Ticks;
                var previous = Board.Workers;
                if (Coop?.Room is { WithPartner: true } room)
                    room.Lineup.Partner.Plan(Game, Coop.Current.Epoch);
                var before = Game.Mission?.Phase;
                var change = Game.Advance(step)[0];
                if (pendingSelection!=0) { selected=pendingSelection; pendingSelection=0; }
                Board = Game.Construction.Capture();
                if (Coop?.Room != null)
                {
                    sequence=0;
                    nextId=Board.Sections.Select(s=>s.Order.OrderId).DefaultIfEmpty().Max();
                }
#if GTD_G7
                if (Earth != null && (Game.Construction.Water.Changed || change.CompletedSections.Count > 0))
                    land.Present(LastGap.Load(Board.Map));
                Earth?.Prepare(Board);
#endif
                if (change.CompletedSections.Count>0) hud.CheckCompletion(Board,change.CompletedSections);
                if (change.CompletedSections.Any(i => Board.Sections[i].Order.Kind == WorkKind.Trench))
                    land.Display(LastGap.Load(Board.Map));
                if (Board.Workers.Where((w,i) => w.NextCell >= 0 || w.Cell != previous[i].Cell).Any())
                    walkingSteps++;
                Refresh(change.Mission?.ShotTarget ?? -1);
                Coop?.Publish(Game, walkingSteps, change.Mission?.ShotTarget ?? -1);
                if (Coop?.Archive != null && before.HasValue)
                {
                    var reason = LanArchive.Due(Game.Step,before.Value,Game.Mission.Phase);
                    if (reason != 0) Coop.Store(reason);
                }
            }
            models.Render(Game.Mission?.Finished==true ? 1 : elapsedTicks/(float)step.Ticks);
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

        void Choose(WorkKind kind)
        {
            hud.Keys.Clear();
            tool=kind;
#if GTD_G7
            ClearSurvey();
            BrushTool=Brush.Graben;
            depth=3;
            breadth=1;
            level=6;
#endif
            forecastRoute=null;
            stroke.Clear();
            dragging=false;
            proposal=Game.IsHome || kind==WorkKind.Trench ? Array.Empty<int>() :
                new[]{kind==WorkKind.Wall ? Gap : Tower};
            estimate=null;
            noticeText=null;
        }

        void Confirm()
        {
            if (proposal.Length==0 || proposal.Any(i=>!Available(tool,i))) return;
#if GTD_G7
            if (tool==WorkKind.Trench && Earth!=null)
            {
                if(BrushTool!=Brush.Stützmauer && !SurveyReady) return;
                if(!PlaceMeasured(BrushTool,Footprint(),Measure)) return;
                ClearSurvey();
            }
            else
#endif
                Place(tool,proposal);
            proposal=Array.Empty<int>();
            estimate=null;
        }

        void AskRestart() => hud.Ask(T("missionView.discard.game.and.restart"),Restart);

        void Primary()
        {
            if (Coop is { Host:false }) return;
            if (Game.Mission?.Finished==true) AskRestart();
            else if (Game.Paused) Begin();
            else
            {
                Game.Paused=true;
                Coop?.Publish(Game,walkingSteps,models.ShotTarget);
            }
        }

        void WeatherAction()
        {
            if (Game.Step==WeatherSteps.Last()) AskRestart();
            else NextWeatherStep();
        }

        // The estimate runs on an isolated copy with the same pending queue and workers.
        internal static string Estimate(GameSimulation copy,int id,out long finish)
        {
            finish=-1;
            if (copy.Mission.Phase==MissionPhase.Attack) return T("missionView.attack.already.underway");
            long deadline=MissionHud.Deadline(copy), start=copy.Step;
            copy.Paused=false;
            while (copy.Step<deadline)
            {
                var step=copy.Advance(SimulationTime.StepDuration)[0];
                if (step.CompletedSections.Count==0 && copy.Step>start+1) continue;
                var parts=copy.Construction.Capture().Sections.Where(s=>s.Order.OrderId==id).ToArray();
                if (parts.Length==0) return T("missionView.order.unavailable");
                if (parts.All(s=>s.State==WorkState.Done))
                {
                    finish=copy.Step;
                    return copy.Step<deadline ? T("missionView.about.s.ready.before.attack", ("seconds", (copy.Step-start)*.1)) : T("missionView.ready.during.attack");
                }
                if (parts.Any(s=>s.State==WorkState.NoAccess)) return T("missionView.no.access.route");
                if (parts.Any(s=>s.State==WorkState.MissingMaterials)) return T("missionView.missing.materials.waiting");
            }
            return T("missionView.unfinished.when.attack.starts");
        }

        (string detail,string timing,bool valid) Offer()
        {
            MaterialBlocked=false;
#if GTD_G7
            if(tool==WorkKind.Trench && Earth!=null) return EarthOffer();
#endif
            var order=WorkCommand.Build(1,tool,0);
            string cost=tool==WorkKind.Trench ? T("missionView.trench.cost", ("count", Math.Max(1,proposal.Length))) :
                T("missionView.stone.wood", ("tool", TitleForOrder()), ("stone", order.Cost.Stone), ("wood", order.Cost.Wood));
            string TitleForOrder() => tool==WorkKind.Wall ? T("missionView.wall") : T("missionView.ballista");
            if (proposal.Length==0)
            {
                var job=Board.Sections.FirstOrDefault(s=>s.Order.OrderId==selected && s.Order.Kind==tool &&
                    s.State!=WorkState.Cancelled);
                string hint=job==null ? T("missionView.pick.a.target.on.the") : job.State==WorkState.Done ? T("missionView.choose.another.tool") :
                    job.State==WorkState.MissingMaterials ? T("missionView.missing.materials") : T("missionView.order.placed");
                return (cost,noticeText?.Invoke() ?? hint,false);
            }
            foreach (int i in proposal)
            {
                if (Available(tool,i)) continue;
                string error=Board.Sections.Any(s=>s.Order.Cell==i && s.State!=WorkState.Cancelled) ? T("missionView.already.occupied") :
                    tool==WorkKind.TowerUpgrade ? T("missionView.watchtower.only") :
                    tool==WorkKind.Wall && !Game.IsHome ? T("missionView.wall.gap.only") : T("missionView.order.protected");
                return (cost,error,false);
            }
            string work=T("missionView.s.work", ("seconds", order.WorkSteps*proposal.Length*.1));
            var stock=Board.Stock(LocalVillage);
            if (order.Cost.Stone>stock.Stone || order.Cost.Wood>stock.Wood)
            {
                MaterialBlocked=Coop!=null || campaign!=null;
                int stone=Math.Max(0,order.Cost.Stone-stock.Stone);
                int wood=Math.Max(0,order.Cost.Wood-stock.Wood);
                string missing=T("missionView.missing.stone.wood", ("stone", stone), ("wood", wood));
                return (cost,MaterialBlocked ? missing : work+" · "+missing+T("missionView.waiting"),!MaterialBlocked);
            }
            if (Game.IsHome) return (cost,work+T("missionView.no.village.attacks"),true);
            if (Game.Mission.Phase==MissionPhase.Attack) return (cost,work+T("missionView.under.attack"),true);
            if (estimate==null || Game.Step-estimateStep>=10 || estimateStep>Game.Step || estimateOrders!=Board.Sections.Length)
            {
                var state=Game.Capture();
                var copy=GameSimulation.Restore(state,Game.RuleVersion,Prediction());
                int id=1+Board.Sections.Select(s=>s.Order.OrderId).DefaultIfEmpty().Max();
                int index=state.Pending.Select(c=>c.Order).DefaultIfEmpty(-1).Max()+1;
                foreach (int i in proposal)
                {
                    var forecast=WorkCommand.Build(id,tool,i);
                    forecast.Village=LocalVillage;
                    copy.Schedule(new PlanCommand { Step=copy.Step+1, Order=index++, Author=Coop?.Role ?? "Spieler",
                        Settlement=Board.Separate ? "Dorf "+(LocalVillage+1) : "Dorf", Work=forecast });
                }
                estimate=Estimate(copy,id,out long finish);
                if (finish<0) estimate=work+" · "+estimate;
                estimateStep=Game.Step;
                estimateOrders=Board.Sections.Length;
            }
            return (cost,estimate,true);
        }

        SummerLook look;

        internal void SelectLook(Look preset, Focus focus = Focus.Sharp, Contours contours = Contours.Off)
        {
            if (session!=null || (look==null && preset==Look.A)) return;
            look ??= land.CreateLook();
            look.Select(preset,focus,contours,models);
            hud.SeparateUI(preset!=Look.A);
        }

        bool networkFromMain;
        internal void OpenNetwork()
        {
            if (session != null || Network != null || campaign!=null) return;
            SelectLook(Look.A);
            networkFromMain=hud.AtMain;
            previousBackground = Application.runInBackground;
            Application.runInBackground = true;
            const string preference = "LastGap.Lan.Options.v1";
            const string history = "LastGap.Lan.LastPlayed";
            string version = Application.version + "-" + LastGapMission.Version;
            // Last Gap is compiled into the player and already loaded before opening LAN.
            string installedMap = Game.Mission != null && land.Map != null ? LanOptions.LastGapId : "";
#if GRIMBEL_PLAYTEST
            if (Words.Isolated)
                Network = new LanRoom(version, installedMap: installedMap, profilePath: System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(Application.consoleLogPath),
                    Environment.GetCommandLineArgs().Contains("-lanHost") ? "host.key" :
                    Environment.GetCommandLineArgs().Contains("-replaceProfile") ? "replacement.key" : "guest.key"));
            else
#endif
                Network = new LanRoom(version, () => PlayerPrefs.GetString(preference), value =>
                {
                    PlayerPrefs.SetString(preference, value);
                    PlayerPrefs.Save();
                }, installedMap, profilePath: System.IO.Path.Combine(Application.persistentDataPath,"LanProfile.key"), lastPlayed: PlayerPrefs.GetString(history), rememberPlayed: map =>
                {
                    PlayerPrefs.SetString(history, map);
                    PlayerPrefs.Save();
                });
            Network.PrepareProfile();
            hud.Reset();
            hud.SaveWhileWaiting=()=>SaveOrLoad(false);
            models.Interrupt();
            hud.DrawNetwork(Network, CloseNetwork);
        }

        void EndParty()
        {
            if (session?.Room == null) return;
#if GTD_G7
            Earth?.Hide();
#endif
            session.Dispose();
            session = null;
            DisplayGame(solo);
            (sequence, nextId, priority, elapsedTicks, walkingSteps) = soloState;
            solo = null;
            Preview();
        }

        internal void LeaveNetwork()
        {
            Network.Menu();
            if (Network.Started) return;
            EndParty();
            hud.DrawNetwork(Network, CloseNetwork);
        }

        void CloseNetwork()
        {
            EndParty();
            Network.Dispose();
            Network = null;
            Application.runInBackground = previousBackground;
            if (networkFromMain) { OpenMainMenu("network"); return; }
            hud.Reset();
            Frame();
        }

        bool NetworkScreen()
        {
            if (Network == null) return false;
            if (session == null) Network.Tick(Time.unscaledTimeAsDouble);
            else if (!Network.Online) session.Pump(Game, Adopt);
            if (Network.Page == LanPage.Playing)
            {
                if (session == null)
                {
#if GTD_G7
                    Earth?.Hide();
#endif
                    solo = Game;
                    soloState = (sequence, nextId, priority, elapsedTicks, walkingSteps);
                    session = new CoopSession(Network);
                    if (Network.Resuming && Network.Host)
                    {
                        DisplayGame(Network.Restored);
                        Adopt(session.Current,Network.Restored);
                    }
                    else if (!Network.Resuming)
                    {
                        Game = null;
                        Restart();
                    }
                    return true;
                }
                // A returning guest waits for the host snapshot before showing the mission.
                if (Network.Resuming && !Network.Host && session.Current.Snapshot == null)
                {
                    session.Pump(Game,(_,restored)=>
                    {
                        DisplayGame(restored);
                        Adopt(session.Current,restored);
                    });
                    return true;
                }
                return false;
            }
            if (!Network.Started) EndParty();
            hud.NetworkInput(Network, CloseNetwork);
            if (Network != null && !Network.Online) hud.DrawNetwork(Network, CloseNetwork);
            return true;
        }

        void ReadViewKeys()
        {
            bool focus = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool outline = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (Input.GetKeyDown(KeyCode.F6)) SelectLook(focus || outline ? Look.C : Look.A);
            if (Input.GetKeyDown(KeyCode.F7))
            {
                if (outline) SelectLook(Look.C,contours:Contours.All);
                else SelectLook(focus ? Look.C : Look.B,focus ? Focus.Light : Focus.Sharp);
            }
            if (Input.GetKeyDown(KeyCode.F8))
            {
                if (outline) SelectLook(Look.C,contours:Contours.Selective);
                else SelectLook(Look.C,focus ? Focus.Strong : Focus.Sharp);
            }
            if (focus && Input.GetKeyDown(KeyCode.F10)) SelectLook(Look.C,Focus.Mask);
        }

        public void Update()
        {
            if (hud.ShowingLoad) { Frame(); return; }
            if (NetworkScreen()) { models.Audio?.Reset(); return; }
            if (hud.AtMain)
            {
                hud.ReadOverlay();
                if (hud.AtMain) HandleHud(Input.mousePosition,Input.GetMouseButtonDown(0));
                if (hud.AtMain) Frame();
                return;
            }
            if (campaign==null) CheckAutoSave();
            bool inSolo=hud.SoloOpen;
            bool modal=hud.ReadOverlay();
            if (hud.AtMain) { Frame(); return; }
            if (!modal && CanUseSolo && (Input.GetKeyDown(KeyCode.P) || Input.GetKeyDown(KeyCode.F5) || Input.GetKeyDown(KeyCode.F9)))
            {
                hud.OpenSolo(this,Input.GetKeyDown(KeyCode.P) ? MenuFlow.Page.Profiles :
                    Input.GetKeyDown(KeyCode.F9) ? MenuFlow.Page.Saves : MenuFlow.Page.Solo);
                modal=true;
            }
            if (!modal) ReadViewKeys();
            if (session == null && campaign==null && !modal && Input.GetKeyDown(KeyCode.N))
            {
                OpenNetwork();
                return;
            }
            if (Coop != null)
            {
                if (!modal && Coop.Host && (Input.GetKeyDown(KeyCode.F5) || Input.GetKeyDown(KeyCode.F9)))
                {
                    SaveOrLoad(Input.GetKeyDown(KeyCode.F9));
                    modal = hud.Modal;
                }
                if (!modal && !Coop.Host && Input.GetKeyDown(KeyCode.F8)) Coop.Disconnect();
                string result=Coop.Current.GuestResult;
                var previous = Coop.Current.Snapshot;
                Coop.Pump(Game, Adopt);
                if (Network != null && !Network.Online)
                {
                    hud.Reset();
                    Choose(WorkKind.Wall);
                    models.Audio?.Reset();
                    hud.DrawNetwork(Network, CloseNetwork);
                    return;
                }
                if (Coop.Host && previous != Coop.Current.Snapshot) ShowOrders();
                if (!Coop.Host && result!=Coop.Current.GuestResult && Coop.Current.GuestResult==CoopSession.Shortage)
                    hud.Builder.Offer(BuilderEvent.Shortage);
            }
            if (parkedHome != null) session.Pump(parkedHome, Adopt);
            bool visitor=Game.IsHome && Coop is { Host:false };
            if (!modal)
            {
                if (session is { Visit:true, Host:true } && Input.GetKeyDown(KeyCode.H))
                {
                    SwitchVillage();
                    return;
                }
                if (!Game.IsHome && Coop is not { Host:false } && Input.GetKeyDown(KeyCode.R)) AskRestart();
                if (Input.GetKeyDown(KeyCode.G)) ToggleGrid();
                angle+=(Input.GetKey(KeyCode.E) ? 1 : Input.GetKey(KeyCode.Q) ? -1 : 0)*Time.deltaTime*65*hud.Settings.speed*.01f;
                hud.Pan(Input.mousePosition);
            }
            var mouse=Input.mousePosition;
            bool pressed=Input.GetMouseButtonDown(0);
            bool over=HandleHud(mouse,pressed && modal==hud.Modal);
            if (hud.AtMain) { Frame(); return; }
            if (Network != null && !Network.Online) return;
            if (!over && !modal) zoom=Mathf.Clamp(zoom-Input.mouseScrollDelta.y*.05f,.65f,1);
            if (Coop is { ThawStep:>0 })
            {
                if (!modal && !hud.Modal && Coop.Host && Input.GetKeyDown(KeyCode.Space)) WeatherAction();
                Frame();
                return;
            }
            if (!visitor && !modal && !hud.Modal && Input.GetKeyDown(KeyCode.Space)) Primary();
            if (!visitor && !modal && !hud.Modal && Game.Mission?.Finished!=true)
            {
                hud.ReadKeys();
                if (hud.Modal) over=true;
                hover=over ? -1 : land.Pick(camera.ScreenPointToRay(mouse));
                land.Aim(hover);
                if (Input.GetKeyDown(KeyCode.Escape) || (!over && Input.GetMouseButtonDown(1)))
                {
#if GTD_G7
                    if(tool==WorkKind.Trench && Earth!=null) ChooseEarth(BrushTool);
                    else
#endif
                        Choose(tool);
                    proposal=Array.Empty<int>();
                }
                else if (pressed && hover>=0)
                {
                    noticeText=null;
                    hud.Keys.Clear();
                    stroke.Clear();
                    estimate=null;
                    if (tool==WorkKind.Trench) { dragging=true; stroke.Add(hover); }
                    else proposal=new[]{hover};
                }
                if (dragging && hover>=0 && !stroke.Contains(hover))
                {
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
#if GTD_G7
                if (dragging && Earth!=null && !proposal.SequenceEqual(stroke))
                    MarkEarth(stroke.ToArray());
#endif
                if (dragging && Input.GetMouseButtonUp(0))
                {
                    dragging=false;
                    proposal=over ? Array.Empty<int>() : stroke.ToArray();
                    estimate=null;
                    stroke.Clear();
                }
            }
            else { dragging=false; stroke.Clear(); }
            if (!inSolo && !hud.SoloOpen)
                Advance(TimeSpan.FromTicks((long)Math.Round(Time.deltaTime*TimeSpan.TicksPerSecond)));
            Frame();
        }

        private void ToggleGrid() => land.ShowGrid(grid = !grid);

        internal void FrameLook(float degrees,float scale)
        {
            FrameCamera(degrees,scale);
            Plants.Show(scale);
        }

        private void FrameCamera(float degrees,float scale)
        {
            land.SetTerrainZoom(scale);
#if GTD_G7
            hud.FrameCamera(degrees,scale,Earth!=null);
#else
            hud.FrameCamera(degrees,scale);
#endif
            look?.Sync();
        }

        string renderedLanguage;
        public void Frame()
        {
            if (hud.ShowingLoad) { hud.DrawLoad(); return; }
            if (hud.AtMain) { hud.DrawMainLayer(); return; }
            if (renderedLanguage!=Words.Current.Language)
            {
                renderedLanguage=Words.Current.Language;
                estimate=null;
            }
            FrameCamera(angle,zoom);
            Plants.Mask(Board,models.Attackers);
            if (land.Map.Water != null)
                for (int i=0;i<Count;i++)
                    if (land.Map.HasPondWater(i)) Plants.Reserve(i);
            Plants.Reserve(hover);
            models.Audio?.Flush(camera,Game.Step,Game.Paused || Coop is { Host:false, Connected:false } ? 0 : hud.EffectLevel*.01f*hud.Settings.master*.01f);
            bool warning=Game.Construction.CrossingState==Crossing.Ice && Coop?.ThawStep==Game.Step+1;
            hud.Observe(Game,Coop,warning);
            if (models.SuppressGestures()) models.Interrupt();
            models.Village(land,Game,elapsedTicks,warning);
            if (Coop is { ThawStep: > 0 })
            {
                Plants.Show(zoom);
                hud.DrawWeather(Game, Board, Coop, warning, WeatherAction, WeatherSteps.Last(),ToggleGrid,grid,SaveOrLoad);
                return;
            }
            var jobs = Board.Sections.Where(s=>s.Order.Village==LocalVillage && !s.Removed && s.State!=WorkState.Cancelled).GroupBy(s=>s.Order.OrderId).ToArray();
            if (!jobs.Any(j=>j.Key==selected)) selected = jobs.LastOrDefault()?.Key ?? 0;
            hud.Keys.Refresh(Game,Board,Coop?.Role ?? (campaign!=null ? archive.Active.Id : "Solo"));
            bool visitor=Game.IsHome && Coop is { Host:false };
            var offer=visitor || Game.Mission?.Finished==true ? ("","",false) : Offer();
#if GTD_G7
            hud.Survey=Earth!=null && !Game.Mission.Finished && tool==WorkKind.Trench && proposal.Length>0 ? Survey : null;
#endif
            hud.Units=models.Attackers;
            hud.Draw(this,jobs,selected,tool,grid,offer.Item1,offer.Item2,offer.Item3,Choose,Confirm,
                id=>selected=id,ToggleGrid,Primary,parkedHome==null ? null : SwitchVillage);
            if (!visitor)
                hud.Markers(Game,land.Map,tool,dragging ? stroke : proposal.ToList(),hover,Available,models,forecastRoute,Plants);
            Plants.Show(zoom);
        }

        public void Dispose()
        {
            if (Network != null)
            {
                Network.Dispose();
                Application.runInBackground = previousBackground;
            }
#if GTD_G7
            ClearSurvey();
            Earth?.Hide();
#endif
            look?.Dispose();
            Application.wantsToQuit-=SaveVillage;
            session?.Dispose();
            Plants.Dispose();
            models.Dispose();
            hud.Dispose();
        }
    }
}
