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
            BeginFrame();
            shields.Add(new Rect(0,0,width,height));
            Sign(left+12,0,350,55);
            Label(left+36,12,310,"Gelände wird aktualisiert …",18,Mint,true);
            Trim();
        }

        public void GroundPanel(GroundView view,ConstructionSnapshot board,LastGap map,MissionModels models)
        {
            var game=view.Game;
            var session=view.Session;
            var bill=view.Bill;
            var live=game.Construction;
            Header(game,board,view.Grid,view.ToggleGrid,"Die letzte Lücke");
            keys.Refresh(game,board,"Solo");
            Button(left+8,63,143,35,"Klassisch",()=>Ask("Geländepartie verwerfen und wechseln?",
                ()=>camera.GetComponent<GapView>().GroundRequested=true));
            Button(left+160,63,113,35,"Sichern F5",()=>view.SaveFile(true));
            Button(left+282,63,105,35,"Laden F9",()=>view.SaveFile(false));
            Panel(left+397,62,467,39);
            Label(left+402,69,457,$"Erde {session.Soil}   ·   Füllung {session.Fill}   ·   Reserviert {session.HeldSoil} Erde / {session.HeldFill} Füllung",15,Soft,true,true);
            if (live.TowerDamaged)
                Button(left+874,63,333,35,"Turm reparieren   ·   1 Holz   ·   1,6 s",()=>view.Place(WorkKind.Repair),true);
            else if (session.Suggestion() is { } next)
                Button(left+874,63,333,35,$"Vorschlag   ·   {next.brush} zeigen",view.Suggest);
            else Label(left+874,68,333,$"Turm intakt   ·   {live.RepairWood} Reparaturholz",15,Paper,true,true);
            Bench();
            bool end=game.Mission.Finished;
            if (end) Outcome(game,board);
            else
            {
                for (int i=0;i<5;i++)
                {
                    int n=i+1;
                    Tile(i,n,new[]{"Graben","Mauer","Balliste","Erdwall","Rampe"}[i],view.Number==n,()=>view.Select(n));
                }
                float x=left+819;
                Panel(x,dock+8,180,108);
                if (view.Kind==WorkKind.Terrain)
                {
                    for (int i=3;i<7;i++)
                    {
                        Brush brush=(Brush)i;
                        Button(x+4+(i-3)%2*87,dock+12+(i-3)/2*33,84,31,brush.ToString(),
                            ()=>view.Choose(brush,view.Length),brush==view.Tool);
                    }
                    Button(x+4,dock+80,37,32,"−",()=>view.Choose(view.Tool,Math.Max(1,view.Length-1)));
                    Label(x+43,dock+84,94,$"{view.Length} × Ost",15,Paper,true,true);
                    Button(x+139,dock+80,37,32,"+",()=>view.Choose(view.Tool,Math.Min(4,view.Length+1)));
                }
                else Label(x+6,dock+44,168,"6 Stein + 2 Holz",17,Paper,true,true);
                Panel(left+202,dock-104,644,81);
                Label(left+215,dock-98,440,session.Error ?? view.Notice,16,Paper,true);
                Label(left+215,dock-65,440,view.Timing,15,Gold,true);
                if (view.CanBuild)
                    Button(left+659,dock-88,176,49,view.Kind==WorkKind.Terrain ? $"{view.Tool} bauen" : Title(view.Kind)+" bauen",
                        ()=>view.Place(view.Kind),true);
                var pending=view.Snapshot.Pending.Where(c=>c.Work.Action==WorkAction.Add)
                    .Select(c=>new WorkSection { Order=c.Work });
                var jobs=board.Sections.Concat(pending).Where(s=>s.State!=WorkState.Cancelled).GroupBy(s=>s.Order.OrderId).ToArray();
                if (!jobs.Any(j=>j.Key==view.Selected)) view.Selected=jobs.LastOrDefault()?.Key ?? 0;
                Jobs(jobs,view.Selected,id=>view.Selected=id,view.Change,session.Name);
            }
            Primary(end ? "Neustart" : game.Paused ? game.Step==0 ? "Start" : "Weiter" : "Pause",
                end ? "R" : "Leertaste",view.Toggle);
            var marked=bill==null ? new List<int>() : Enumerable.Range(view.CellSelected,view.Length).ToList();
            Markers(game,map,view.Kind==WorkKind.Terrain ? WorkKind.Trench : view.Kind,marked,
                view.CellSelected,(_,i)=>GroundSession.Editable(i) || view.Kind!=WorkKind.Terrain,models,bill?.Route);
        }
    }
}
#endif
