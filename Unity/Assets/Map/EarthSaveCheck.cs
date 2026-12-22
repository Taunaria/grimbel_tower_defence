#if GRIMBEL_PLAYTEST && GTD_G7
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    public sealed partial class PlaytestCheck
    {
        IEnumerator CheckEarthSaves()
        {
            var step=SimulationTime.StepDuration;
            int shore=Cell(15,8), end=Cell(14,7), crest=Cell(14,6);
            view.LocalSaves.Apply(0,"G12",0);
            view.Restart();

            string State()
            {
                var game=view.Game;
                string PathOf(AttackerKind kind)
                {
                    var path=new List<int>();
                    int cell=Entrance;
                    while(cell!=Goal && cell>=0 && path.Count<Count)
                    {
                        cell=game.Mission.NextCell(cell,kind);
                        path.Add(cell);
                    }
                    return string.Join(",",path);
                }
                // Snapshot includes sparse bed, depth, flux, every section, worker and attacker.
                return JsonUtility.ToJson(game.Capture())+
                    $"/{view.Earth.Soil}/{view.Earth.Free}/{view.Earth.Fill}/{view.Earth.FreeFill}/"+
                    PathOf(AttackerKind.Walker)+"/"+PathOf(AttackerKind.Climber);
            }
            string initial=State();
            void Until(Func<bool> done)
            {
                for(int t=0;t<200 && !done();t++) view.Advance(step);
                Require(done(),"G12 setup "+view.Game.Step+" "+view.Earth.Error);
            }
            void Order(Brush brush,params int[] cells) =>
                Require(view.PlaceEarth(brush,cells),"G12 order "+brush);

            foreach(string stage in new[]{"before","filling","support","closed"})
            {
                view.Restart();
                Require(initial==State() && view.Earth.Reserved==0,"G12 restart "+stage);
                view.Begin();
                if(stage=="support")
                {
                    Order(Brush.Füllung,crest+Width);
                    Until(()=>view.Earth.Fill==18);
                    Order(Brush.Stützmauer,crest,crest-1);
                    Until(()=>view.Board.Sections.Last().Progress>0 && view.Board.Sections.Last().Order.Kind==WorkKind.Support);
                    Require(view.Board.Sections.Last().State!=WorkState.Done,"G12 support finished early");
                }
                else
                {
                    Order(Brush.Graben,end,Cell(14,8),Cell(13,8));
                    Until(()=>view.Earth.Soil==81);
                    Order(Brush.Graben,shore);
                    Until(()=>view.Board.Sections.Last().Order.Cell==shore && view.Board.Sections.Last().Progress>=25);
                    if(stage!="before")
                    {
                        Until(()=>view.Game.Construction.Water.Volume>0);
                        view.Advance(step*12);
                        if(stage=="closed")
                        {
                            view.Advance(step*198);
                            Order(Brush.Erdwall,shore);
                            Until(()=>view.Earth.Soil==90);
                            Require(view.Game.Construction.Water.Volume>0,"G12 no trapped water");
                        }
                    }
                }
                view.Game.Paused=true;
                var before=State();
                long tick=view.Game.Step;
                bool success=false;
                view.SaveSolo(ok=>success=ok);
                yield return rendered;
                yield return rendered;
                Require(success && before==State(),"G12 save "+stage);
                var entry=view.LocalSaves.List().First();
                var states=new List<string>();
                for(int run=0;run<2;run++)
                {
                    if(run==1)
                    {
                        view.LoadSolo(entry);
                        Require(before==State(),"G12 restored "+stage);
                    }
                    view.Begin();
                    int frames=run==0 ? 3 : 6;
                    int count=0;
                    while(!view.Game.Mission.Finished && count<1500)
                    {
                        if(count==4) Order(Brush.Abtragen,Cell(8,5));
                        for(int f=0;f<frames;f++)
                            view.Advance(TimeSpan.FromTicks((f+1)*step.Ticks/frames-f*step.Ticks/frames));
                        if(count==0 && stage=="before")
                            Require(view.Game.Construction.Water.Inflow>0,"G12 not immediately before breakthrough");
                        string actual=State();
                        if(run==0) states.Add(actual);
                        else Require(count<states.Count && states[count]==actual,$"G12 {stage} divergence at {view.Game.Step}");
                        count++;
                    }
                    Require(view.Game.Mission.Finished && view.Game.Mission.Wave==2 && count==states.Count,"G12 waves");
                }
                Debug.Log($"G12 {stage} saved={tick} compared={states.Count} end={view.Game.Step} cauldron={view.Game.Mission.Cauldron}");
            }

            view.Restart();
            Require(initial==State(),"G12 restart after dam");
            Order(Brush.Füllung,crest);
            view.Change(WorkAction.Prioritize);
            var pending=view.Game.Capture();
            var data=view.Earth.CaptureGround(0,0);
            var held=view.LocalSaves.Save(Guid.NewGuid().ToString("N"),pending,new byte[]{1},data);
            for(int i=0;i<2;i++)
            {
                view.LoadSolo(held);
                Require(view.Earth.FreeFill==18,"G12 lost pending reservation");
                view.Change(WorkAction.Cancel);
                view.Change(WorkAction.Cancel);
                view.Begin();
                view.Advance(step);
                Require(view.Earth.FreeFill==36 && view.Board.Sections.Single().State==WorkState.Cancelled,"G12 refund");
            }
            var live=view.Game;
            var unchanged=State();
            var incompatible=(byte[])data.Clone();
            incompatible[1]^=1;
            foreach(var bad in new[]{incompatible,data.Take(data.Length-1).ToArray()})
            {
                var broken=view.LocalSaves.Save(Guid.NewGuid().ToString("N"),pending,new byte[]{1},bad);
                try { view.LoadSolo(broken); throw new InvalidOperationException("Accepted bad terrain"); }
                catch(InvalidDataException) { }
                Require(view.Game==live && State()==unchanged,"G12 replaced running mission");
            }
            view.Restart();
            Require(initial==State(),"G12 final reset");
            Debug.Log("G12 PASS · 30/60 fps, two waves, pending reservation, repeated cancel, invalid records, restart");
        }
    }
}
#endif
