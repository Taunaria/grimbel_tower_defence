using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using Grimbel.Simulation;
using UnityEngine;
using Object = UnityEngine.Object;

public static class SquareMissionVariants
{
    public static void Run()
    {
        ProjectCheck.Run();
        Directory.CreateDirectory("artifacts/1109");
        var camera=Camera.main;
        var land=camera.GetComponent<GapView>();
        land.Open();
        land.StartMission();
        var view=land.Mission;
        var foundation=GameObject.Find("Kesselsteine");
        var hud=GameObject.Find("Dorfwacht");
        var sun=Object.FindFirstObjectByType<Light>();
        if (!foundation || !hud || !sun) throw new InvalidOperationException("Mission scene references");
        var oldColor=sun.color;
        var oldIntensity=sun.intensity;
        var oldTarget=camera.targetTexture;
        var oldActive=RenderTexture.active;
        var target=new RenderTexture(1280,720,24);
        var picture=new Texture2D(1280,720,TextureFormat.RGB24,false);
        camera.targetTexture=target;
        try
        {
            void Capture(string name,bool night,bool showHud,bool close)
            {
                hud.SetActive(true);
                view.Frame();
                if (close)
                {
                    camera.orthographicSize=2;
                    camera.transform.position=MissionModels.Point(LastGap.Goal)+Vector3.up*.6f-camera.transform.forward*24;
                }
                hud.SetActive(showHud);
                sun.color=night ? new Color(.32f,.42f,.75f) : oldColor;
                sun.intensity=night ? .35f : oldIntensity;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active=target;
                picture.ReadPixels(new Rect(0,0,1280,720),0,0);
                picture.Apply();
                if (picture.GetPixels32().Distinct().Take(250).Count()<250)
                    throw new InvalidOperationException(name+" empty");
                File.WriteAllBytes("artifacts/1109/"+name+".png",picture.EncodeToPNG());
                Debug.Log($"SquareMissionVariants {name} tick={view.Game.Step} night={night} hud={showHud} close={close}");
            }
            Capture("Mission-Day-Hud-Normal",false,true,false);
            Capture("Mission-Day-NoHud-Close",false,false,true);
            Capture("Mission-Night-Hud-Normal",true,true,false);
            Capture("Mission-Night-NoHud-Close",true,false,true);
            hud.SetActive(true);
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(55));
            Capture("Mission-Attack",false,true,false);
            if (view.Game.Step == 0) throw new InvalidOperationException("Attack did not advance");
            view.Restart();
            view.Begin();
            bool reached=false;
            for (int step=0; step<1000 && !view.Game.Mission.Finished; step++)
            {
                view.Advance(SimulationTime.StepDuration);
                var attackers=view.Game.Mission.Capture().Attackers;
                if (!attackers.Any(a=>a.Active && a.Cell==LastGap.Goal)) continue;
                Capture("Mission-Strike-Close",false,false,true);
                reached=true;
                break;
            }
            if (!reached) throw new InvalidOperationException("No attacker reached the objective");
            view.Restart();
            int adjacent=LastGap.Cell(19,6);
            int before=land.Map.Height(adjacent);
            if (!view.Place(WorkKind.Trench,adjacent)) throw new InvalidOperationException("Adjacent terrain order rejected");
            view.Begin();
            for (int step=0; step<900 && !land.Map.IsTrench(adjacent) && !view.Game.Mission.Finished; step++)
                view.Advance(SimulationTime.StepDuration);
            if (!land.Map.IsTrench(adjacent) || land.Map.Height(adjacent)>=before)
                throw new InvalidOperationException("Adjacent trench not completed");
            int after=land.Map.Height(adjacent);
            view.Frame();
            if ((foundation.transform.position-MissionModels.Point(LastGap.Goal,land.Map)).magnitude>.001f)
                throw new InvalidOperationException("Foundation anchor changed with adjacent terrain");
            if (foundation.activeSelf)
                throw new InvalidOperationException("Foundation remains over altered neighbouring ground");
            Capture("Mission-Terrain-Close",false,false,true);
            view.Restart();
            view.Frame();
            if (!foundation.activeSelf) throw new InvalidOperationException("Foundation did not return after restart");
            Debug.Log($"SquareMissionVariants adjacent trench height {before} -> {after}");
            Debug.Log("SquareMissionVariants passed");
        }
        finally
        {
            hud.SetActive(true);
            sun.color=oldColor;
            sun.intensity=oldIntensity;
            camera.targetTexture=oldTarget;
            RenderTexture.active=oldActive;
            Object.DestroyImmediate(picture);
            Object.DestroyImmediate(target);
        }
    }
}
