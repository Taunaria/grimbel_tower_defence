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
            BookContext(BookMode.Ground,null,board.Initial);
            keys.Refresh(game,board,"Solo");
            menuItems+=()=>{
                Option(2,"Sichern   F5",()=>view.SaveFile(true));
                Option(3,"Laden   F9",()=>view.SaveFile(false));
                Option(4,"Klassisch",()=>Ask("Geländepartie verwerfen und wechseln?",
                    ()=>camera.GetComponent<GapView>().GroundRequested=true));
            };
            Bench();
            bool end=game.Mission.Finished;
            if (end) Outcome(game,board);
            else
            {
                var pending=view.Snapshot.Pending.Where(c=>c.Work.Action==WorkAction.Add)
                    .Select(c=>new WorkSection { Order=c.Work });
                var jobs=board.Sections.Concat(pending).Where(s=>s.State!=WorkState.Cancelled).GroupBy(s=>s.Order.OrderId).ToArray();
                if (!jobs.Any(j=>j.Key==view.Selected)) view.Selected=jobs.LastOrDefault()?.Key ?? 0;
                Jobs(jobs,view.Selected,id=>view.Selected=id,view.Change,session.Name);

                for (int i=0;i<5;i++)
                {
                    int n=i+1;
                    var icon=Art.Graben+i;
                    string locked=n is 2 or 3
                        ? jobs.Any(j=>j.First().Order.Kind==(n==2 ? WorkKind.Wall : WorkKind.TowerUpgrade)) ? "Belegt" : null
                        : session.Order!=0 ? "Läuft" : null;
                    Tile(i,icon,icon.ToString(),view.Number==n,()=>view.Select(n),locked);
                }
                float x=left+807;
                Panel(x,dock+7,194,114);
                if (view.Kind==WorkKind.Terrain)
                {
                    if (session.Order!=0)
                        Label(x+10,dock+41,174,"Erdarbeit läuft",16,Soft,true,true);
                    else
                    {
                        Button(x+9,dock+16,176,49,view.Number==0 ? view.Tool+" · Mehr" : "Mehr Werkzeuge",()=>more=true);
                        extraTools=()=>{
                            for (int i=0;i<4;i++)
                            {
                                Brush brush=(Brush)(i+3);
                                float bx=width/2-239+244*(i%2),by=height/2-69+60*(i/2);
                                Button(bx,by,234,57,brush.ToString(),()=>{
                                    Dismiss();
                                    view.Choose(brush,view.Length);
                                },brush==view.Tool);
                                Paint(Art.Planieren+i,bx+13,by+10,37,37);
                            }
                        };
                        Button(x+6,dock+72,41,38,"−",()=>view.Choose(view.Tool,Math.Max(1,view.Length-1)));
                        Label(x+48,dock+79,98,$"{view.Length} × Ost",16,Paper,true,true);
                        Button(x+147,dock+72,41,38,"+",()=>view.Choose(view.Tool,Math.Min(4,view.Length+1)));
                    }
                }
                else Label(x+6,dock+44,182,"6 Stein + 2 Holz",17,Paper,true,true);

                float y=dock-55;
                Panel(left+181,y,1036,55);
                Paint(Art.Erde,left+195,y+7,30,20);
                Paint(Art.Fuellung,left+195,y+28,30,20);
                Label(left+232,y+5,205,$"{session.Soil} Erde · {session.HeldSoil} reserviert",14,Paper,true);
                Label(left+232,y+26,205,$"{session.Fill} Füllung · {session.HeldFill} reserviert",14,Paper,true);
                Label(left+440,y+4,491,session.Error ?? view.Notice,16,Paper,true,true);
                Label(left+440,y+26,491,view.Timing,15,Gold,true,true);
                if (view.CanBuild)
                    Button(left+939,y+6,265,43,view.Kind==WorkKind.Terrain ? $"{view.Tool} bauen" : Title(view.Kind)+" bauen",
                        ()=>view.Place(view.Kind),true);
                else if (live.TowerDamaged)
                    Button(left+939,y+6,265,43,"Reparieren · 1 Holz · 1,6 s",()=>view.Place(WorkKind.Repair),true);
                else if (session.Suggestion() is { } next)
                    Button(left+939,y+6,265,43,$"Vorschlag · {next.brush} zeigen",view.Suggest);
            }
            Primary(end ? "Neustart" : game.Paused ? game.Step==0 ? "Start" : "Weiter" : "Pause",
                end ? "R" : "Leertaste",view.Toggle);
            var marked=bill==null ? new List<int>() : Enumerable.Range(view.CellSelected,view.Length).ToList();
            // The standalone V5 fixture has no vegetation layer to mask.
            Markers(game,map,view.Kind==WorkKind.Terrain ? WorkKind.Trench : view.Kind,marked,
                view.CellSelected,(_,i)=>GroundSession.Editable(i) || view.Kind!=WorkKind.Terrain,models,bill?.Route,plants:null);
        }
    }
}
#endif
