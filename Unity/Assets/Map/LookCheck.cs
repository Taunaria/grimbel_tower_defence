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

        IEnumerator CompareLooks(bool pp3,bool pp2)
        {
            string run = pp3 ? "PP3" : pp2 ? "PP2" : "PP1";
            void Select(Look preset)
            {
                if (pp2) view.SelectLook(Look.C,contours:preset switch
                {
                    Look.B => Contours.All, Look.C => Contours.Selective, _ => Contours.Off
                });
                else if (!pp3) view.SelectLook(preset);
                else view.SelectLook(Look.C,preset switch
                {
                    Look.B => Focus.Light, Look.C => Focus.Strong, _ => Focus.Sharp
                });
            }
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
                Select(preset);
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
                    File.WriteAllBytes(Path.Combine(output,$"{run}-{size}-{name}.png"),bytes);
                    return bytes;
                }
                finally { Destroy(image); }
            }

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Debug.Log($"{run} {size} {SystemInfo.deviceModel} {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} vsync={QualitySettings.vSyncCount}");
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
                    Debug.Log(FormattableString.Invariant($"{run} ms {size} {round+1} {preset} median={(samples[99]+samples[100])/2:F3} p95={samples[189]:F3} max={samples[199]:F3} peak={peak} wall={wall:F3}"));
                }
                Debug.Log($"{run} timings passed");
                yield break;
            }

            ResetBoard(Look.A);
            yield return rendered;
            var pose = (camera.transform.position,camera.transform.rotation,camera.orthographicSize);
            Debug.Log($"{run} camera {pose.Item1:F5} {pose.Item2:F6} {pose.Item3:F6}");
            IEnumerator Series(string motif, bool turned=false)
            {
                string before = State();
                if (turned) view.FrameLook(20,.8f);
                var fixedPose = (camera.transform.position,camera.transform.rotation,camera.orthographicSize);
                byte[] original = null, graded = null;
                foreach (var preset in new[]{Look.A,Look.B,Look.C,Look.A})
                {
                    Select(preset);
                    if (motif=="UI") camera.cullingMask = 0;
                    view.Frame();
                    if (turned) view.FrameLook(20,.8f);
                    // The PC renderer cycles seven blue-noise maps per camera and chooses
                    // fresh UV offsets. Align the first world pass across stacks.
                    for (int n=0; n<7; n++) yield return rendered;
                    var random = UnityEngine.Random.state;
                    UnityEngine.Random.InitState(758);
                    yield return rendered;
                    UnityEngine.Random.state = random;
                    Require(before==State() && fixedPose==(camera.transform.position,camera.transform.rotation,camera.orthographicSize), motif+" state or camera");
                    bool back = preset==Look.A && original!=null;
                    var png = Image(motif+"-"+(back ? "back" : preset.ToString()));
                    if (back) Require(original.SequenceEqual(png), motif+" A return");
                    else if (preset==Look.A) original = png;
                    else if (preset==Look.B) graded = png;
                    else if (motif=="UI") Require(graded.SequenceEqual(png) && (!(pp2 || pp3) || original.SequenceEqual(png)),"UI affected");
                    else
                        Require(!original.SequenceEqual(graded) && !graded.SequenceEqual(png),motif+" missing effect");
                    for (int n=0; n<6; n++) yield return rendered;
                }
                if (pp3 && motif!="UI")
                {
                    view.SelectLook(Look.C,Focus.Mask);
                    if (turned) view.FrameLook(20,.8f);
                    yield return rendered;
                    Image(motif+"-Maske");
                    Select(Look.A);
                }
            }
            yield return Series("Planung");
            hud.BookKey(KeyCode.F1);
            hud.TestTime = 1.5;
            view.Frame();
            hud.CheckBook(view.Game.Construction.Water==null ? 2 : 3,0);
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
            if (pp2 || pp3)
            {
                foreach (var mode in pp2 ? presets : new[]{Look.C})
                {
                    Select(mode);
                    for (int n=0;n<=32;n++)
                    {
                        view.FrameLook(-12+n,1-n/160f);
                        // Align SSAO across the three camera sweeps.
                        if (pp2) for (int j=0;j<6;j++) yield return rendered;
                        var state = UnityEngine.Random.state;
                        if (pp2) UnityEngine.Random.InitState(758);
                        yield return rendered;
                        if (pp2) UnityEngine.Random.state = state;
                        Require(view.Game.Paused && view.Game.Step==0,run+" paused orbit");
                        if (pp2) Image($"Orbit-{n:00}-{mode}");
                    }
                }
                yield return Series("Raster-Zoom",true);
            }
            view.FrameLook(20,.8f);
            yield return rendered;
            Require(camera.transform.position!=pose.Item1 && view.Game.Step==0 && view.Game.Paused,"PP1 turn during pause");
            Image("Drehung");
            land.ShowGrid(false);
            ResetBoard(Look.A);
            StartWall();
            bool edge = false;
            for (int tick=1; tick<=470; tick++)
            {
                Tick(tick);
                yield return rendered;
                if (pp3 && !edge && view.Game.Mission.Capture().Attackers.Any(a=>a.Active && a.Cell==LastGap.Entrance))
                {
                    edge = true;
                    Debug.Log($"PP3 entrance tick {tick}");
                    yield return Series("Rand",true);
                }
            }
            Require(!pp3 || edge,"PP3 entrance");
            Require(view.Game.Mission.Capture().Attackers.Any(a=>a.Active),"PP1 attacker");
            yield return Series("Angriff");
            Debug.Log($"{run} captures passed");
        }
    }
}
#endif
