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
            // Click the actual canvas controls in reference units from the lower centre.
            void Click(float x,float bottom)
            {
                float scale=Mathf.Min(camera.pixelWidth/1220f,camera.pixelHeight/720f);
                Require(view.HandleHud(new Vector3(camera.pixelWidth/2f+(x-610)*scale,
                    bottom*scale,0),true),"Button missed");
                view.Frame();
            }
            Click(kind==WorkKind.Wall ? 480 : 575,72);
            Click(810,41);
            Require(view.Game.Capture().Pending.Single().Work.Kind==kind,"Wrong order");
            view.Advance(TimeSpan.FromSeconds(10));
            Require(view.Game.Step==0 && view.Game.Construction.Capture().Sections.Length==0,"Planning advanced");
            bool wall=kind==WorkKind.Wall;
            if (fps==30 && wall) Capture(camera,view,"Planung");
            var reference=GameSimulation.Restore(view.Game.Capture(),view.Game.RuleVersion);
            reference.Paused=false;
            Click(1100,72);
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

    private static void CheckPond(Camera camera,GapView land)
    {
        var view=land.Mission;
        int shore=Cell(15,8), bend=Cell(14,8), end=Cell(14,7);
        int[] channel={ end,bend,shore };
        void Dig(params int[] cells)
        {
            Require(view.Place(WorkKind.Trench,cells),"Plan pond trench");
            view.Begin();
            for(int i=0;i<200 && !cells.All(land.Map.IsTrench);i++)
                view.Advance(SimulationTime.StepDuration);
            Require(cells.All(land.Map.IsTrench),"Incomplete pond trench");
        }

        void Check(bool wet)
        {
            var loaded=LastGap.Load(view.Board.Map);
            Require(channel.All(i=>land.Map.HasPondWater(i)==wet && loaded.HasPondWater(i)==wet),
                "Pond mismatch between view and saved terrain");
            // Check the published geometry, independently of the simulation flags.
            var mesh=GameObject.Find(loaded.Water==null ? "Fichten und Tümpel" : "Wasserstand").GetComponent<MeshFilter>().sharedMesh;
            var vertices=mesh.vertices;
            var colors=mesh.colors;
            var indices=mesh.triangles;
            int[] faces=new int[Count];
            int[] coverage=new int[SurfaceWater.Size];
            for(int i=0;i<indices.Length;i+=3)
            {
                int a=indices[i], b=indices[i+1], c=indices[i+2];
                if(colors[a].a!=0 || (a==b && b==c)) continue; // inactive water slot
                Require(a!=b && b!=c && a!=c,"Broken water triangle");
                var center=(vertices[a]+vertices[b]+vertices[c])/3;
                int cell=Cell((int)center.x,(int)center.z);
                if(loaded.Water!=null)
                {
                    if(vertices[a].y!=vertices[b].y || vertices[b].y!=vertices[c].y) continue;
                    int x=(int)(center.x*3), z=(int)(center.z*3);
                    int sample=z*SurfaceWater.Columns+x;
                    int level=loaded.Water.Level(sample);
                    Require(loaded.Water.Visible(sample),"Dry sample covered");
                    for(int j=i;j<i+3;j++)
                    {
                        var p=vertices[indices[j]];
                        const float tolerance=.00001f;
                        bool Corner(float value,int index) => Mathf.Min(Mathf.Abs(value-index/3f),
                            Mathf.Abs(value-(index+1)/3f))<=tolerance;
                        if(Mathf.Abs(p.y-level*.000001f)>tolerance || !Corner(p.x,x) || !Corner(p.z,z))
                            throw new InvalidOperationException($"Water bounds {x},{z} level={level} vertex={p:F7}");
                    }
                    coverage[sample]++;
                    faces[cell]++;
                    continue;
                }
                faces[cell]++;
                for(int j=i;j<i+3;j++)
                {
                    var p=vertices[indices[j]];
                    Require(Mathf.Abs(p.y-PondLevelCm*.01f)<.0001f,"Water level");
                    if(!Pond(cell))
                        Require(p.x==Mathf.Round(p.x) && p.z==Mathf.Round(p.z),"Trench edge");
                }
            }
            if(loaded.Water!=null)
                for(int i=0;i<coverage.Length;i++)
                    Require(coverage[i]==(loaded.Water.Visible(i) ? 2 : 0),"Water coverage "+i);
            int total=loaded.Water==null ? 2 : 18;
            Require(channel.All(i=>faces[i]==(wet ? total : 0)) && faces[Cell(15,9)]==total,"Water mesh");
        }

        view.Restart();
        Dig(end,bend);
        Check(false);
        Require(view.Place(WorkKind.Trench,shore),"Plan shore");
        view.Advance(SimulationTime.StepDuration);
        Check(false);
        view.Change(WorkAction.Cancel);
        view.Advance(SimulationTime.StepDuration);
        Require(view.Board.Sections.Last().State==WorkState.Cancelled && !land.Map.IsTrench(shore),
            "Shore cancellation");
        Check(false);
        Capture(camera,view,"Seegraben-vorher");
        var pose=(camera.transform.position,camera.transform.rotation,camera.orthographicSize);
        Dig(shore);
        view.Advance(SimulationTime.StepDuration*15);
        Check(true);
        Capture(camera,view,"Seegraben-nachher");
        Require(pose==(camera.transform.position,camera.transform.rotation,camera.orthographicSize),
            "Pond camera changed");
        view.Restart();
        Check(false);
        Require(!channel.Any(land.Map.IsTrench),"Trench survived restart");
        Dig(shore);
        Require(land.Map.HasPondWater(shore) && !land.Map.HasPondWater(bend),"Shore first");
        Dig(bend,end,Cell(13,8));
        view.Advance(SimulationTime.StepDuration*15);
        Check(true);
        Require(land.Map.HasPondWater(Cell(13,8)),"Dry branch");
        Debug.Log("MissionCheck pond passed: both orders, cancel, restart, branch, reload, mesh and camera");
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
            CheckPond(camera,land);
            view.Restart();
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(120));
            Require(!land.Map.IsTrench(Gap) && view.Game.Mission.Phase==MissionPhase.Defeat,"Defeat");
            Debug.Log("MissionCheck passed: snapshots, routes, upgrades, priority, pause, cancel, trench, defeat, restart");
        }
        finally { camera.targetTexture=null; Object.DestroyImmediate(target); }
    }
}
