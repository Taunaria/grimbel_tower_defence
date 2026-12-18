#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;

namespace Grimbel.Map
{
    public sealed partial class PlaytestCheck
    {
        readonly Look[] presets = { Look.A, Look.B, Look.C };

        IEnumerator CompareLooks()
        {
            var land = GetComponent<GapView>();
            land.enabled = false; // Own the clock and pointer, including during PNG encoding.
            var camera = Camera.main;
            var hud = view.Hud;
            var step = SimulationTime.StepDuration;
            string size = $"{Screen.width}x{Screen.height}";
            string State() => JsonUtility.ToJson(view.Game.Capture());
            void Press(int x,int y)
            {
                hud.TestPointer = (new Vector2(x,y),false);
                Click(x,y);
                hud.TestPointer = (new Vector2(-100,-100),false);
                view.HandleHud(Vector3.zero,false);
            }
            void ResetBoard(Look preset)
            {
                hud.TestTime = 0;
                hud.TestPointer = (new Vector2(-100,-100),false);
                hud.Reduced = false;
                hud.Speech = true;
                view.Models.Gestures.Seed(758);
                view.Restart();
                view.SelectLook(preset);
                view.HandleHud(Vector3.zero,false);
                Press(480,72);
                hud.TestTime = 1;
                view.Frame();
            }
            void StartWall()
            {
                Press(810,41);
                Require(view.Game.Capture().Pending.Single().Work.Kind == WorkKind.Wall, "PP1 wall");
                view.Begin();
            }
            void Tick(int tick)
            {
                hud.TestTime = 1 + tick*.1;
                view.Advance(step);
                view.Frame();
                Require(view.Game.Step == tick, "PP1 clock");
            }
            byte[] Image(string name)
            {
                var image = new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
                try
                {
                    image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                    var bytes = image.EncodeToPNG();
                    File.WriteAllBytes(Path.Combine(output,$"PP1-{size}-{name}.png"),bytes);
                    return bytes;
                }
                finally { Destroy(image); }
            }

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Debug.Log($"PP1 {size} {SystemInfo.deviceModel} {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} vsync={QualitySettings.vSyncCount}");
            if (Environment.GetCommandLineArgs().Contains("-timings"))
            {
                // Three balanced orders. No readback or file output in the measured interval.
                var samples = new double[200];
                for (int round=0; round<3; round++)
                for (int i=0; i<3; i++)
                {
                    var preset = presets[(round+i)%3];
                    ResetBoard(preset);
                    yield return rendered;
                    StartWall();
                    double last = 0;
                    for (int tick=1; tick<=435; tick++)
                    {
                        Tick(tick);
                        yield return rendered;
                        double now = Time.realtimeSinceStartupAsDouble;
                        if (tick>=236) samples[tick-236] = (now-last)*1000;
                        last = now;
                    }
                    int peak = Array.IndexOf(samples,samples.Max())+236;
                    double wall = samples[326-236];
                    Array.Sort(samples);
                    Debug.Log(FormattableString.Invariant($"PP1 ms {size} {round+1} {preset} median={(samples[99]+samples[100])/2:F3} p95={samples[189]:F3} max={samples[199]:F3} peak={peak} wall={wall:F3}"));
                }
                Debug.Log("PP1 timings passed");
                yield break;
            }

            ResetBoard(Look.A);
            yield return rendered;
            var pose = (camera.transform.position,camera.transform.rotation,camera.orthographicSize);
            Debug.Log($"PP1 camera {pose.Item1:F5} {pose.Item2:F6} {pose.Item3:F6}");
            IEnumerator Series(string motif)
            {
                string before = State();
                byte[] original = null, graded = null;
                foreach (var preset in new[]{Look.A,Look.B,Look.C,Look.A})
                {
                    view.SelectLook(preset);
                    if (motif=="UI") camera.cullingMask = 0;
                    view.Frame();
                    // The PC renderer cycles seven blue-noise maps per camera and chooses
                    // fresh UV offsets. Align the first world pass across stacks.
                    for (int n=0; n<7; n++) yield return rendered;
                    var random = UnityEngine.Random.state;
                    UnityEngine.Random.InitState(758);
                    yield return rendered;
                    UnityEngine.Random.state = random;
                    Require(before==State() && pose==(camera.transform.position,camera.transform.rotation,camera.orthographicSize), motif+" state or camera");
                    bool back = preset==Look.A && original!=null;
                    var png = Image(motif+"-"+(back ? "back" : preset.ToString()));
                    if (back) Require(original.SequenceEqual(png), motif+" A return");
                    else if (preset==Look.A) original = png;
                    else if (preset==Look.B) graded = png;
                    else if (motif=="UI") Require(graded.SequenceEqual(png),"UI affected by bloom");
                    else if (motif=="Planung" || motif=="Angriff")
                        Require(!original.SequenceEqual(graded) && !graded.SequenceEqual(png),motif+" missing effect");
                    for (int n=0; n<6; n++) yield return rendered;
                }
            }
            yield return Series("Planung");
            hud.BookKey(KeyCode.F1);
            hud.TestTime = 1.5;
            view.Frame();
            hud.CheckBook(2,0);
            int mask = camera.cullingMask;
            // Flat background isolates the complete book and HUD, including translucent edges.
            camera.cullingMask = 0;
            yield return Series("UI");
            camera.cullingMask = mask;
            hud.BookKey(KeyCode.Escape);
            ResetBoard(Look.C);
            land.ShowGrid(true);
            view.Frame();
            yield return rendered;
            Image("Raster");
            view.FrameLook(20,.8f);
            yield return rendered;
            Require(camera.transform.position!=pose.Item1 && view.Game.Step==0 && view.Game.Paused,"PP1 turn during pause");
            Image("Drehung");
            land.ShowGrid(false);
            ResetBoard(Look.A);
            StartWall();
            for (int tick=1; tick<=470; tick++)
            {
                Tick(tick);
                yield return rendered;
            }
            Require(view.Game.Mission.Capture().Attackers.Any(a=>a.Active),"PP1 attacker");
            yield return Series("Angriff");
            Debug.Log("PP1 captures passed");
        }
    }
}
#endif
