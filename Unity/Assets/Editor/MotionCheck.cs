using System;
using System.Linq;
using Grimbel.Map;
using Grimbel.Simulation;
using UnityEngine;
using Object=UnityEngine.Object;
using static Grimbel.Simulation.LastGap;

// Exercises the real prefabs and terrain without adding a clock or events to the game.
public static class MotionCheck
{
    static void Require(bool ok,string reason)
    {
        if (!ok) throw new InvalidOperationException("MotionCheck: "+reason);
    }

    static Transform Bone(GrimbelActor actor,string name) =>
        actor.GetComponentInChildren<SkinnedMeshRenderer>().bones.Single(b=>b.name=="mixamorig:"+name);

    static GrimbelActor[] Actors() => Object.FindObjectsByType<GrimbelActor>(FindObjectsSortMode.None);

    public static void Run()
    {
        ProjectCheck.Run();
        var land=Camera.main.GetComponent<GapView>();
        land.Open();
        land.StartMission();
        var view=land.Mission;
        var scenery=GameObject.Find("Fichten und Tümpel").GetComponent<Renderer>().sharedMaterial;
        var bubble=GameObject.Find("Die letzte Lücke").transform.Find("Cauldron/Kesselblase");
        var trees=Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(r=>r.transform.parent && r.transform.parent.name=="Tree").ToArray();
        float Bend(Renderer tree)
        {
            var block=new MaterialPropertyBlock();
            tree.GetPropertyBlock(block);
            return block.GetFloat("_Bend");
        }
        Require(trees.Length==2 && !bubble.gameObject.activeSelf,"village start");
        var root=trees[0].transform.position;
        var initial=Bend(trees[0]);
        view.Begin();
        view.Advance(TimeSpan.FromMilliseconds(1525));
        view.Frame();
        float wind=Bend(trees[0]);
        Require(bubble.gameObject.activeSelf && wind!=initial && wind!=Bend(trees[1]) &&
            trees[0].transform.position==root,"village motion");
        view.Game.Paused=true;
        var bead=bubble.position;
        view.Advance(TimeSpan.FromSeconds(2));
        view.Frame();
        Require(bubble.position==bead && bubble.gameObject.activeSelf && wind==Bend(trees[0]) &&
            Mathf.Approximately(scenery.GetFloat("_VillageTime"),1.525f),"village pause");
        view.Restart();
        Require(!bubble.gameObject.activeSelf && Bend(trees[0])==initial &&
            scenery.GetFloat("_VillageTime")==0,"village reset");
        var workers=Actors().Where(a=>a.hammer).ToArray();
        Require(workers.Length==2,"crew");
        var a=workers[0];
        var hand=Bone(a,"RightHand");
        var ankle=Bone(a,"LeftFoot");

        var anchor=a.transform.parent;
        void Tick(int ticks) => view.Advance(TimeSpan.FromMilliseconds(100*ticks));
        view.Place(WorkKind.Wall,Gap);
        view.Begin();
        Tick(1);
        // The two workers have different phases. Check each ankle throughout its
        // predicted stance on the straight, level route out of the workshop.
        var feet=workers.SelectMany(w=>new[]{Bone(w,"LeftFoot"),Bone(w,"RightFoot")}).ToArray();
        var planted=new int[feet.Length];
        var previous=new Vector3[feet.Length];
        float slip=0;
        var home=MissionModels.Point(Construction.Home);
        for (int i=0;i<80;i++)
        {
            for (int j=0;j<feet.Length;j++) previous[j]=feet[j].position;
            view.Advance(TimeSpan.FromMilliseconds(10));
            for (int j=0;j<feet.Length;j++)
            {
                var body=workers[j/2].transform;
                float phase=Mathf.Repeat(home.z-body.position.z+(body.position.x<home.x ? .37f : 0)+(j%2)*.5f,1);
                if (phase<.03f || phase>.27f) continue;
                planted[j]++;
                slip=Mathf.Max(slip,Vector3.Distance(previous[j],feet[j].position));
            }
        }
        Debug.Log($"MotionCheck stance {string.Join(",",planted)} max {slip:F6} m/10ms");
        Require(planted.All(n=>n>=8) && slip<.002f,"planted foot");

        var position=anchor.position;
        var start=a.transform.position;
        var state=JsonUtility.ToJson(view.Game.Capture());
        view.Advance(TimeSpan.FromMilliseconds(80));
        Require(anchor.position==position && Vector3.Distance(start,a.transform.position)>.05f &&
            JsonUtility.ToJson(view.Game.Capture())==state,"interpolation changed confirmed state");
        Require(Vector3.Dot(Bone(a,"LeftToeBase").position-ankle.position,
            (a.transform.position-start).normalized)>.02f,"backwards");
        view.Game.Paused=true;
        var frozen=hand.position;
        Tick(30);
        Require(hand.position==frozen && view.Game.Step==9,"pause");
        view.Begin();
        view.Advance(TimeSpan.FromMilliseconds(20));
        Tick(25);
        Require(view.Game.Step==35 && workers.All(w=>w.hammer.activeSelf),"hammer");
        float Height(GrimbelActor w) => w.hammer.transform.TransformPoint(Vector3.up*.36f).y-w.transform.position.y;
        float[] heights=workers.Select(Height).OrderBy(h=>h).ToArray();
        Debug.Log($"MotionCheck hammer heights {heights[0]:F3}/{heights[1]:F3}");
        Require(heights[0]<.26f && heights[1]-heights[0]>.25f,"staggered contacts");
        var hammer=workers.OrderBy(Height).First();
        var point=hammer.hammer.transform.TransformPoint(Vector3.up*.36f);
        Require(point.x<MissionModels.Point(Gap).x+.5f,"missed hammer contact");
        var saved=view.Game.Capture();
        var grip=hand.position;
        view.Models.Reset();
        var copy=GameSimulation.Restore(saved,view.Game.RuleVersion);
        view.Models.Pose(copy.Construction.Capture(),copy,land.Map,-1);
        view.Models.Render(0);
        Require(Vector3.Distance(grip,hand.position)<.001f,"load lost work cycle");
        view.Change(WorkAction.Cancel);
        Tick(1);
        Require(workers.All(w=>!w.hammer.activeSelf),"cancel");
        view.Place(WorkKind.Trench,Gap);
        Tick(2);
        Require(workers.All(w=>w.shovel.activeSelf),"replacement");
        Tick(1);
        float depth=workers.Min(w=>w.shovel.transform.TransformPoint(Vector3.up*.64f).y-w.transform.position.y);
        Debug.Log($"MotionCheck dig contact {depth:F3}");
        Require(depth<0 && depth>-.24f,"shovel contact");
        view.Restart();
        view.Place(WorkKind.Wall,Gap);
        view.Begin();
        Tick(326);
        var arm=Bone(a,"RightArm");
        var idle=arm.localRotation;
        Tick(3);
        Require(Quaternion.Angle(idle,arm.localRotation)>40,"completion");
        Tick(10);
        Require(Quaternion.Angle(idle,arm.localRotation)<12,"repeating celebration");
        Tick(111);
        bool hit=false,over=false,down=false;
        while (!view.Game.Mission.Finished)
        {
            Tick(1);
            if (!hit && view.Models.ShotTarget>=0)
            {
                var target=Actors().Single(w=>w.name=="Walker");
                var spine=Bone(target,"Spine");
                var before=spine.localRotation;
                view.Models.Render(.8f);
                Require(Quaternion.Angle(before,spine.localRotation)>10 &&
                    view.Models.Target==target.transform.position,"recoil or shot target");
                hit=true;
            }
            if (view.Game.Mission.Wave!=2) continue;
            var unit=view.Game.Mission.Capture().Attackers[1];
            if (unit.Cell!=Gap && unit.Cell!=Gap+1) continue;
            var climber=Actors().Single(w=>w.name=="Climber");
            view.Models.Render(1);
            float rise=climber.transform.position.y-climber.transform.parent.position.y;
            if (unit.Cell==Gap && unit.NextCell<0) over=rise>.7f;
            if (unit.Cell==Gap+1) down=Mathf.Abs(rise)<.02f;
        }
        var attacker=Actors().Single(w=>w.name=="Climber").transform;
        Require(attacker.parent.position==MissionModels.Point(Goal) &&
            attacker.position.y-attacker.parent.position.y>.8f,"goal or visible strike");
        Require(hit && over && down && view.Game.Mission.Cauldron==2,"crossing, hit or damage");
        Debug.Log("MotionCheck passed: anchors, planted foot, pause, stagger, restore, cancel, replacement, completion, climb, hit");
    }
}
