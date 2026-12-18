#if UNITY_EDITOR
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // Run in a separate editor with -executeMethod Grimbel.Map.GestureCheck.Run.
    public static class GestureCheck
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("GestureCheck: "+reason);
        }

        static string Trace(MissionView view,WorkKind job,bool reduced)
        {
            view.Restart();
            view.Hud.Reduced=reduced;
            view.Hud.Speech=false;
            var director=view.Models.Gestures;
            director.Select=_=>true;
            view.Place(job,job==WorkKind.Wall ? Gap : Tower);
            view.Begin();
            long finish=0;
            using var sha=SHA256.Create();
            int wipes=0,looks=0;
            while (!view.Game.Mission.Finished)
            {
                view.Advance(SimulationTime.StepDuration);
                var game=view.Game;
                if (director.Active==Gesture.Wipe) wipes++;
                if (director.Active==Gesture.Measure) looks++;
                if (view.Board.Sections[0].State==WorkState.Done && finish==0) finish=game.Step;
                var text=new StringBuilder(JsonUtility.ToJson(game.Capture()));
                foreach (var kind in new[]{AttackerKind.Walker,AttackerKind.Climber})
                {
                    int hops=0;
                    for (int c=Entrance;c!=Goal;c=game.Mission.NextCell(c,kind))
                    {
                        Require(c>=0 && ++hops<Count,"blocked route");
                        text.Append('/').Append(c);
                    }
                }
                var bytes=Encoding.UTF8.GetBytes(text.ToString());
                sha.TransformBlock(bytes,0,bytes.Length,null,0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(),0,0);
            string hash=BitConverter.ToString(sha.Hash).Replace("-","");
            bool wall=job==WorkKind.Wall;
            Debug.Log($"GestureCheck {job} reduced={reduced} built={finish} end={view.Game.Step} health={view.Game.Mission.Cauldron} wipe={wipes} look={looks} sha256={hash}");
            Require(finish==(wall ? 326 : 336) && view.Game.Step==(wall ? 682 : 616) &&
                view.Game.Mission.Cauldron==(wall ? 2 : 3),"#817");
            Require(wipes==(reduced ? 0 : 7) && looks==(!reduced && wall ? 5 : 0),"gesture windows");
            return hash;
        }

        public static void Run()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            var land=Camera.main.GetComponent<GapView>();
            land.Open();
            land.StartMission();
            var view=land.Mission;
            var d=view.Models.Gestures;
            void Tick(int n) => view.Advance(TimeSpan.FromMilliseconds(n*100));
            foreach (var job in new[]{WorkKind.Wall,WorkKind.TowerUpgrade})
                Require(Trace(view,job,false)==Trace(view,job,true),"state or path drift");
            view.Hud.Reduced=false;

            void Start(Gesture wanted)
            {
                view.Restart();
                d.Select=g=>g==wanted;
                view.Place(wanted==Gesture.Doze ? WorkKind.Trench : WorkKind.Wall,Gap);
                view.Begin();
                for (int i=0;i<650 && d.Owner==null;i++) Tick(1);
                Require(d.Active==wanted,"missing "+wanted);
            }
            foreach (var g in new[]{Gesture.Wipe,Gesture.Doze,Gesture.Measure})
            foreach (float phase in new[]{.1f,.35f,.57f,.78f,.94f})
            {
                Start(g);
                view.Advance(TimeSpan.FromMilliseconds((g==Gesture.Doze ? 2400 : g==Gesture.Wipe ? 700 : 500)*phase));
                var actor=d.Owner.Actor;
                var bones=actor.GetComponentInChildren<SkinnedMeshRenderer>().bones;
                var hand=bones.Single(b=>b.name==(g==Gesture.Wipe ? "mixamorig:LeftHand" : "mixamorig:RightHand"));
                var foot=bones.Single(b=>b.name=="mixamorig:LeftFoot");
                var ankle=foot.position;
                var grip=hand.position;
                view.Game.Paused=true;
                Tick(50);
                Require(d.Active==g && grip==hand.position,"pause");
                view.Begin();
                Require(view.Place(WorkKind.Trench,Gap-1),"replacement");
                Require(d.Owner==null && (!actor.shovel || !actor.shovel.activeSelf) &&
                    Vector3.Distance(ankle,foot.position)<.001f,"late abort or foot drift "+g);
                Tick(1);
                view.Change(WorkAction.Cancel);
                Tick(1);
                Require(d.Owner==null,"replayed gesture");
            }

            Start(Gesture.Doze);
            var worker=d.Owner;
            view.Models.Reset();
            view.Models.Pose(view.Board,view.Game,land.Map,-1);
            Tick(70);
            Require(d.Owner==null && !worker.Actor.shovel.activeSelf,"load");
            view.Restart();
            int attempts=0;
            d.Select=g=>{ if (g==Gesture.Doze) attempts++; return false; };
            view.Place(WorkKind.Trench,Gap);
            view.Begin();
            while (view.Board.Sections[0].State!=WorkState.Done) Tick(1);
            Tick(59);
            Require(attempts==0,"early");
            Tick(1);
            Require(attempts==1,"six seconds");
            Tick(200);
            Require(attempts==1,"repeated attempt");

            view.Restart();
            view.Place(WorkKind.Trench,Gap,Gap-1);
            view.Begin();
            d.Select=_=>true;
            while (view.Board.Sections[0].State!=WorkState.Done) Tick(1);
            Require(d.Owner==null,"queued follow-up");
            view.Restart();
            view.Place(WorkKind.Wall,Gap);
            view.Begin();
            Tick(325);
            view.Frame();
            var cam=Camera.main;
            float scale=Mathf.Min(cam.pixelWidth/1220f,cam.pixelHeight/720f);
            view.HandleHud(new Vector3(cam.pixelWidth*.5f-370*scale,70*scale),true);
            Require(view.Hud.Modal,"book");
            Tick(1);
            view.Hud.Dismiss();
            Tick(1);
            Require(d.Owner==null,"book replay");
            view.Restart();
            view.Place(WorkKind.Wall,Gap);
            view.Begin();
            Tick(325);
            view.Hud.Builder.Offer(BuilderEvent.Shortage);
            Tick(1);
            Require(d.Owner==null,"important reaction");

            Start(Gesture.Doze);
            Tick(10);
            view.Hud.Reduced=true;
            view.Frame();
            Require(d.Owner==null && !worker.Actor.shovel.activeSelf,"reduce during gesture");
            view.Hud.Reduced=false;
            Tick(1);
            Require(d.Owner==null,"replay after reduce");
            Start(Gesture.Measure);
            Tick(2);
            var climber=d.Owner;
            view.Models.Pose(view.Board,view.Game,land.Map,-1);
            Require(d.Owner==climber,"repeated step");
            Tick(3);
            Require(d.Owner==null && view.Game.Construction.IsWall(view.Game.Mission.Capture().Attackers[1].NextCell),
                "late first grip");

            d.Reset();
            d.Select=_=>true;
            d.Offer(Gesture.Wipe,worker,0,7);
            d.Offer(Gesture.Measure,climber,0,5);
            Require(d.Owner==worker,"overlap");
            d.Tick(179,false);
            d.Offer(Gesture.Doze,worker,179,24);
            Require(d.Owner==null,"board cooldown");
            d.Offer(Gesture.Doze,worker,180,24);
            Require(d.Active==Gesture.Doze,"board boundary");
            d.Tick(599,false);
            d.Offer(Gesture.Wipe,worker,599,7);
            Require(d.Owner==null,"motif cooldown");
            d.Offer(Gesture.Wipe,worker,600,7);
            Require(d.Active==Gesture.Wipe,"motif boundary");
            Debug.Log("GestureCheck passed: #817, 15 pauses and interrupts, load, idle, queue, book, reaction, cooldowns");
        }
    }
}
#endif
