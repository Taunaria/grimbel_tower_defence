#if GTD_V5
using System;
using System.Collections.Generic;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        public void Building()
        {
            images=texts=0;
            buttons.Clear();
            Box(0,0,width,52,Ink);
            Label(24,12,410,"Gelände wird aktualisiert …",18,Mint,true);
            Trim();
        }

        public void GroundPanel(GroundView view,ConstructionSnapshot board,LastGap map,MissionModels models)
        {
            images=texts=0;
            buttons.Clear();
            float left=width-Side,x=left+20;
            var session=view.Session;
            var game=view.Game;
            var live=game.Construction;
            var m=game.Mission;
            string phase=m.Phase switch {
                MissionPhase.Planning=>"Planung",MissionPhase.Building=>"Aufbau",MissionPhase.Attack=>"Angriff",
                MissionPhase.Recovery=>"Atempause",MissionPhase.Victory=>"Sieg",_=>"Niederlage" };
            long remaining=(m.Phase==MissionPhase.Recovery ? m.Rules.RecoverySeconds : m.Rules.BuildSeconds)*10L
                -(game.Step-m.PhaseStart);
            string timer=m.Phase==MissionPhase.Attack || m.Finished ? $"{game.Step*.1:0.0} s" :
                $"{remaining*.1:0.0} s bis Angriff";
            Box(0,0,width,66,Ink);
            Box(left,0,Side,height,Ink);
            Box(left,0,2,height,Slate);
            Label(22,2,215,"Die letzte Lücke",23,Paper,true);
            Label(245,5,110,$"WELLE  {m.Wave}/2",16,Soft,true);
            Label(370,5,132,$"KESSEL  {m.Cauldron}/3",16,m.Cauldron<=1 ? Coral : Mint,true);
            Label(510,5,168,live.TowerDamaged ? "TURM BESCHÄDIGT" : "TURM INTAKT",16,live.TowerDamaged ? Coral : Mint,true);
            if(session.Suggestion() is { } next)
                Button(22,33,236,28,$"Gelände {session.LastId+1}/4   ·   {next.brush} zeigen",view.Suggest);
            else Label(22,35,236,live.TowerDamaged ? "Jetzt Turm reparieren" :
                live.RepairWood==0 ? "Turm repariert" : "Gelände   ·   Freies Spiel",15,Paper,true);
            string Path(LastGapMission route)
            {
                int cell=Entrance, steps=0;
                while(cell!=Goal && cell>=0 && steps<Count)
                {
                    cell=route.NextCell(cell,AttackerKind.Walker);
                    steps++;
                }
                return cell!=Goal ? "gesperrt" : $"{steps} Felder";
            }
            string change=view.Bill==null ? "" : $"   ·   Vorschau {Path(view.Bill.Route)}";
            Label(275,35,415,$"Fußweg {Path(m)}{change}",15,Mint,true);
            Button(left-205,16,94,34,"Sichern F5",()=>view.SaveFile(true));
            Button(left-104,16,90,34,"Laden F9",()=>view.SaveFile(false));
            Label(x,12,270,phase+(game.Paused ? "  ·  Pause" : ""),23,Gold,true);
            Label(x,44,265,timer,16,Paper);
            Label(x,83,270,$"Frei   {session.Soil} Erde   /   {session.Fill} Füllung",16,Mint,true);
            Label(x,107,270,$"Reserviert   {session.HeldSoil} Erde   /   {session.HeldFill} Füllung",14,Soft);
            Label(x,129,270,$"Bau   {board.Free.Stone} Stein   /   {board.Free.Wood} Holz",14,Soft);
            if(!m.Finished)
            {
                Button(x,163,131,32,"Mauer",()=>view.Place(WorkKind.Wall));
                Button(x+139,163,133,32,"Balliste",()=>view.Place(WorkKind.TowerUpgrade));
                Label(x,199,270,"Je 6 Stein + 2 Holz   ·   60 s",14,Soft);
                if(live.TowerDamaged)
                    Button(x,226,272,34,"Reparieren   ·   1 Holz   ·   1,6 s",()=>view.Place(WorkKind.Repair),true);
                else Label(x,229,270,$"Reparaturreserve   {live.RepairWood} Holz",15,Paper);
                for(int i=0;i<7;i++)
                {
                    Brush brush=(Brush)i;
                    Button(x+i%2*139,263+i/2*30,132,27,brush.ToString(),()=>view.Choose(brush,view.Length),brush==view.Tool);
                }
                Label(x+139,354,133,"Ebene auf Stufe 33",14,Soft);
                Button(x,387,34,30,"−",()=>view.Choose(view.Tool,Math.Max(1,view.Length-1)));
                Label(x+36,391,200,view.Length==1 ? "1 Feld" : $"{view.Length} Felder nach Osten",15,Paper,true,true);
                Button(x+238,387,34,30,"+",()=>view.Choose(view.Tool,Math.Min(4,view.Length+1)));
                Label(x,420,272,session.Error ?? view.Notice,14,Gold);
                if(view.Bill!=null)
                    Button(x,448,272,34,$"Bauen  ·  {view.Bill.Soil} Erde + {view.Bill.Fill} Füllung",()=>view.Place(WorkKind.Terrain),true);
                else Label(x,451,272,view.Hover>=0 ? $"Feld {view.Hover%Width} / {view.Hover/Width}   ·   Höhe {map.Height(view.Hover)*.25f:0.00} m" :
                    "Zeitangaben für einen Goblin",14,Soft);
                var pending=view.Snapshot.Pending.Where(c=>c.Work.Action==WorkAction.Add)
                    .Select(c=>new WorkSection { Order=c.Work });
                var jobs=board.Sections.Concat(pending).Where(s=>s.State!=WorkState.Cancelled).GroupBy(s=>s.Order.OrderId).ToArray();
                if(jobs.Length>0)
                {
                    int idx=Array.FindIndex(jobs,j=>j.Key==view.Selected);
                    if(idx<0) idx=jobs.Length-1;
                    var job=jobs[idx];
                    view.Selected=job.Key;
                    var active=job.FirstOrDefault(s=>s.State!=WorkState.Done) ?? job.First();
                    int pct=(int)(100L*job.Sum(s=>s.Progress)/job.Sum(s=>s.Order.WorkSteps));
                    Button(x,502,36,32,"<",()=>view.Selected=jobs[(idx+jobs.Length-1)%jobs.Length].Key);
                    Button(x+236,502,36,32,">",()=>view.Selected=jobs[(idx+1)%jobs.Length].Key);
                    Label(x+38,505,196,$"{idx+1}/{jobs.Length}   {session.Name(active.Order)}",16,Paper,true,true);
                    Box(x,546,272,6,Slate);
                    Box(x,546,2.72f*pct,6,Mint);
                    Label(x,557,272,$"{State(active.State)}   ·   {pct} %",16,Mint,true);
                    if(active.State!=WorkState.Done)
                    {
                        bool pause=active.State==WorkState.Paused;
                        Button(x,595,92,34,"Vorrang",()=>view.Change(WorkAction.Prioritize));
                        Button(x+98,595,79,34,pause ? "Weiter" : "Pause",()=>view.Change(pause ? WorkAction.Resume : WorkAction.Pause));
                        Button(x+183,595,89,34,"Abbruch",()=>view.Change(WorkAction.Cancel));
                    }
                }
                else Label(x,513,270,"Noch keine Aufträge",16,Soft);
            }
            else
            {
                Label(x,195,270,"ABGESCHLOSSEN",14,Mint,true);
                int y=230;
                foreach(var group in board.Sections.Where(s=>s.State==WorkState.Done).GroupBy(s=>session.Name(s.Order)))
                {
                    Label(x,y,270,$"{group.Key}   ×   {group.Count()}",17,Paper);
                    y+=30;
                }
            }
            Button(x,height-73,272,50,m.Finished ? "Neu starten   R" : game.Paused ?
                "Start   ·   Leertaste" : "Pause   ·   Leertaste",view.Toggle,true);
            Box(0,height-52,left,52,Ink);
            Label(18,height-38,230,"Q/E Drehen   ·   G Raster",15,Soft);
            Label(240,height-38,115,"Fußgänger",15,Mint,true);
            Label(365,height-38,115,"Kletterer",15,Gold,true);
            Label(510,height-38,365,view.Bill==null ? "R Neustart   ·   F4 Vergleich neu starten" :
                "Weiß   ·   geplanter Fußweg",15,Paper);
            var marked=view.Bill==null ? new List<int>() : Enumerable.Range(view.CellSelected,view.Length).ToList();
            Markers(game,map,WorkKind.Trench,marked,view.CellSelected,(_,i)=>GroundSession.Editable(i),models,view.Bill?.Route);
            if(live.TowerDamaged)
            {
                var point=Project(MissionModels.Point(Tower)+Vector3.up*4.6f);
                if(point.x<55 || point.x>left-55 || point.y<82 || point.y>height-70) return;
                Box(point.x-53,point.y-14,106,28,Ink);
                Label(point.x-53,point.y-12,106,"Schaden",15,Coral,true,true);
            }
        }
    }
}
#endif
