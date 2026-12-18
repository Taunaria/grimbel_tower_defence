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
    public sealed class PlaytestCheck : MonoBehaviour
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
            view.Hud.ToggleDiagnostic();
            view.Frame();
            Require(previous!=view.Hud.Diagnostic && before==JsonUtility.ToJson(view.Game.Capture()) &&
                pose==(camera.position,camera.rotation) && focus==view.Hud.Keys.Cell,"diagnostic changed play");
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
            var worker = FindObjectsByType<GrimbelActor>(FindObjectsSortMode.None).First(a => a.hammer);
            Vector3 Grip() => worker.transform.InverseTransformPoint(worker.hammer.transform.parent.position);
            Require(view.Game.Paused && view.Game.Step == 0 && view.Game.Seed == 758 && view.Game.Mission.Cauldron == 3 &&
                view.Game.Construction.Free.Equals(new Materials(6, 2)), "initial state");

            Require(!view.Hud.Diagnostic,"diagnostic default");
            Debug.Log($"Workshop resolution {Screen.width}x{Screen.height}");
            Capture("Start");
            Click(256,65);
            yield return rendered;
            Require(view.Hud.Modal && view.HandleHud(Vector3.zero,true),"book click-through");
            Click(610,Screen.height/(2*Mathf.Min(Screen.width/1220f,Screen.height/720f))-88);
            yield return rendered;
            Require(!view.Hud.Modal && initial==JsonUtility.ToJson(view.Game.Capture()),"book close");
            view.Hud.Keys.Cycle(false);
            Require(view.Hud.Keys.Cell==Tower,"tab");
            view.Hud.Keys.Cycle(true);
            Require(view.Hud.Keys.Cell==Goal,"reverse tab");
            view.Hud.Keys.Clear();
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
                        if (tick == 210) Capture(kind + "-Build");
                        if (tick>=212 && tick<216) CheckToggle();
                        if (tick == 470) Capture(kind + "-Wave");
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
                Click(730,Screen.height/(2*Mathf.Min(Screen.width/1220f,Screen.height/720f))-55);
                yield return rendered;
                Require(JsonUtility.ToJson(view.Game.Capture()) == initial &&
                    !view.Models.Gate.activeSelf && !view.Models.Upgrade.activeSelf, kind + " restart");
            }
#if GTD_V5
            // Enter via the regular button and verify both branches of the guard.
            float screenHeight=Screen.height/Mathf.Min(Screen.width/1220f,Screen.height/720f);
            Click(100,screenHeight-80);
            yield return rendered;
            Require(view.Hud.Modal,"ground guard");
            Click(490,screenHeight/2-55);
            yield return rendered;
            Require(!view.Hud.Modal && initial==JsonUtility.ToJson(view.Game.Capture()),"cancel ground");
            Click(100,screenHeight-80);
            yield return rendered;
            Click(730,screenHeight/2-55);
            var land=GetComponent<GapView>();
            float deadline=Time.realtimeSinceStartup+45;
            while (land.Ground==null || !land.Ground.Ready)
            {
                Require(Time.realtimeSinceStartup<deadline,"ground start");
                yield return rendered;
            }
            Require(land.Ground.Game.Paused && land.Ground.Game.Step==0,"ground clock");
            Capture("Terrain");
#endif
            Debug.Log($"PlaytestCheck passed v{Application.version} {Application.buildGUID}");
            Application.Quit(0);
        }
    }
}
#endif
