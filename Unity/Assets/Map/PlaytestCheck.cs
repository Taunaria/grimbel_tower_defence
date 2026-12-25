#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // Only the local Mac playtest build contains this opt-in driver.
    public sealed partial class PlaytestCheck : MonoBehaviour
    {
        private MissionView view;
        private string output;
        private readonly WaitForEndOfFrame rendered = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!Environment.GetCommandLineArgs().Contains("-checkLastGap")) return;
            Application.runInBackground = true;
            Application.logMessageReceived += (_, _, type) =>
            {
                if (type is LogType.Exception or LogType.Error or LogType.Assert)
                    Application.Quit(1);
            };
            Camera.main.gameObject.AddComponent<PlaytestCheck>();
        }

        private static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("PlaytestCheck: " + detail);
        }

        private void Click(float x, float bottom)
        {
            var camera = Camera.main;
            float scale = Mathf.Min(camera.pixelWidth / 1220f, camera.pixelHeight / 720f);
            float y=bottom*scale;
            Require(view.HandleHud(new Vector3(camera.pixelWidth/2f+(x-610)*scale, y), true), "HUD");
        }

        private void Capture(string name)
        {
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                var pixels = image.GetPixels32();
                Require(pixels.Distinct().Take(500).Count() == 500 &&
                    !pixels.Any(p => p.r > 248 && p.b > 248 && p.g < 8), name + " empty or missing shader");
                File.WriteAllBytes(Path.Combine(output, name + ".jpg"), image.EncodeToJPG(90));
            }
            finally { Destroy(image); }
        }

        private void CheckToggle()
        {
            string before=JsonUtility.ToJson(view.Game.Capture());
            var camera=Camera.main.transform;
            var pose=(camera.position,camera.rotation);
            int focus=view.Hud.Keys.Cell;
            bool previous=view.Hud.Diagnostic;
            view.Hud.ReadOverlay(k=>k==KeyCode.F3);
            view.Frame();
            Require(previous!=view.Hud.Diagnostic && before==JsonUtility.ToJson(view.Game.Capture()) &&
                pose==(camera.position,camera.rotation) && focus==view.Hud.Keys.Cell,"diagnostic changed play");
        }

        void CheckWorkshop(string initial)
        {
            var hud=view.Hud;
            bool original=hud.Reduced;
            float height=Screen.height/Mathf.Min(Screen.width/1220f,Screen.height/720f);
            void Key(KeyCode key,bool reverse=false) =>
                hud.ReadKeys(k=>k==key,k=>reverse && k==KeyCode.LeftShift);
            void Frame(double time)
            {
                hud.TestTime=time;
                view.Frame();
            }
            foreach (bool reduced in new[]{true,false})
            {
                hud.TestTime=0;
                view.Restart();
                hud.Reduced=!reduced;
                Frame(0);
                Click(1180,height-30);
                Frame(.01);
                hud.ClickMenu("option5");
                Frame(.02);
                Require(!hud.Modal && hud.Reduced==reduced,"workshop setting");
                Click(344,114); // inside top left of first tile
                Frame(.03);
                Key(KeyCode.Alpha3);
                Frame(.04);
                Key(KeyCode.Tab);
                Key(KeyCode.Tab,true);
                Frame(.05);
                Require(hud.Keys.Cell==Goal,"fast keyboard focus");
                Click(256,65);
                Frame(.13);
                Require(hud.Modal && view.HandleHud(Vector3.zero,true),"turning page shield");
                CheckToggle();
                Require(hud.ReadOverlay(k=>k==KeyCode.Escape) && !hud.Modal,"interrupt page");
                CheckToggle();
                Frame(.14);
                Require(hud.Keys.Cell==Goal && initial==JsonUtility.ToJson(view.Game.Capture()),"overlay focus");
                Click(516,14); // inside bottom right of second tile
                Frame(.15);
                Click(810,41);
                Frame(.16);
                Require(view.Game.Capture().Pending.Single().Work.Kind==WorkKind.Wall,"tile boundaries");
                Click(1100,72);
                Frame(.17);
                Require(!view.Game.Paused,"rapid start");
                Click(1100,72);
                Frame(.18);
                Require(view.Game.Paused && view.Game.Step==0,"rapid pause");
            }
            hud.TestTime=null;
            hud.Reduced=original;
            view.Restart();
            Debug.Log("Workshop rapid input passed in both modes");
        }

        void CheckAudio()
        {
            var hud=view.Hud;
            var audio=view.Models.Audio;
            var saved=(hud.TestTime,hud.EffectLevel);
            hud.TestTime=0;
            hud.EffectLevel=10;
            view.Restart();
            float height=Screen.height/Mathf.Min(Screen.width/1220f,Screen.height/720f);
            Click(1180,height-30);
            view.Frame();
            hud.ClickMenu("down");
            Require(hud.Modal && hud.EffectLevel==0,"mute");
            hud.ClickMenu("up");
            Require(hud.Modal && hud.EffectLevel==10,"unmute");
            hud.Dismiss();
            void Steps(int count)
            {
                view.Advance(TimeSpan.FromTicks(SimulationTime.StepDuration.Ticks*count));
                view.Frame();
                view.Frame();
            }
            view.Place(WorkKind.Wall,Gap);
            view.Begin();
            Steps(34);
            int before=audio.Plays;
            Steps(1);
            Steps(4);
            Require(audio.Plays==before+2,"staggered contacts or duplicate frame");
            view.Game.Paused=true;
            Steps(20);
            view.Begin();
            view.Change(WorkAction.Cancel);
            Steps(4);
            Require(audio.Plays==before+2,"pause or cancellation");
            view.Restart();
            view.Place(WorkKind.Wall,Gap);
            view.Begin();
            hud.EffectLevel=0;
            Steps(35);
            hud.EffectLevel=100;
            Steps(0);
            Require(audio.Plays==before+2,"restart or muted event replay");
            Steps(16);
            Require(audio.Plays==before+3,"slow frame backlog");
            audio.Emit(MissionEffects.Kind.Bolt,51,Vector3.zero,Vector3.one,true);
            audio.Emit(MissionEffects.Kind.Bolt,51,Vector3.one,Vector3.zero,true);
            Steps(0);
            Require(audio.Plays==before+7,"two impacts with shared release and draw");
            (hud.TestTime,hud.EffectLevel)=saved;
            view.Restart();
            Debug.Log("Workshop audio passed");
        }

        private IEnumerator Start()
        {
            // Use the ordinary GapView.Update loop with one simulation tick per frame.
            Time.captureDeltaTime = (float)SimulationTime.StepDuration.TotalSeconds;
            yield return rendered;
            view = GetComponent<GapView>().Mission;
            output = Path.Combine(Path.GetDirectoryName(Application.consoleLogPath), "LastGap");
            Directory.CreateDirectory(output);
            string initial = JsonUtility.ToJson(view.Game.Capture());
            if (Environment.GetCommandLineArgs().Contains("-loadingOnly"))
            {
                yield return CheckSoloLoading(initial);
                Application.Quit(0);
                yield break;
            }
            if (Environment.GetCommandLineArgs().Contains("-miefburgOnly"))
            {
                yield return CheckMiefburg(initial);
                Application.Quit(0);
                yield break;
            }
            if (Environment.GetCommandLineArgs().Contains("-campaignOnly"))
            {
                yield return CheckCampaignMenu(initial);
                Application.Quit(0);
                yield break;
            }
            if (Environment.GetCommandLineArgs().Contains("-modesOnly"))
            {
                yield return CheckSoloModes(initial);
                Application.Quit(0);
                yield break;
            }
            var worker = FindObjectsByType<GrimbelActor>(FindObjectsSortMode.None).First(a => a.hammer);
            Vector3 Grip() => worker.transform.InverseTransformPoint(worker.hammer.transform.parent.position);
            Require(view.Game.Paused && view.Game.Step == 0 && view.Game.Seed == 758 && view.Game.Mission.Cauldron == 3 &&
                view.Game.Construction.Free.Equals(new Materials(6, 2)), "initial state");

#if GTD_G7
            if (Environment.GetCommandLineArgs().Contains("-earthSavesOnly"))
            {
                yield return CheckEarthSaves();
                Application.Quit(0);
                yield break;
            }
            if (Environment.GetCommandLineArgs().Contains("-surveyOnly"))
            {
                yield return CheckSurvey();
                Application.Quit(0);
                yield break;
            }
#endif
            if (Environment.GetCommandLineArgs().Contains("-settingsOnly"))
            {
                yield return CheckSettings(initial);
                Application.Quit(0);
                yield break;
            }

            if (Environment.GetCommandLineArgs().Contains("-homeOnly"))
            {
                yield return CheckCampaignHome(initial);
                Application.Quit(0);
                yield break;
            }

            if (Environment.GetCommandLineArgs().Contains("-soloOnly"))
            {
                yield return CheckSolo();
                Application.Quit(0);
                yield break;
            }

            if (Environment.GetCommandLineArgs().Contains("-languageOnly"))
            {
                view.Hud.CheckTypography();
                yield return CheckFieldBook(initial);
                Debug.Log($"Language check passed {Screen.width}x{Screen.height}");
                Application.Quit(0);
                yield break;
            }

            bool pp3 = Environment.GetCommandLineArgs().Contains("-pp3");
            bool pp2 = Environment.GetCommandLineArgs().Contains("-pp2");
            if (pp2 || pp3 || Environment.GetCommandLineArgs().Contains("-pp1"))
            {
                yield return CompareLooks(pp3,pp2);
                Application.Quit(0);
                yield break;
            }

            yield return CheckMenu(initial);
            if (Environment.GetCommandLineArgs().Contains("-menuOnly"))
            {
                Application.Quit(0);
                yield break;
            }
#if GTD_G7
            yield return CheckEarth();
#endif
            Require(!view.Hud.Diagnostic,"diagnostic default");
            Debug.Log($"Workshop resolution {Screen.width}x{Screen.height}");
            yield return CheckBuilder(initial);
            Capture("Start");
            view.Hud.TestPointer=(new Vector2(382,72),false);
            yield return rendered;
            Capture("Hover");
            view.Hud.TestPointer=(new Vector2(382,72),true);
            yield return rendered;
            Capture("Pressed");
            view.Hud.TestPointer=null;
            yield return rendered;
            yield return CheckFieldBook(initial);
            void Key(KeyCode key,KeyCode modifier=KeyCode.None) =>
                view.Hud.ReadKeys(k=>k==key,k=>k==modifier);
            Key(KeyCode.Tab);
            Require(view.Hud.Keys.Cell==Tower,"tab");
            Key(KeyCode.Tab,KeyCode.RightShift);
            Require(view.Hud.Keys.Cell==Goal,"reverse tab");
            // Isolate simulated shortcuts from the local player's bindings.
            var bindings=new WorkshopKeys();
            bindings.Refresh(view.Game,view.Board,"Test-"+Guid.NewGuid());
            bindings.Focus(Goal);
            void Shortcut(KeyCode modifier) => bindings.Read(_=>Require(false,"modified tool"),
                (_,_)=>Require(false,"unexpected rebind"),k=>k==KeyCode.Alpha7,k=>k==modifier);
            Shortcut(KeyCode.LeftControl);
            bindings.Clear();
            Shortcut(KeyCode.RightAlt);
            Require(bindings.Cell==Goal,"Ctrl+7 / Alt+7");
            Shortcut(KeyCode.RightControl);
            bindings.Clear();
            Shortcut(KeyCode.LeftAlt);
            Require(bindings.Cell==-1,"unassign");
            Key(KeyCode.Alpha3);
            yield return rendered;
            Capture("Keyboard");
            Key(KeyCode.Alpha2);
            yield return rendered;
            float canvasHeight=Screen.height/Mathf.Min(Screen.width/1220f,Screen.height/720f);
            Click(1180,canvasHeight-30);
            yield return rendered;
            Require(view.Hud.Modal && view.HandleHud(Vector3.zero,true),"menu shield");
            Capture("Options");
            Require(view.Hud.ReadOverlay(k=>k==KeyCode.Escape) && !view.Hud.Modal,"Escape");
            yield return rendered;
            Require(initial==JsonUtility.ToJson(view.Game.Capture()),"selection changed game");
            CheckWorkshop(initial);
            CheckAudio();
            Debug.Log("A2 keyboard, pointer, overlays and typography passed");
            CheckToggle();
            yield return rendered;
            Capture("Diagnostic");
            CheckToggle();
            foreach (var kind in new WorkKind?[] { WorkKind.Wall, WorkKind.TowerUpgrade, null })
            {
                bool wall = kind == WorkKind.Wall;
                bool build = kind.HasValue;
                string label = kind?.ToString() ?? "NoOrder";
                if (build)
                {
                    Click(wall ? 480 : 575, 72);
                    yield return rendered;
                    view.Hud.BookKey(KeyCode.F1);
                    yield return rendered;
                    Click(810,41);
                    Require(view.Game.Capture().Pending.Length==0,"confirm through book");
                    view.Hud.BookKey(KeyCode.Escape);
                    yield return rendered;
                    Click(810, 41);
                    yield return rendered;
                    Require(view.Game.Step == 0 && view.Game.Capture().Pending.Single().Work.Kind == kind, "plan");
                    Capture(kind + "-Plan");
                }
                Click(1100, 72);
                var game = view.Game;
                var mission = game.Mission;
                int fork = Cell(4, 7);
                long finish = 0;
                int walking = 0;
                Vector3 grip = default;
                long waveStart = 0;
                var previous = mission.Capture();
                for (int tick = 1; tick <= 1200 && !mission.Finished; tick++)
                {
                    yield return rendered;
                    Require(game.Step == tick, $"{kind} clock {game.Step} expected {tick}");
                    var state = mission.Capture();
                    if (build)
                    {
                        var job = view.Board.Sections.Single();
                        if (job.Progress == 0) walking = tick;
                        if (tick == 200) grip = Grip();
                        if (tick == 204) Require(worker.hammer.activeInHierarchy &&
                            Vector3.Distance(grip, Grip()) > .001f, "hammer motion");
                        if (job.State == WorkState.Done && finish == 0) finish = tick;
                        if (tick == 210)
                        {
                            Capture(kind + "-Build");
                            Click(1100,72);
                            yield return rendered;
                            Require(game.Paused && game.Step==210,"pause");
                            Capture(kind + "-Pause");
                            Click(1100,72);
                        }
                        if (tick>=212 && tick<216) CheckToggle();
                        if (tick == 470)
                        {
                            Capture(kind + "-Wave");
                            view.Hud.BookKey(KeyCode.F1);
                        }
                        if (tick == 471) view.Hud.BookKey(KeyCode.RightArrow);
                        if (tick == 475)
                        {
                            view.Hud.CheckBook(view.Game.Construction.Water==null ? 2 : 3,Mathf.Min(Screen.width/1220f,Screen.height/720f)<.95f ? 0 : 1);
                            view.Hud.BookKey(KeyCode.LeftArrow);
                            view.Hud.BookKey(KeyCode.Escape);
                        }
                    }
                    bool closed = wall && finish > 0;
                    Require(mission.NextCell(fork, AttackerKind.Walker) == (closed ? fork - Width : fork + 1)
                        && mission.NextCell(fork, AttackerKind.Climber) == fork + 1, $"{kind} route {tick}");
                    if (state.Phase != previous.Phase)
                    {
                        if (state.Phase == MissionPhase.Attack) waveStart = tick;
                        Debug.Log($"Playtest {kind} {tick} {state.Phase} wave={state.Wave} health={state.Cauldron}");
                    }
                    for (int i = 0; i < state.Attackers.Length; i++)
                    {
                        var unit = state.Attackers[i];
                        if (previous.Wave != state.Wave || !previous.Attackers[i].Active) continue;
                        if (previous.Attackers[i].Cell == fork && unit.Cell != fork)
                            Debug.Log($"Playtest {kind} {tick} {unit.Kind} fork={fork}->{unit.Cell}");
                        if (!unit.Active)
                            Debug.Log($"Playtest {kind} {tick} {unit.Kind} duration={tick-waveStart} strike={unit.Struck}");
                    }
                    previous = state;
                }
                Require(mission.Phase == (build ? MissionPhase.Victory : MissionPhase.Defeat) &&
                    mission.Cauldron == (wall ? 2 : build ? 3 : 0) && (!build || finish > 0 && finish < 450),
                    kind + " outcome");
                Debug.Log($"Playtest {label} approach={walking} built={finish} end={game.Step} health={mission.Cauldron}");
                Capture(label + "-End");
                Click(1100, 72);
                yield return rendered;
                Require(view.Hud.Modal && view.Game.Mission.Finished,"restart guard");
                view.Hud.ClickMenu("confirm");
                yield return rendered;
                Require(JsonUtility.ToJson(view.Game.Capture()) == initial &&
                    !view.Models.Gate.activeSelf && !view.Models.Upgrade.activeSelf, kind + " restart");
            }
#if GTD_V5
            // Enter via the regular button and verify both branches of the guard.
            float screenHeight=Screen.height/Mathf.Min(Screen.width/1220f,Screen.height/720f);
            Click(1180,screenHeight-30);
            yield return rendered;
            view.Hud.ClickMenu("option4");
            yield return rendered;
            Require(view.Hud.Modal,"ground guard");
            view.Hud.ClickMenu("cancel");
            yield return rendered;
            Require(view.Hud.Modal && initial==JsonUtility.ToJson(view.Game.Capture()),"cancel ground");
            view.Hud.ClickMenu("back");
            yield return rendered;
            Require(!view.Hud.Modal,"ground menu return");
            Click(1180,screenHeight-30);
            yield return rendered;
            view.Hud.ClickMenu("option4");
            yield return rendered;
            view.Hud.ClickMenu("confirm");
            var land=GetComponent<GapView>();
            float deadline=Time.realtimeSinceStartup+45;
            while (land.Ground==null || !land.Ground.Ready)
            {
                Require(Time.realtimeSinceStartup<deadline,"ground start");
                yield return rendered;
            }
            Require(land.Ground.Game.Paused && land.Ground.Game.Step==0,"ground clock");
            Capture("Terrain");
            int checkedCells=0;
            for (int cell=0;cell<Count;cell++)
            {
                if (!GroundSession.Editable(cell) && cell!=Tower && cell!=Gap) continue;
                var point=Camera.main.WorldToScreenPoint(MissionModels.Point(cell,land.Map));
                Require(point.x>0 && point.x<Screen.width && point.y>0 && point.y<Screen.height &&
                    !land.Ground.HandleHud(point,false),"obscured ground cell "+cell);
                checkedCells++;
            }
            Debug.Log($"A2 ground targets clear: {checkedCells}");
            void GroundClick(float x,float y)
            {
                float scale=Mathf.Min(Screen.width/1220f,Screen.height/720f);
                Require(land.Ground.HandleHud(new Vector3(Screen.width/2f+(x-610)*scale,y*scale),true),"ground control");
            }
            GroundClick(256,65);
            yield return rendered;
            land.Ground.Hud.CheckBook(1,0);
            Capture("GroundBook");
            land.Ground.Hud.BookKey(KeyCode.Escape);
            yield return rendered;
            GroundClick(902,88);
            yield return rendered;
            Capture("Brushes");
            GroundClick(730,screenHeight/2-18);
            yield return rendered;
            Require(land.Ground.Tool==Brush.Bauplatz && land.Ground.Game.Step==0,"extra tool");
#endif
            Debug.Log($"PlaytestCheck passed v{Application.version} {Application.buildGUID}");
            Application.Quit(0);
        }
    }
}
#endif
