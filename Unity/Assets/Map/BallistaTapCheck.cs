#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // -executeMethod Grimbel.Map.BallistaTapCheck.Run in a disposable editor scene.
    public static class BallistaTapCheck
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("BallistaTapCheck: "+reason);
        }

        // The real socket is on the roof. Bring only the display socket down to
        // the right hand of one of the two workers, leaving both anchors alone.
        internal static void Bench(Transform socket)
        {
            socket.rotation=Quaternion.LookRotation(Vector3.back);
            socket.position=MissionModels.Point(Tower)+new Vector3(-.56f,.96f,.62f)
                -socket.TransformVector(0,.46f,-.78f);
        }

        public static void Run()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            var land=Camera.main.GetComponent<GapView>();
            land.Open();
            land.StartMission();
            var view=land.Mission;
            var d=view.Models.Gestures;
            var bow=view.Models.Upgrade.transform;
            var socket=bow.parent;
            var effects=GameObject.Find("Bau und Treffer").GetComponent<MeshRenderer>();
            void Tick(int n=1) => view.Advance(TimeSpan.FromMilliseconds(100*n));
            int draws=0,firstShot=0;
            void Start(int delay=0,bool reduced=false)
            {
                view.Restart();
                view.Hud.Reduced=reduced;
                draws=0;
                d.Select=g=>{ if (g!=Gesture.Tap) return false; draws++; return true; };
                view.Begin();
                Tick(delay);
                Require(view.Place(WorkKind.TowerUpgrade,Tower),"build");
                Tick(336);
                Require(view.Game.Construction.TowerUpgraded,"finish");
            }

            string Trace(bool expected)
            {
                Start();
                var shots=new StringBuilder();
                int taps=0;
                while (!view.Game.Mission.Finished)
                {
                    if (d.Active==Gesture.Tap) taps++;
                    Tick();
                    if (view.Models.ShotTarget<0) continue;
                    var m=view.Game.Mission.Capture();
                    if (m.Cooldown!=m.Rules.ShotInterval) continue;
                    if (firstShot==0) firstShot=(int)view.Game.Step;
                    int target=view.Models.ShotTarget;
                    shots.Append($" {view.Game.Step}/{target}/{m.Attackers[target].Health}");
                }
                Debug.Log($"BallistaTapCheck draws={draws} taps={taps} step/target/health{shots}");
                Require(draws==(expected ? 1 : 0) && taps==(expected ? MissionActor.TapTicks : 0),"frequency");
                Require(firstShot>356 && view.Game.Step==616 && view.Game.Mission.Cauldron==3,"outcome");
                return shots.ToString();
            }

            string roof=Trace(false);
            Bench(socket);
            Require(Trace(true)==roof,"shot or damage drift");
            socket.RotateAround(bow.TransformPoint(0,.46f,-.78f),Vector3.up,90);
            Start();
            Require(draws==0,"wrong facing");
            Bench(socket);
            socket.position+=Vector3.back*.22f;
            Start();
            Require(draws==0,"too far");
            Bench(socket);
            Start(reduced:true);
            Require(draws==0,"reduced");
            Start();
            Require(d.Active==Gesture.Tap,"missing tap");
            var a=d.Owner.Actor;
            var feet=a.GetComponentInChildren<SkinnedMeshRenderer>().bones.Where(b=>b.name.EndsWith("Foot")).ToArray();
            Tick(4); // Existing construction burst has expired.
            var planted=feet.Select(b=>b.position).ToArray();
            int contacts=0;
            for (int i=4;i<20;i++)
            {
                var face=a.hammer.transform.TransformPoint(.1525f,.36f,0);
                float gap=Vector3.Distance(face,bow.TransformPoint(0,.46f,-.78f));
                if (gap<.002f) contacts++;
                if (i==9) Debug.Log($"BallistaTapCheck contact {gap:F6} m");
                Require((gap<.002f)==(i==9) && !effects.enabled && view.Models.ShotTarget<0,"contact or effect "+i);
                Require(feet.Length==2 && feet.Select((b,j)=>Vector3.Distance(b.position,planted[j])).Max()<.001f,"feet");
                Tick();
            }
            Require(contacts==1 && !a.hammer.activeSelf && d.Owner==null,"release");

            foreach (int phase in new[]{2,6,9,11,14,18})
            {
                Start();
                Tick(phase);
                var tool=d.Owner.Actor.hammer;
                var point=tool.transform.position;
                view.Game.Paused=true;
                Tick(30);
                Require(tool.activeSelf && point==tool.transform.position,"pause");
                view.Begin();
                Require(view.Place(WorkKind.Trench,Gap) && d.Owner==null && !tool.activeSelf,"order "+phase);
                Tick();
                Require(d.Owner==null,"replay");

                // Delay construction, never the shot. Compare the same real first hit.
                Start(firstShot-336-phase);
                Tick(phase-1);
                Require(d.Active==Gesture.Tap && tool.activeSelf,"before shot "+phase);
                Tick();
                Require(view.Game.Step==firstShot && view.Models.ShotTarget==0 && !tool.activeSelf &&
                    d.Owner==null && view.Game.Mission.Capture().Attackers[0].Health==2,"shot "+phase);
            }
            Start();
            Tick(8);
            view.Hud.Reduced=true;
            view.Frame();
            Require(d.Owner==null && !a.hammer.activeSelf,"reduce mid-tap");
            Start();
            Tick(8);
            view.Models.Reset();
            view.Models.Pose(view.Board,view.Game,land.Map,-1);
            Tick(25);
            Require(d.Owner==null && draws==1 && !a.hammer.activeSelf,"snapshot replay");
            Debug.Log("BallistaTapCheck passed: roof, bench, facing, reduced, contact, feet, 6 pauses/orders/shots, reset");
        }
    }
}
#endif
