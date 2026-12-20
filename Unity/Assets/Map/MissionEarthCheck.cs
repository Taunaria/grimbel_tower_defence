#if GRIMBEL_PLAYTEST && GTD_G7
using System;
using System.Collections;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    public sealed partial class PlaytestCheck
    {
        IEnumerator CheckEarth()
        {
            var land=GetComponent<GapView>();
            var plants=view.Plants;
            string initialPlants=plants.Fingerprint();
            int clumps=plants.Check(land.Map), far=plants.Triangles;
            plants.Show(.65f);
            int near=plants.Triangles;
            Require(near>far && far>0,"vegetation zoom");
            for(int i=0;i<Count;i++) plants.Reserve(i);
            plants.Show(.65f);
            Require(plants.Triangles==0,"vegetation mask");
            view.Frame();
            Require(plants.Triangles==far && plants.Fingerprint()==initialPlants,"vegetation return");
            Debug.Log($"T3 groups={clumps} far={far} near={near} placement={initialPlants}");
            var earth=view.Earth;
            var surface=earth.Surface;
            int first=Cell(12,7), shore=Cell(15,8);
            float screenHeight=Screen.height/Mathf.Min(Screen.width/1220f,Screen.height/720f);
            Click(460,150);
            yield return rendered;
            Require(view.Hud.Modal,"earth palette");
            Capture("Erdarbeiten");
            Click(490,screenHeight/2+8);
            yield return rendered;
            Require(view.BrushTool==Brush.Erdwall && !view.Hud.Modal,"wall tool");
            Require(!view.PlaceEarth(Brush.Erdwall,first) &&
                !view.PlaceEarth(Brush.Graben,first,Tower) &&
                !view.PlaceEarth(Brush.Graben,shore,shore+Width) &&
                view.Game.Capture().Pending.Length==0 && earth.Reserved==0,"invalid plan changed state");

            int revision=0;
            var water=land.WaterMesh;
            var initialIndices=water.triangles;
            void CheckWater(LastGap map)
            {
                Require(land.WaterMesh==water,"scenery replaced by earthwork");
                var indices=water.triangles;
                for(int i=0;i<Count;i++)
                {
                    bool wet=map.HasPondWater(i);
                    for(int k=0;k<6;k++)
                        Require(indices[6*i+k]==6*i+(wet ? k : 0),"shore mesh "+i);
                }
                Require(indices.Skip(6*Count).SequenceEqual(initialIndices.Skip(6*Count)),"tree indices changed");
            }
            CheckWater(land.Map);
            // A count alone would miss a stale tile exchanged for an unrelated one.
            // A changed field touches its own four-field tile and a one-field halo.
            var previous=surface.Tiles.ToDictionary(t=>t.Key,t=>t.Value.sharedMesh);
            void CheckTiles(int cell)
            {
                int x=cell%Width,z=cell/Width,changed=0;
                foreach(var tile in surface.Tiles)
                {
                    var key=tile.Key;
                    var mesh=tile.Value.sharedMesh;
                    bool affected=x>=4*key.x-1 && x<=4*key.x+4 && z>=4*key.z-1 && z<=4*key.z+4;
                    Require((mesh!=previous[key])==affected,"wrong tile "+key+" for "+cell);
                    Require(mesh && mesh==tile.Value.GetComponent<MeshCollider>().sharedMesh,"collider "+key);
                    previous[key]=mesh;
                    if(affected) changed++;
                }
                Require(surface.LastTiles==changed,"tile count "+cell);
                plants.Check(land.Map);
            }
            void Tick()
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                view.Advance(SimulationTime.StepDuration);
                watch.Stop();
                Require(surface.Published==land.Map.Revision &&
                    land.Map.Save().SequenceEqual(view.Board.Map),"mixed revisions");
                if(surface.Published==revision) return;
                Require(surface.Published==++revision && surface.LastTiles<=4,"nonlocal rebuild");
                var part=view.Board.Sections.Last(s=>s.Order.Kind==WorkKind.Terrain && s.State==WorkState.Done);
                int cell=part.Order.Cell;
                CheckTiles(cell);
                CheckWater(land.Map);
                var ray=new Ray(new Vector3(cell%Width+.5f,10,cell/Width+.5f),Vector3.down);
                Require(land.Pick(ray)==cell && Physics.Raycast(ray,out var hit,12) &&
                    Math.Abs(hit.point.y-land.Map.Height(cell)*.25f)<.14f,"collider height "+cell);
                Debug.Log($"G7 tick={view.Game.Step} revision={revision} cell={cell%Width},{cell/Width} tiles={surface.LastTiles} ms={watch.Elapsed.TotalMilliseconds:F2} soil={earth.Soil} held={earth.Reserved}");
            }
            IEnumerator Until(int target)
            {
                for(int i=0;i<200 && revision<target;i++)
                {
                    view.Begin();
                    Tick();
                    view.Game.Paused=true;
                    yield return rendered;
                }
                Require(revision==target,"unfinished section "+target+" "+earth.Error);
            }

            var strip=Enumerable.Range(first,4).ToArray();
            Require(view.Place(WorkKind.Trench,strip) && !view.PlaceEarth(Brush.Abtragen,first) &&
                view.Game.Capture().Pending.Length==4 && earth.Soil==0 && land.Map.Revision==0,"queued conflict");
            view.Begin();
            Tick();
            Require(view.Board.Sections[0].State==WorkState.Walking && earth.Soil==0 && revision==0,"approach");
            yield return Until(4);
            Require(earth.Free==108 && strip.All(land.Map.IsTrench),"tile crossing");
            Require(view.PlaceEarth(Brush.Erdwall,Cell(16,7)) && earth.Reserved==18,"wall reserve");
            view.Begin();
            Tick();
            Require(view.Board.Sections.Last().State==WorkState.NeedsSupport && revision==4,"unguarded wall");
            Require(view.PlaceEarth(Brush.Stützmauer,Cell(16,7),Cell(15,7)),"support at trench");
            yield return Until(5);
            Require(earth.Free==90 && view.Game.Mission.NextCell(Cell(4,7),AttackerKind.Walker)==Cell(4,6),"detour");
            Require(view.PlaceEarth(Brush.Rampe,Cell(12,6)) && earth.Reserved==3,"ramp reserve");
            yield return Until(6);
            Require(earth.Free==90 && earth.Reserved==0,"ramp balance");
            var dry=land.Map;
            Require(view.PlaceEarth(Brush.Graben,shore,shore-1,shore-2,shore-2+Width),"shore bend");
            yield return Until(8);
            Require(land.Map.HasPondWater(shore) && land.Map.HasPondWater(shore-1) &&
                strip.All(land.Map.HasPondWater),"pond did not reach the existing trench across the tile boundary");
            view.Change(WorkAction.Pause);
            view.Begin();
            for(int i=0;i<10;i++) Tick();
            Require(revision==8 && earth.Free==144,"pause");
            view.Change(WorkAction.Prioritize);
            view.Change(WorkAction.Resume);
            yield return Until(10);
            Require(earth.Free==198 && land.Map.IsTrench(shore),"shore completion");
            Require(land.Map.HasPondWater(shore-2+Width),"dry pond branch");
            // Exercise the same presentation rollback as a rejected terrain commit.
            var flooded=land.Map;
            land.Present(dry);
            CheckWater(dry);
            land.Present(flooded);
            CheckWater(flooded);
            Debug.Log("T4 PASS · connected water, rollback and stable scenery");
            view.Frame();
            yield return rendered;
            Capture("Ufer");

            int site=Cell(9,8);
            Require(view.PlaceEarth(Brush.Erdwall,site,site-1) && earth.Reserved==36,"two sections");
            yield return Until(11);
            Require(earth.Reserved==18,"partial reserve");
            view.Change(WorkAction.Cancel);
            view.Change(WorkAction.Cancel);
            view.Begin();
            Tick();
            Require(earth.Free==180 && earth.Reserved==0 && land.Map.Height(site)==8 &&
                land.Map.Height(site-1)==6,"partial cancellation");

            view.Restart();
            Require(plants.Fingerprint()==initialPlants,"vegetation after restart");
            Require(!land.Map.HasPondWater(shore) && !strip.Any(land.Map.HasPondWater),"water after restart");
            Require(view.PlaceEarth(Brush.Abtragen,first) && view.PlaceEarth(Brush.Graben,first+1,first+2),"same tile");
            view.Begin();
            for(int i=0;i<150 && view.Earth.Free!=63;i++) view.Advance(SimulationTime.StepDuration);
            Require(view.Earth.Free==63,"concurrent yield");
            surface=view.Earth.Surface;
            previous=surface.Tiles.ToDictionary(t=>t.Key,t=>t.Value.sharedMesh);
            foreach(var tool in new[]{Brush.Aufschütten,Brush.Planieren,Brush.Glätten})
            {
                int cell=tool==Brush.Aufschütten ? first : tool==Brush.Planieren ? first+1 : first+2;
                int before=land.Map.Revision;
                Require(view.PlaceEarth(tool,cell),"plan "+tool);
                for(int i=0;i<180 && land.Map.Revision==before;i++) view.Advance(SimulationTime.StepDuration);
                Require(land.Map.Revision==before+1 && view.Earth.Reserved==0,"complete "+tool);
                CheckTiles(cell);
            }
            // The final smoothing quote depends on a neighbour. Change that
            // neighbour first while the smoothing order is paused.
            view.Restart();
            Require(view.PlaceEarth(Brush.Graben,first),"stale setup");
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(8));
            Require(view.PlaceEarth(Brush.Glätten,first),"smoothing quote");
            view.Advance(SimulationTime.StepDuration);
            view.Change(WorkAction.Pause);
            view.Advance(SimulationTime.StepDuration);
            Require(view.PlaceEarth(Brush.Graben,first+1),"change neighbour");
            view.Advance(TimeSpan.FromSeconds(8));
            var beforeConflict=land.Map.Save();
            Require(view.Earth.Soil==54 && view.Earth.Reserved>0,"stale reservation");
            view.Frame();
            Click(504,screenHeight-83);
            view.Change(WorkAction.Resume);
            view.Advance(TimeSpan.FromSeconds(8));
            Require(view.Earth.Error!=null && view.Earth.Free==54 && view.Earth.Reserved==0 &&
                beforeConflict.SequenceEqual(land.Map.Save()) &&
                view.Board.Sections[1].State==WorkState.Cancelled,"stale quote charged");
            Require(view.Place(WorkKind.Wall,Gap) && view.Place(WorkKind.TowerUpgrade,Tower),"shared queue");
            view.Advance(SimulationTime.StepDuration);
            Require(view.Board.Sections.Any(s=>s.State==WorkState.MissingMaterials),"competing buildings");
            Debug.Log("G7 PASS · seven tools, conflict, reservations, route and collision");
            yield return CheckSlopes();
            view.Restart();
        }

        IEnumerator CheckSlopes()
        {
            int crest=Cell(14,6), foot=crest-1;
            void Run(Brush tool,params int[] cells)
            {
                Require(view.PlaceEarth(tool,cells),"G8 plan "+tool);
                for(int i=0;i<200;i++)
                {
                    view.Advance(SimulationTime.StepDuration);
                    if(view.Board.Sections.All(s=>s.State==WorkState.Done)) return;
                }
                throw new InvalidOperationException($"G8 {tool} {view.Board.Sections.Last().State} {view.Earth.Error}");
            }
            int Length(AttackerKind kind)
            {
                int cell=Entrance;
                for(int n=0;n<Count && cell>=0;n++)
                {
                    if(cell==Goal) return n;
                    cell=view.Game.Mission.NextCell(cell,kind);
                }
                return -1;
            }
            foreach(bool narrow in new[]{false,true})
            {
                view.Restart();
                view.Begin();
                Run(Brush.Graben,Cell(8,5),Cell(9,5),Cell(10,5));
                long begin=view.Game.Step;
                Run(Brush.Aufschütten,crest-Width,crest+Width,crest+1);
                if(narrow) Run(Brush.Stützmauer,crest,foot);
                else Run(Brush.Aufschütten,foot);
                Run(Brush.Erdwall,crest);
                Run(Brush.Erdwall,crest);
                long finish=view.Game.Step;
                Require(finish<450,"G8 build before wave");
                void Measure()
                {
                    var game=view.Game;
                    var board=game.Construction;
                    int[] corridor={crest,foot,crest+1,crest-Width,crest+Width};
                    int free=corridor.Count(c=>view.Earth.Current(c).Height==6);
                    int walker=Length(AttackerKind.Walker), climber=Length(AttackerKind.Climber);
                    int workers=board.TravelCost(foot,crest);
                    int spent=81-view.Earth.Soil, stone=6-board.Free.Stone;
                    Require(view.Earth.Current(crest).Height==10 && free==(narrow ? 1 : 0) &&
                        spent==(narrow ? 63 : 72) && stone==(narrow ? 2 : 0) && view.Earth.Reserved==0 &&
                        view.Earth.Fill==36 && workers>=0 && walker>0 && climber>0,"G8 corridor");
                    Debug.Log($"G8 narrow={narrow} tick={game.Step} begin={begin} finish={finish} free={free}/5 soil={spent} stone={stone} sections={view.Board.Sections.Count(s=>s.State==WorkState.Done)} workerCost={workers} walker={walker} climber={climber}");
                }
                Measure();
                view.Frame();
                yield return rendered;
                Capture(narrow ? "G8-Stützmauer" : "G8-Erdwall");
                view.Advance(SimulationTime.StepDuration*(450-finish));
                Measure();
            }

            view.Restart();
            view.Begin();
            Run(Brush.Füllung,crest);
            Run(Brush.Füllung,crest);
            Require(view.Earth.FreeFill==0 && view.Earth.Current(crest).LimitAbove(6)==Slopes.Fill &&
                !view.PlaceEarth(Brush.Füllung,foot),"G8 fill stock");
            Run(Brush.Abtragen,crest);
            Require(view.Earth.FreeFill==9 && view.Earth.Soil==0,"G8 fill recovery");
            Debug.Log("G8 PASS · profiles, support, area, routes and stock");
        }
    }
}
#endif
