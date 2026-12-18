#if GTD_V5
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Grimbel.Map;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;
using Clock=System.Diagnostics.Stopwatch;

public static partial class GroundCheck
{
    static Camera eye;
    static GapView land;
    static GroundView View=>land.Ground;
    static GroundSession S=>View.Session;
    static GameSimulation Game=>S.Game;
    static string output;
    static readonly TimeSpan Tick=SimulationTime.StepDuration;

    static void Check(bool ok,string reason)
    {
        if(!ok) throw new InvalidDataException($"Ground check: {reason}");
    }

#if UNITY_EDITOR
    public static void Run()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        UnityEditor.ShaderUtil.allowAsyncCompilation=false;
        Test(Path.GetDirectoryName(Application.dataPath));
    }
#else
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Player()
    {
        var args=Environment.GetCommandLineArgs();
        int i=Array.IndexOf(args,"-ground816");
        bool waves=args.Contains("-ground817");
        if(waves) i=Array.IndexOf(args,"-ground817");
        if(i<0) return;
        Application.runInBackground=true;
        Camera.main.GetComponent<GapView>().enabled=false;
        Test(args[i+1],waves);
    }
#endif

    static async void Test(string root,bool waves=false)
    {
        int exit=1;
        try
        {
            output=Path.Combine(root,"proof",Application.platform.ToString());
            Directory.CreateDirectory(output);
            eye=Camera.main;
            eye.targetTexture=new RenderTexture(1440,900,24);
            land=eye.GetComponent<GapView>();
            land.Open();
            land.StartMission();
            land.StartGround();
            foreach(var skin in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                skin.forceMatrixRecalculationPerRender=true;
            await Settle("start");
            if(waves)
            {
                await Waves();
                Debug.Log($"G5 PASS {Application.platform} {Application.buildGUID}");
            }
            else
            {
                await Trench();
                await Repairs();
                await Variants();
                await LocalTiming();
                land.StartMission();
                Check(land.Mission.Game.RuleVersion==LastGapMission.Version,"comparison");
                Debug.Log("G4 PASS "+Application.platform);
            }
            exit=0;
        }
        catch(Exception e) { Debug.LogException(e); }
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(exit);
#else
        Application.Quit(exit);
#endif
    }

    static void Capture(string name)
    {
        View.Frame();
        Canvas.ForceUpdateCanvases();
        var old=RenderTexture.active;
        var image=new Texture2D(1440,900,TextureFormat.RGB24,false);
        try
        {
            eye.Render();
            RenderTexture.active=eye.targetTexture;
            image.ReadPixels(new Rect(0,0,1440,900),0,0);
            image.Apply();
            var pixels=image.GetPixels32();
            Check(pixels.Distinct().Take(500).Count()==500 &&
                !pixels.Any(p=>p.r>248 && p.b>248 && p.g<8),name+" missing shader");
            File.WriteAllBytes(Path.Combine(output,name+".jpg"),image.EncodeToJPG(90));
        }
        finally
        {
            RenderTexture.active=old;
            if(Application.isPlaying) UnityEngine.Object.Destroy(image);
            else UnityEngine.Object.DestroyImmediate(image);
        }
    }

    static async Task Settle(string stage)
    {
        var clock=Clock.StartNew();
        View.Frame();
        while(!View.Ready)
        {
            Check(clock.Elapsed.TotalSeconds<90,stage+" timeout");
            await Task.Delay(10);
            View.Frame();
        }
        var surface=View.Surface;
        Check(surface.Published==S.Revision && land.Map.Revision==S.Revision,stage+" revision");
        var copy=new GroundSurface.Samples(S);
        var keys=surface.Tiles.Keys.ToArray();
        var dense=await Task.Run(()=>keys.Select(copy.Build).ToArray());
        for(int i=0;i<keys.Length;i++)
        {
            var tile=surface.Tiles[keys[i]];
            var mesh=tile.sharedMesh;
            var expected=dense[i];
            Check(mesh==tile.GetComponent<MeshCollider>().sharedMesh &&
                mesh.vertices.SequenceEqual(expected.Vertices) && mesh.normals.SequenceEqual(expected.Normals) &&
                mesh.triangles.SequenceEqual(expected.Indices) && mesh.colors.SequenceEqual(expected.Colors),
                stage+" mesh "+keys[i]);
        }
        for(int i=0;i<Count;i++)
        {
            var p=MissionModels.Point(i,land.Map);
            Check(surface.Pick(new Ray(p+Vector3.up*20,Vector3.down))==i,stage+" ray "+i);
            foreach(int j in new[]{i-1,i+1,i-Width,i+Width})
            {
                int expected=(uint)j>=Count || Game.Construction.IsWall(i) || Game.Construction.IsWall(j) ? -1 : land.Map.TravelCost(i,j);
                Check(Game.Construction.TravelCost(i,j)==expected,stage+" path "+i);
            }
        }
        Debug.Log($"G4 {stage} tick={Game.Step} revision={S.Revision} tiles={surface.LastTiles} discarded={surface.Discarded} soil={S.Soil} held={S.HeldSoil} fill={S.Fill}");
    }

    static void Until(Func<bool> done)
    {
        long end=Game.Step+1100;
        while(!done())
        {
            Check(!Game.Paused && !Game.Mission.Finished && Game.Step<end,"timeout at "+Game.Step);
            View.Advance(Tick);
        }
    }

    static void Earth(Brush brush,int cell,int length=1)
    {
        View.Choose(brush,length);
        View.Preview(cell);
        Check(View.Bill!=null,brush+" "+View.Notice);
        View.Place(WorkKind.Terrain);
        Check(S.Order>0,brush+" "+View.Notice);
    }

    static async Task Trench()
    {
        int start=Cell(12,8);
        View.Choose(Brush.Graben,4);
        View.Preview(start);
        Check(View.Bill?.Recovered==108 && S.Soil==0 && S.Revision==0,"preview "+View.Notice);
        Capture("preview");
        View.Angle=25;
        View.Place(WorkKind.Terrain);
        View.Toggle();
        View.Advance(Tick);
        Check(Game.Construction.Capture().Workers.Any(w=>w.NextCell>=0) && S.Soil==0,"approach");
        Until(()=>S.Revision==1);
        View.Frame();
        Until(()=>S.Revision==2);
        var half=S.Save();
        Check(S.Soil==54 && Game.Construction.TravelCost(start-Width,start)==45,"half");
        await Settle("burst");
        Check(View.Surface.Discarded>0 && View.Surface.LastTiles<24,"local burst");
        Capture("half");
        Until(()=>S.Revision==3);
        View.Frame();
        View.Load(half);
        await Settle("load");
        Check(S.Soil==54 && S.Revision==2,"reload");
        View.Change(WorkAction.Cancel);
        View.Toggle();
        View.Advance(Tick*100);
        Check(S.Soil==54 && S.Order==0,"cancel");
        View.Load(half);
        await Settle("resume");
        View.Toggle();
        Until(()=>S.Order==0);
        await Settle("final");
        Check(S.Soil==108 && S.Revision==4 && View.Surface.LastTiles<24,"resume");
        Capture("final");
        Earth(Brush.Erdwall,Cell(12,7),2);
        Check(S.HeldSoil==36 && S.Soil==72,"wall reservation");
        Until(()=>S.Revision==5);
        View.Change(WorkAction.Cancel);
        View.Advance(Tick);
        View.Change(WorkAction.Cancel);
        View.Advance(Tick);
        Check(S.Soil==90 && S.HeldSoil==0,"partial wall");
        View.Frame();
        View.Restart();
        await Settle("restart");
        Check(View.Surface.Discarded>=3 && S.Soil==0 && S.Revision==0,"retired world");
    }

    static async Task Repairs()
    {
        View.Angle=-12;
        View.Place(WorkKind.TowerUpgrade);
        View.Toggle();
        Until(()=>Game.Mission.Phase==MissionPhase.Recovery);
        Check(Game.Construction.TowerDamaged && Game.Construction.TowerUpgraded,"damage");
        Capture("damage");
        View.Place(WorkKind.Repair);
        View.Advance(Tick);
        View.Change(WorkAction.Cancel);
        View.Advance(Tick);
        Check(Game.Construction.RepairWood==1 && Game.Construction.TowerDamaged,"cancel repair");
        View.Place(WorkKind.Repair);
        View.Advance(Tick);
        View.Load(S.Save());
        await Settle("repair-load");
        View.Toggle();
        Until(()=>!Game.Construction.TowerDamaged);
        Check(Game.Construction.RepairWood==0 && Game.Construction.TowerUpgraded,"repair");
        Capture("repaired");
        Until(()=>Game.Mission.Finished);
        Check(Game.Mission.Cauldron==3 && !Game.Construction.TowerDamaged,"repair end");
        Debug.Log("G4 repair cancelled, resumed, consumed one wood and retained upgrade");
    }

    // Separate from #812's paired control. Time one confirmation and all
    // main-thread pumps through the actual mission view, including its HUD.
    static async Task LocalTiming()
    {
        View.Restart();
        await Settle("timing-start");
        Earth(Brush.Graben,Cell(12,8),4);
        View.Toggle();
        for(int section=1;section<=4;section++)
        {
            var total=new Clock();
            while(S.Revision<section)
            {
                Check(!Game.Mission.Finished,"timing timeout");
                total.Restart();
                View.Advance(Tick);
            }
            View.Frame();
            double main=total.Elapsed.TotalMilliseconds,block=main;
            var segment=new Clock();
            while(!View.Ready)
            {
                Check(total.Elapsed.TotalSeconds<90,"timing publish");
                await Task.Delay(1);
                segment.Restart();
                View.Frame();
                double duration=segment.Elapsed.TotalMilliseconds;
                main+=duration;
                block=Math.Max(block,duration);
            }
            double elapsed=total.Elapsed.TotalMilliseconds;
            int tiles=View.Surface.LastTiles;
            Check(tiles<24 && View.Surface.Published==section,"local selection");
            long mesh=View.Surface.Tiles.Values.Sum(t=>UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t.sharedMesh));
            Debug.Log(FormattableString.Invariant($"G4 TIMING {section} tiles={tiles} block={block:F3} main={main:F3} elapsed={elapsed:F3} snapshot={2*9*Count} mesh={mesh}"));
        }
    }

    static async Task Variants()
    {
        var snapshots=new List<string>();
        foreach(int fps in new[]{30,60})
        {
            View.Restart();
            View.Place(WorkKind.TowerUpgrade);
            Earth(Brush.Graben,Cell(12,8),4);
            View.Toggle();
            for(long frame=1;!Game.Mission.Finished;frame++)
            {
                Check(frame<fps*120,"frame bound");
                long before=Game.Step;
                View.Advance(TimeSpan.FromTicks(frame*TimeSpan.TicksPerSecond/fps-(frame-1)*TimeSpan.TicksPerSecond/fps));
                if(Game.Step==before) continue;
                if(Game.Construction.TowerDamaged && !Game.Construction.Capture().Sections.Any(s=>s.Order.Kind==WorkKind.Repair))
                    View.Place(WorkKind.Repair);
                var state=JsonUtility.ToJson(Game.Capture())+$"/{S.Revision}/{S.Soil}/{S.Fill}/{S.HeldSoil}/{Game.Construction.TowerDamaged}/{Game.Construction.RepairWood}";
                if(fps==30) snapshots.Add(state);
                else Check(snapshots[(int)Game.Step-1]==state,"FPS mismatch "+Game.Step);
            }
            Check(Game.Step==snapshots.Count && S.Soil==108,"FPS end");
            Debug.Log($"G4 {fps} fps snapshots={Game.Step} health={Game.Mission.Cauldron}");
        }
        View.Restart();
        View.Toggle();
        await Settle("fresh");
        View.Choose(Brush.Erdwall,1);
        View.Preview(Cell(13,7));
        View.Place(WorkKind.Terrain);
        Check(S.Order==0 && S.Soil==0 && S.HeldSoil==0 && S.Revision==0,"no speculative credit");
        View.Preview(Gap);
        Check(View.Bill==null,"protected gap");
        Earth(Brush.Tausch,Cell(13,7));
        Until(()=>S.Order==0);
        Check(S.Fill==27 && S.Soil==9,"exchange");
        Earth(Brush.Rampe,Cell(14,7));
        Until(()=>S.Order==0);
        await Settle("ramp");
        Capture("ramp");
        Earth(Brush.Planieren,Cell(14,7));
        Until(()=>S.Order==0);
        await Settle("level");
        Capture("level");
        Earth(Brush.Graben,Cell(14,7));
        Until(()=>S.Order==0);
        Earth(Brush.Glätten,Cell(14,7));
        Until(()=>S.Order==0);
        await Settle("tools");
        Capture("tools");
    }
}
#endif
