using static Grimbel.Map.Words;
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
            Label(left+36,12,310,T("groundPanel.updating.terrain"),18,Mint,true);
            Trim();
        }

        public void GroundPanel(GroundView view,ConstructionSnapshot board,LastGap map,MissionModels models)
        {
            var game=view.Game;
            var session=view.Session;
            var bill=view.Bill;
            var live=game.Construction;
            Header(game,board,view.Grid,view.ToggleGrid,T("groundPanel.the.last.gap"));
            BookContext(BookMode.Ground,null,board.Initial);
            keys.Refresh(game,board,T("groundPanel.solo"));
            menuItems+=()=>{
                Option(2,T("groundPanel.save.f"),()=>view.SaveFile(true));
                Option(3,T("groundPanel.load.f"),()=>view.SaveFile(false));
                Option(4,T("groundPanel.classic"),()=>Ask(T("groundPanel.discard.terrain.game.and.switch"),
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
                        ? jobs.Any(j=>j.First().Order.Kind==(n==2 ? WorkKind.Wall : WorkKind.TowerUpgrade)) ? T("groundPanel.occupied") : null
                        : session.Order!=0 ? T("groundPanel.running") : null;
                    Tile(i,icon,i==1 ? T("missionHud.wall") : i==2 ? T("missionHud.ballista") : BrushName((Brush)(i==0 ? 0 : i-2)),view.Number==n,()=>view.Select(n),locked);
                }
                float x=left+807;
                Panel(x,dock+7,194,114);
                if (view.Kind==WorkKind.Terrain)
                {
                    if (session.Order!=0)
                        Label(x+10,dock+41,174,T("groundPanel.earthworks.underway"),16,Soft,true,true);
                    else
                    {
                        Button(x+9,dock+16,176,49,view.Number==0 ? BrushName(view.Tool)+T("groundPanel.more") : T("groundPanel.more.tools"),()=>more=true);
                        extraTools=()=>{
                            for (int i=0;i<4;i++)
                            {
                                Brush brush=(Brush)(i+3);
                                float bx=width/2-239+244*(i%2),by=height/2-69+60*(i/2);
                                Button(bx,by,234,57,BrushName(brush),()=>{
                                    Dismiss();
                                    view.Choose(brush,view.Length);
                                },brush==view.Tool);
                                Paint(Art.Planieren+i,bx+13,by+10,37,37);
                            }
                        };
                        Button(x+6,dock+72,41,38,"−",()=>view.Choose(view.Tool,Math.Max(1,view.Length-1)));
                        Label(x+48,dock+79,98,T("groundPanel.east", ("length", view.Length)),16,Paper,true,true);
                        Button(x+147,dock+72,41,38,"+",()=>view.Choose(view.Tool,Math.Min(4,view.Length+1)));
                    }
                }
                else Label(x+6,dock+44,182,T("groundPanel.stone.wood"),17,Paper,true,true);

                float y=dock-55;
                Panel(left+181,y,1036,55);
                Paint(Art.Erde,left+195,y+7,30,20);
                Paint(Art.Fuellung,left+195,y+28,30,20);
                Label(left+232,y+5,205,T("groundPanel.soil.reserved", ("soil", session.Soil), ("reserved", session.HeldSoil)),14,Paper,true);
                Label(left+232,y+26,205,T("groundPanel.fill.reserved", ("fill", session.Fill), ("reserved", session.HeldFill)),14,Paper,true);
                Label(left+440,y+4,491,session.Error ?? view.Notice,16,Paper,true,true);
                Label(left+440,y+26,491,view.Timing,15,Gold,true,true);
                if (view.CanBuild)
                    Button(left+939,y+6,265,43,view.Kind==WorkKind.Terrain ? T("groundPanel.build", ("tool", BrushName(view.Tool))) : T("groundPanel.build", ("tool", Title(view.Kind))),
                        ()=>view.Place(view.Kind),true);
                else if (live.TowerDamaged)
                    Button(left+939,y+6,265,43,T("groundPanel.repair.wood.s"),()=>view.Place(WorkKind.Repair),true);
                else if (session.Suggestion() is { } next)
                    Button(left+939,y+6,265,43,T("groundPanel.suggestion.show", ("tool", BrushName(next.brush))),view.Suggest);
            }
            Primary(end ? T("groundPanel.restart") : game.Paused ? game.Step==0 ? T("groundPanel.start") : T("groundPanel.resume") : T("groundPanel.pause"),
                end ? "R" : T("groundPanel.space"),view.Toggle,!end && !game.Paused);
            var marked=bill==null ? new List<int>() : Enumerable.Range(view.CellSelected,view.Length).ToList();
            // The standalone V5 fixture has no vegetation layer to mask.
            Markers(game,map,view.Kind==WorkKind.Terrain ? WorkKind.Trench : view.Kind,marked,
                view.CellSelected,(_,i)=>GroundSession.Editable(i) || view.Kind!=WorkKind.Terrain,models,bill?.Route,plants:null);
        }
    }
}
#endif
