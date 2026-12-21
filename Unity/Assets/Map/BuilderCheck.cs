#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.Security.Cryptography;
using System.Text;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    public sealed partial class PlaytestCheck
    {
        static void CheckPriority()
        {
            var b=new BuilderReactions();
            void Frame(double t,MissionPhase phase=MissionPhase.Planning,bool ice=false,bool thaw=false) =>
                b.Frame(t,phase,ice,thaw,false,true);
            Frame(0);
            b.Offer(BuilderEvent.Build);
            Frame(1);
            string first=b.Line;
            Frame(3);
            Require(b.Pose==0 && first!=null && b.Line==first,"2 second pose");
            Frame(5);
            Require(b.Line==null,"4 second speech");
            b.Offer(BuilderEvent.Build);
            Frame(20.99);
            Require(b.Line==null,"cooldown");
            b.Offer(BuilderEvent.Build);
            Frame(23);
            Require(b.Line!=null && b.Line!=first,"alternate");
            b.Offer(BuilderEvent.Shortage);
            b.Offer(BuilderEvent.Build);
            Frame(24);
            Require(b.Pose==3 && b.Line==null,"shortage before build");
            Frame(25,MissionPhase.Attack,true);
            Require(b.Pose==4,"attack before frost");
            Frame(26,MissionPhase.Victory,true,true);
            Require(b.Pose==6 && b.Line!=null,"final interrupts warning");
            Frame(90,MissionPhase.Victory);
            Require(b.Pose==0 && b.Line==null,"single result and no sleep");
            b.Reset(91);
            Frame(92,MissionPhase.Attack,true,true);
            Frame(160,MissionPhase.Attack,true,true);
            Require(b.Pose==0 && b.Line==null,"no catch-up");
        }

        string Trace(bool enabled,double time)
        {
            var hud=view.Hud;
            hud.TestTime=time;
            hud.Speech=enabled;
            hud.Reduced=!enabled;
            view.Restart();
            view.Place(WorkKind.Wall,Gap);
            view.Begin();
            using var sha=SHA256.Create();
            int ticks=0;
            while (!view.Game.Mission.Finished && ++ticks<=1200)
            {
                hud.TestTime=time+ticks*.1;
                view.Advance(SimulationTime.StepDuration);
                view.Frame();
                var bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(view.Game.Capture()));
                sha.TransformBlock(bytes,0,bytes.Length,null,0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(),0,0);
            Require(view.Game.Mission.Phase==MissionPhase.Victory,"reaction trace");
            string digest=BitConverter.ToString(sha.Hash).Replace("-","");
            Debug.Log($"Builder enabled={enabled} steps={ticks} sha256={digest}");
            return digest;
        }

        IEnumerator CheckBuilder(string initial)
        {
            CheckPriority();
            var hud=view.Hud;
            var builder=hud.Builder;
            var original=(hud.Speech,hud.Reduced);
            Require(Trace(true,100)==Trace(false,200),"builder altered simulation");
            hud.TestTime=300;
            hud.Speech=true;
            hud.Reduced=false;
            view.Restart();
            yield return rendered;
            Capture("Builder-0");
            hud.TestTime=306.06;
            yield return rendered;
            Capture("Builder-1");
            hud.TestTime=360.1;
            yield return rendered;
            Require(builder.Pose==8,"quiet planning sleep");
            Capture("Builder-8");
            Click(810,41);
            yield return rendered;
            Require(builder.Pose==2 && hud.ShowingSpeech && view.Game.Capture().Pending.Length==1,"first click wakes and orders once");
            Capture("Builder-2");
            var map=GetComponent<GapView>().Map;
            for (int i=0;i<Count;i++)
            {
                var point=Camera.main.WorldToScreenPoint(MissionModels.Point(i,map));
                Require(!view.HandleHud(point,false),"obscured cell "+i);
            }
            hud.Keys.Focus(Tower);
            Click(256,65);
            yield return rendered;
            Require(hud.Modal && builder.Line==null && view.HandleHud(Vector3.zero,true),"book over speech");
            hud.ReadOverlay(k=>k==KeyCode.Escape);
            yield return rendered;
            Require(!hud.Modal && hud.Keys.Cell==Tower && builder.Line==null,"book focus");
            float height=Screen.height/Mathf.Min(Screen.width/1220f,Screen.height/720f);
            Click(1180,height-30);
            hud.TestTime=450;
            yield return rendered;
            Require(hud.Modal && builder.Pose==0,"menu sleep");
            hud.ClickMenu("option6");
            yield return rendered;
            Require(!hud.Speech && !hud.Reduced && !hud.Modal,"independent speech setting");
            hud.Speech=true;
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(45));
            yield return rendered;
            Require(builder.Pose==4 && hud.ShowingSpeech,"attack");
            Capture("Builder-4");
            view.Advance(TimeSpan.FromSeconds(50));
            yield return rendered;
            Require(builder.Pose==6 && hud.ShowingSpeech,"victory");
            Capture("Builder-6");
            view.Restart();
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(90));
            yield return rendered;
            Require(builder.Pose==7 && hud.ShowingSpeech,"defeat");
            Capture("Builder-7");
            (hud.Speech,hud.Reduced)=original;
            hud.TestTime=null;
            view.Restart();
            yield return rendered;
            Require(initial==JsonUtility.ToJson(view.Game.Capture()),"reaction check reset");
            Debug.Log("Builder checks passed");
        }
    }
}
#endif
