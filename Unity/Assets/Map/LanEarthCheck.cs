#if GRIMBEL_PLAYTEST && GTD_G7
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    public sealed partial class MissionView
    {
        internal void CheckPause() => Primary();
        internal bool CheckLoad(LanArchive.Entry entry) => Coop.Load(entry,Adopt,false);
    }

    public sealed partial class LanCheck
    {
        IEnumerator CheckEarth(bool host,bool separate)
        {
            string tag=separate ? "separate" : "shared";
            string path=Path.Combine(folder,role+"-"+tag+".txt");
            if(host) room.Open();
            yield return Barrier(tag+"open");
            if(!host)
            {
                room.Search(Time.unscaledTimeAsDouble);
                room.Join("127.0.0.1",Time.unscaledTimeAsDouble);
            }
            yield return Until(()=>room.Page==LanPage.Lobby && room.GuestName!=null,"lobby");
            if(host && separate)
                Require(room.ConfirmTeams(room.Lineup.WithVillage(room.Lineup.Host,VillageMode.Separate),
                    room.Revision,Time.unscaledTimeAsDouble),"separate villages");
            yield return Until(()=>room.Lineup.Separate==separate,"village layout");
            if(!host) room.Toggle(room.Revision);
            yield return Until(()=>room.Ready,"ready");
            if(host) room.Start();
            yield return Until(()=>view.Coop?.Connected==true && view.Earth!=null,"terrain");
            Require(view.Earth.FreeFill==36 && view.LocalVillage==(!host && separate ? 1 : 0),"initial stocks");

            string Digest()
            {
                var game=view.Game;
                string Route(AttackerKind kind)
                {
                    var pathCells=new List<int>();
                    int cell=Entrance;
                    while(cell!=Goal && cell>=0 && pathCells.Count<Count)
                    {
                        cell=game.Mission.NextCell(cell,kind);
                        pathCells.Add(cell);
                    }
                    return string.Join(",",pathCells);
                }
                var bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(game.Capture())+view.Earth.Packet()+
                    "/"+Route(AttackerKind.Walker)+"/"+Route(AttackerKind.Climber));
                using var sha=SHA256.Create();
                return Convert.ToBase64String(sha.ComputeHash(bytes));
            }

            IEnumerator Compare(string label)
            {
                var earth=view.Earth;
                string line=$"{label} tick={view.Game.Step} volume={view.Game.Construction.Water.Volume} "+
                    $"soil={earth.FreeSoil(0)}/{earth.FreeSoil(1)} fill={earth.FreeFilling(0)}/{earth.FreeFilling(1)} "+
                    $"sections={view.Board.Sections.Length} sha256={Digest()}";
                File.AppendAllText(path,line+"\n");
                Debug.Log("G13 "+line);
                yield return Barrier(tag+label);
            }

            var tick=SimulationTime.StepDuration;
            // Deliver the same duration in different frame slices. The guest may
            // interpolate but must never advance its own simulation.
            void Step()
            {
                int frames=host==separate ? 3 : (view.Game.Step%5 is 1 or 3 ? 15 : 14);
                for(int f=0;f<frames;f++)
                    view.Advance(TimeSpan.FromTicks((f+1)*tick.Ticks/frames-f*tick.Ticks/frames));
            }

            IEnumerator RunTo(string stage,Func<bool> done)
            {
                long start=view.Game.Step;
                if(host)
                {
                    view.Begin();
                    while(!done() && view.Game.Step-start<250) Step();
                    Require(done(),stage+" deadline");
                    view.CheckPause();
                }
                yield return Until(()=>view.Game.Step>start && view.Game.Paused && done(),stage);
                yield return Compare(stage);
            }

            yield return Compare("initial");
            int fill=Cell(8,5), shore=Cell(15,8);
            int guestVillage=separate ? 1 : 0;
            if(!host) view.PlaceEarth(Brush.Füllung,fill);
            yield return Until(()=>view.Earth.FreeFilling(guestVillage)==18,"reserve");
            yield return Compare("reserved");
            if(!host) view.Change(WorkAction.Cancel);
            yield return Until(()=>view.Earth.FreeFilling(guestVillage)==36,"refund");
            yield return Compare("cancelled");
            if(!host) view.PlaceEarth(Brush.Füllung,fill);
            yield return Until(()=>view.Earth.FreeFilling(guestVillage)==18,"reserve again");
            yield return Compare("second");
            yield return RunTo("filled",()=>view.Board.Sections.Last().State==WorkState.Done);
            Require(view.Earth.FreeFilling(0)==(separate ? 36 : 18) && view.Earth.FreeFilling(guestVillage)==18,"fill debit");
            if(host) view.PlaceEarth(Brush.Graben,Cell(14,7),Cell(14,8),Cell(13,8));
            yield return Until(()=>view.Board.Sections.Length==5,"channel");
            yield return Compare("channel");
            yield return RunTo("dry",()=>view.Earth.FreeSoil(0)==81);
            Require(view.Game.Construction.Water.Volume==0,"premature water");
            // An older preview on a still vacant cell must not be silently repriced.
            if(!host) view.Coop.Submit(view.Game,new CoopRequest { Kind=WorkKind.Terrain, Action=WorkAction.Add,
                Tool="dig", Cells=new[]{shore}, TerrainRevision=view.Earth.Revision-1 });
            yield return Until(()=>view.Coop.Current.GuestResult=="coop.changed","old preview");
            Require(view.Board.Sections.Length==5,"obsolete preview booked");
            yield return Barrier(tag+"preview");

            // Same paused tick, both arrival orders. Preserve the request from before the collision.
            var request=new CoopRequest { Kind=WorkKind.Terrain, Action=WorkAction.Add, Epoch=view.Coop.Current.Epoch,
                Tool="dig", Cells=new[]{shore}, TerrainRevision=view.Earth.Revision };
            yield return Barrier(tag+"marked");
            if(host && separate) yield return Until(()=>view.Coop.Current.GuestResult=="coop.accepted","guest first");
            view.Coop.Submit(view.Game,request);
            yield return Until(()=>view.Coop.Current.GuestResult==(separate ? "coop.accepted" : "coop.occupied") &&
                view.Coop.Current.HostResult==(separate ? "coop.occupied" : "coop.accepted"),"collision");
            Require(view.Board.Sections.Count(s=>s.Order.Cell==shore)==1,"double shore");
            yield return Compare("shore");
            yield return Shot(tag+"-conflict");
            yield return Barrier(tag+"shot");
            yield return RunTo("working",()=>view.Board.Sections.Last().Progress>0);
            yield return Shot(tag+"-working");
            yield return Barrier(tag+"workShot");
            yield return RunTo("inflow",()=>view.Game.Construction.Water.Volume>0);
            Require(view.Earth.FreeSoil(0)==(separate ? 81 : 108) && view.Earth.FreeSoil(1)==(separate ? 27 : 0),"soil credited twice");
            string saved=Digest(), epoch=view.Coop.Current.Epoch;
            long time=view.Game.Step;
            if(host) Require(view.Coop.Store(SaveReason.Manual,"G13 "+tag),"archive");
            Step();
            Require(Digest()==saved,"pause advanced");
            yield return Barrier(tag+"saved");
            var reference=new List<string>();
            for(int run=0;run<2;run++)
            {
                if(run==1)
                {
                    if(host)
                    {
                        var entry=view.Coop.Archive.Choices(out _).Single(e=>e.Name=="G13 "+tag);
                        Require(view.CheckLoad(entry),"load");
                    }
                    yield return Until(()=>view.Coop.Current.Epoch!=epoch && view.Game.Step==time,"restore");
                    Require(Digest()==saved,"changed save");
                    yield return Compare("loaded");
                    if(!host) view.Coop.Disconnect();
                    yield return Until(()=>room.Page==LanPage.Lost,"loss");
                    yield return Barrier(tag+"lost");
                    if(!host) Hud.NetworkClick("retry");
                    yield return Until(()=>view.Coop.Connected && view.Game.Step==time,"rejoin");
                    Require(Digest()==saved,"changed rejoin");
                    yield return Compare("rejoined");
                }
                if(host) view.Begin();
                for(int i=1;i<=16;i++)
                {
                    if(host) Step();
                    yield return Until(()=>view.Game.Step==time+i,"flow");
                    if(!host) Step();
                    string digest=Digest();
                    if(run==0) reference.Add(digest);
                    else Require(digest==reference[i-1],"changed continuation "+i);
                    yield return Compare($"flow{run}-{i}");
                }
                yield return Shot(tag+"-flow"+run);
                yield return Barrier(tag+"flowShot"+run);
            }
            Debug.Log($"LanCheck passed {role} G13 {tag} {Application.buildGUID}");
            Application.Quit(0);
        }
    }
}
#endif
