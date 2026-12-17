using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using Grimbel.Simulation;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
using static Grimbel.Simulation.LastGap;

// Run in an isolated editor with a graphics device. Drives the same controller,
// command queue, animation sampling and camera canvas used by SampleScene.
public static class MissionCheck
{
    private const string Output="artifacts/760/";

    private static void Require(bool ok,string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    private static void Capture(Camera camera,MissionView view,string name)
    {
        view.Frame();
        Canvas.ForceUpdateCanvases();
        var old=RenderTexture.active;
        var rt=camera.targetTexture;
        var texture=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        try
        {
            camera.Render();
            RenderTexture.active=rt;
            texture.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            texture.Apply();
            var pixels=texture.GetPixels32();
            Require(pixels.Distinct().Take(500).Count()==500 &&
                !pixels.Any(p=>p.r>248 && p.b>248 && p.g<8),name+" missing material or empty");
            File.WriteAllBytes(Output+name+".jpg",texture.EncodeToJPG(88));
            Debug.Log($"MissionCheck {name} step {view.Game.Step} {view.Game.Mission.Phase}");
        }
        finally { RenderTexture.active=old; Object.DestroyImmediate(texture); }
    }

    private static void Compare(Camera camera,MissionView view,WorkKind kind,int health)
    {
        var trace=new System.Collections.Generic.List<string>();
        foreach (int fps in new[]{30,60})
        {
            view.Restart();
            Require(view.Game.Paused && view.Game.Step==0 && view.Game.Construction.Free.Stone==6 &&
                !view.Models.Gate.activeSelf && !view.Models.Upgrade.activeSelf,"Restart");
            // Click the actual canvas controls in reference units from the right edge.
            void Click(float right,float top)
            {
                float scale=Mathf.Min(camera.pixelWidth/1220f,camera.pixelHeight/720f);
                Require(view.HandleHud(new Vector3(camera.pixelWidth-right*scale,
                    camera.pixelHeight-top*scale,0),true),"Button missed");
                view.Frame();
            }
            Click(kind==WorkKind.Wall ? 226 : 88,196);
            Click(156,344);
            Require(view.Game.Capture().Pending.Single().Work.Kind==kind,"Wrong order");
            view.Advance(TimeSpan.FromSeconds(10));
            Require(view.Game.Step==0 && view.Game.Construction.Capture().Sections.Length==0,"Planning advanced");
            bool wall=kind==WorkKind.Wall;
            if (fps==30 && wall) Capture(camera,view,"Planung");
            var reference=GameSimulation.Restore(view.Game.Capture(),view.Game.RuleVersion);
            reference.Paused=false;
            Click(156,camera.pixelHeight/Mathf.Min(camera.pixelWidth/1220f,camera.pixelHeight/720f)-50);
            Require(!view.Game.Paused,"Start button");
            long previous=0;
            int finish=0;
            bool wave=false,climbed=false;
            for (int frame=1;frame<=fps*120 && !view.Game.Mission.Finished;frame++)
            {
                long time=TimeSpan.TicksPerSecond*(long)frame/fps;
                long step=view.Game.Step;
                view.Advance(TimeSpan.FromTicks(time-previous));
                previous=time;
                if (view.Game.Step==step) continue;
                reference.Advance(SimulationTime.StepDuration);
                var state=view.Game.Capture();
                string json=JsonUtility.ToJson(state);
                int index=(int)state.Step-1;
                Require(json==JsonUtility.ToJson(reference.Capture()),$"{kind} {fps} reference step {state.Step}");
                if (fps==30) trace.Add(json);
                else Require(index<trace.Count && trace[index]==json,$"{kind} fps mismatch step {state.Step}");
                var job=state.Construction.Sections.Single();
                bool done=job.State==WorkState.Done;
                if (!done && job.State==WorkState.Walking) Require(job.Progress==0,"Early progress");
                if (done && finish==0) finish=index+1;
                Require(view.Models.Gate.activeSelf==(wall && done) &&
                    view.Models.Upgrade.activeSelf==(!wall && done),"Stage mismatch "+state.Step);
                int fork=Cell(4,7);
                Require(view.Game.Mission.NextCell(fork,AttackerKind.Walker)==
                    (wall && done ? fork-Width : fork+1),"Walker route "+state.Step);
                Require(view.Game.Mission.NextCell(fork,AttackerKind.Climber)==fork+1,"Climb route");
                if (state.Mission.Attackers.Any(a=>a.Kind==AttackerKind.Climber && a.Cell==Gap)) climbed=true;
                if (fps!=30) continue;
                if (wall && state.Step==210) Capture(camera,view,"Bau");
                if (!wall && state.Step==440) Capture(camera,view,"Balliste");
                if (wall && !wave && state.Mission.Wave==2 && climbed)
                {
                    Capture(camera,view,"Welle");
                    wave=true;
                }
            }
            Require(view.Game.Mission.Phase==MissionPhase.Victory && view.Game.Mission.Cauldron==health &&
                finish>0 && finish<450 && (!wall || climbed) && view.Game.Step==trace.Count,"Outcome "+kind);
            if (fps==30 && wall) Capture(camera,view,"Ergebnis");
            Debug.Log($"MissionCheck {kind} {fps} fps, built {finish}, steps {trace.Count}, health {health}");
        }
    }

    public static void Run()
    {
        ProjectCheck.Run();
        Directory.CreateDirectory(Output);
        ShaderUtil.allowAsyncCompilation=false;
        var camera=Camera.main;
        var target=new RenderTexture(1440,900,24);
        camera.targetTexture=target;
        try
        {
            var land=camera.GetComponent<GapView>();
            land.Open();
            land.StartMission();
            var view=land.Mission;
            foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                skin.forceMatrixRecalculationPerRender=true;
            camera.Render();
            Compare(camera,view,WorkKind.Wall,2);
            Compare(camera,view,WorkKind.TowerUpgrade,3);
            view.Restart();
            Require(view.Place(WorkKind.Wall,Gap) && view.Place(WorkKind.TowerUpgrade,Tower),"Priority setup");
            view.Change(WorkAction.Prioritize);
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(5));
            Require(view.Board.Sections[0].State==WorkState.MissingMaterials &&
                view.Board.Sections[1].Progress>0,"Reservation or priority");
            view.Change(WorkAction.Pause);
            view.Advance(SimulationTime.StepDuration);
            Require(view.Board.Sections[1].State==WorkState.Paused,"Pause");
            view.Change(WorkAction.Cancel);
            view.Advance(SimulationTime.StepDuration);
            Require(view.Board.Sections[1].State==WorkState.Cancelled,"Cancel");
            view.Restart();
            Require(!view.Place(WorkKind.Trench,Goal) && view.Place(WorkKind.Trench,Gap-1,Gap),"Trench");
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(30));
            Require(land.Map.IsTrench(Gap-1) && land.Map.IsTrench(Gap),"Trench mesh");
            view.Restart();
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(120));
            Require(!land.Map.IsTrench(Gap) && view.Game.Mission.Phase==MissionPhase.Defeat,"Defeat");
            Debug.Log("MissionCheck passed: snapshots, routes, upgrades, priority, pause, cancel, trench, defeat, restart");
        }
        finally { camera.targetTexture=null; Object.DestroyImmediate(target); }
    }
}
