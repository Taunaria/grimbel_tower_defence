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
        // Check the published terrain, including unchanged tiles. A camera change
        // may hide detail, but must never move a collider or change a route.
        void CheckTerrainView(GapView land, string stage)
        {
            var state=JsonUtility.ToJson(view.Game.Capture());
            var saved=land.Map.Save();
            var loaded=LastGap.Load(saved);
            Require(saved.SequenceEqual(loaded.Save()),stage+" map round trip");
            var heights=new float[Count];
            var costs=new int[4*Count];
            int[] offsets={-1,1,-Width,Width};
            void Sample(bool first)
            {
                for(int i=0;i<Count;i++)
                {
                    var ray=new Ray(new Vector3(i%Width+.5f,10,i/Width+.5f),Vector3.down);
                    Require(land.Pick(ray)==i,stage+" pick "+i);
                    Require(Physics.Raycast(ray,out var hit,12),stage+" collider "+i);
                    if(first) heights[i]=hit.point.y;
                    else Require(heights[i]==hit.point.y,stage+" height "+i);
                    for(int d=0;d<offsets.Length;d++)
                    {
                        int j=i+offsets[d];
                        Require(loaded.TravelCost(i,j)==land.Map.TravelCost(i,j),stage+" loaded path "+i);
                        if((uint)j>=Count || Math.Abs(i%Width-j%Width)>1) continue;
                        int cost=view.Game.Construction.TravelCost(i,j);
                        if(first) costs[4*i+d]=cost;
                        else Require(costs[4*i+d]==cost,stage+" path "+i);
                    }
                }
            }
            Sample(true);
            view.FrameLook(20,.8f);
            Sample(false);
            view.Frame();
            Require(state==JsonUtility.ToJson(view.Game.Capture()) && saved.SequenceEqual(land.Map.Save()),
                stage+" camera changed simulation");
            Debug.Log($"T5 {stage} tick={view.Game.Step} fields={Count} loadedCosts={4*Count}");
        }

        void CheckPreparedTiles(GapView land)
        {
            var earth=view.Earth;
            var surface=earth.Surface;
            var heights=new byte[Width*3,Depth*3];
            var materials=new byte[Width*3,Depth*3];
            for(int x=0;x<Width*3;x++)
            for(int z=0;z<Depth*3;z++)
            {
                heights[x,z]=(byte)earth.HeightAt(x,z);
                materials[x,z]=(byte)(1+x%3);
            }
            var samples=new GroundSurface.Samples(heights,materials);
            int cell=Cell(12,7);
            var keys=surface.Tiles.Keys.Where(k=>(k.x==2 || k.x==3) && (k.z==1 || k.z==2)).ToArray();
            var parts=surface.Prepare(samples,cell).GetAwaiter().GetResult();
            Require(keys.Length==4 && parts.Length==keys.Length,"corner batch size");
            for(int i=0;i<keys.Length;i++)
            {
                var serial=samples.Build(keys[i]);
                Require(parts[i].Vertices.SequenceEqual(serial.Vertices) &&
                    parts[i].Indices.SequenceEqual(serial.Indices) &&
                    parts[i].Normals.SequenceEqual(serial.Normals) &&
                    parts[i].Colors.SequenceEqual(serial.Colors),"prepared tile "+keys[i]);
            }

            // Exercise the synchronous fallback and reject the staged replacement.
            var prior=surface.Tiles.ToDictionary(t=>t.Key,t=>t.Value.sharedMesh);
            int revision=surface.Published;
            Require(!surface.Apply(samples,land.Map,cell,()=>false),"rejected fallback");
            Require(surface.Published==revision && surface.Tiles.All(t=>
                t.Value.sharedMesh==prior[t.Key] && t.Value.GetComponent<MeshCollider>().sharedMesh==prior[t.Key]),
                "fallback rollback");
        }

        IEnumerator CheckEarth()
        {
            var land=GetComponent<GapView>();
            CheckPreparedTiles(land);
            var plants=view.Plants;
            string initialPlants=plants.Fingerprint();
            int clumps=plants.Check(land.Map), far=plants.Triangles;
            plants.Show(.65f);
            int near=plants.Triangles;
            Require(near>far && far>0,"vegetation zoom");
            // Hide alternating cells across tile boundaries within each draw mesh.
            for(int i=0;i<Count;i+=2) plants.Reserve(i);
            plants.Show(.65f);
            Require(plants.Triangles>0 && plants.Triangles<near && plants.Check(land.Map)==clumps,
                "vegetation partial mask");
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
            var scenery=GameObject.Find("Fichten und Tümpel").GetComponent<MeshFilter>().sharedMesh;
            var initialIndices=scenery.triangles;
            void CheckWater(LastGap map)
            {
                Require(land.WaterMesh==water,"water mesh replaced");
                Require(initialIndices.SequenceEqual(scenery.triangles),"tree indices changed");
                var vertices=water.vertices;
                var state=map.Water;
                int top=0;
                for(int i=0;i<vertices.Length;i+=4)
                {
                    if(vertices[i].y!=vertices[i+1].y) continue;
                    var centre=(vertices[i]+vertices[i+2])*.5f;
                    int sample=(int)(centre.z*3)*SurfaceWater.Columns+(int)(centre.x*3);
                    Require(state.Visible(sample) &&
                        Mathf.Abs(centre.y-state.Level(sample)*.000001f)<.00001f,"water height "+sample);
                    top++;
                }
                Require(top==Enumerable.Range(0,SurfaceWater.Size).Count(state.Visible),
                    "water coverage");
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
            CheckTerrainView(land,"trench");
            Require(earth.Free==108 && strip.All(land.Map.IsTrench),"tile crossing");
            Require(view.PlaceEarth(Brush.Erdwall,Cell(16,7)) && earth.Reserved==18,"wall reserve");
            view.Begin();
            Tick();
            Require(view.Board.Sections.Last().State==WorkState.NeedsSupport && revision==4,"unguarded wall");
            Require(view.PlaceEarth(Brush.Stützmauer,Cell(16,7),Cell(15,7)),"support at trench");
            yield return Until(5);
            CheckTerrainView(land,"wall");
            Require(earth.Free==90 && view.Game.Mission.NextCell(Cell(4,7),AttackerKind.Walker)==Cell(4,6),"detour");
            Require(view.PlaceEarth(Brush.Rampe,Cell(12,6)) && earth.Reserved==3,"ramp reserve");
            yield return Until(6);
            CheckTerrainView(land,"ramp");
            Require(earth.Free==90 && earth.Reserved==0,"ramp balance");
            var dry=land.Map;
            Require(view.PlaceEarth(Brush.Graben,shore,shore-1,shore-2,shore-2+Width),"shore bend");
            yield return Until(8);
            view.Change(WorkAction.Pause);
            view.Begin();
            for(int i=0;i<10;i++) Tick();
            Require(revision==8 && earth.Free==144,"pause");
            Require(land.Map.HasPondWater(shore) && land.Map.HasPondWater(shore-1) &&
                strip.All(land.Map.HasPondWater),"cross-tile flow while order paused");
            CheckWater(land.Map);
            view.Change(WorkAction.Prioritize);
            view.Change(WorkAction.Resume);
            yield return Until(10);
            CheckTerrainView(land,"shore");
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
                if(tool==Brush.Planieren) CheckTerrainView(land,"level");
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
            yield return CheckFlow();
            yield return CheckSlopes();
            view.Restart();
        }

        IEnumerator CheckSurvey()
        {
            int shore=Cell(15,8), end=Cell(14,7), bend=Cell(14,8), fork=Cell(13,8);
            void Advance(int ticks)
            {
                view.Begin();
                view.Advance(SimulationTime.StepDuration*ticks);
                view.Game.Paused=true;
                view.Frame();
            }
            IEnumerator Ready()
            {
                view.Frame();
                for(int i=0;i<600 && view.Survey?.Task?.IsCompleted!=true;i++) yield return rendered;
                Require(view.Survey?.Result!=null,"forecast "+view.Survey?.Task?.Exception);
                view.Frame();
                yield return rendered;
            }
            view.ChooseEarth(Brush.Erdwall);
            view.MarkEarth(new[]{end});
            view.Frame();
            Require(view.Survey.Short && view.Earth.Reserved==0,"missing material");
            view.ChooseEarth(Brush.Graben);
            view.MarkEarth(new[]{end});
            view.ResizeEarth(1,true);
            yield return Ready();
            Require(view.Survey.Quote.Parts.Length==2,"width");
            view.ChooseEarth(Brush.Graben);
            Require(view.PlaceEarth(Brush.Graben,end,bend,fork),"dry branch");
            view.MarkEarth(new[]{shore});
            yield return Ready();
            var old=view.Survey;
            Advance(100);
            yield return Ready();
            Require(view.Earth.Free==81 && view.Survey!=old && view.Survey.Step==view.Game.Step &&
                view.Survey.Quote.Parts.Single().Cell==shore,"refresh after competing work");
            view.ChooseEarth(Brush.Erdwall);
            view.MarkEarth(new[]{end-1});
            yield return Ready();
            Require(view.Survey.Supports.Count>0 && view.Survey.Result.Incomplete,"support warning");
            view.ChooseEarth(Brush.Graben);
            // Keep a second order pending on the far bank for the site comparison.
            Require(view.PlaceEarth(Brush.Abtragen,Cell(9,7)),"far bank");
            view.Change(WorkAction.Pause);
            Advance(1);
            var camera=Camera.main;
            var projection=camera.projectionMatrix*camera.worldToCameraMatrix;
            string state=JsonUtility.ToJson(view.Game.Capture());
            yield return rendered;
            Capture("G11-before");
            view.MarkEarth(new[]{shore});
            view.ResizeEarth(-1);
            yield return Ready();
            Require(view.Survey.Result.Inlet && view.Survey.Quote.Yield==18,"50 cm below lake surface");
            view.ResizeEarth(-1);
            yield return Ready();
            Require(!view.Survey.Result.Inlet && view.Survey.Quote.Yield==9,"25 cm above lake surface");
            view.ChooseEarth(Brush.Graben);
            view.Frame();
            Require(view.Survey==null && state==JsonUtility.ToJson(view.Game.Capture()) &&
                view.Earth.Free==81 && view.Earth.Reserved==0,"discard");
            view.MarkEarth(new[]{shore});
            yield return Ready();
            var projectionResult=view.Survey.Result;
            Require(projectionResult.Inlet && projectionResult.Wet.Contains(end) &&
                !projectionResult.After[0].SequenceEqual(projectionResult.Before[0]) &&
                projectionResult.Sites.Contains(Cell(9,7)) && projectionResult.ReturnLost<0 && projectionResult.Returns.All(p=>p.Last()==Construction.Home),
                "water or route");
            Require(state==JsonUtility.ToJson(view.Game.Capture()) &&
                projection==camera.projectionMatrix*camera.worldToCameraMatrix,"preview changed game or camera");
            Capture("G11-preview");
            Click(810,41);
            Require(view.Game.Capture().Pending.Single().Work.Cell==shore,"confirm");
            Advance((int)(projectionResult.Opening-view.Game.Step));
            Require(view.Board.Map.SequenceEqual(projectionResult.AtOpening.Map),"opening");
            Advance(EarthForecast.FollowTicks);
            yield return rendered;
            Require(view.Game.Step==projectionResult.End && view.Board.Map.SequenceEqual(projectionResult.Result.Map)
                && view.Board.Workers.SequenceEqual(projectionResult.Result.Workers) && view.Earth.Free==108 &&
                projection==camera.projectionMatrix*camera.worldToCameraMatrix,"forecast mismatch");
            Capture("G11-after");
            var loaded=MissionEarth.Restore(view.Game.Capture());
            Require(loaded.Soil==108 && loaded.Game.Construction.Capture().Map.SequenceEqual(view.Board.Map),"saved dimensions");
            view.Hud.BookKey(KeyCode.F1);
            yield return rendered;
            view.Hud.BookKey(KeyCode.RightArrow);
            view.Hud.BookKey(KeyCode.RightArrow);
            yield return rendered;
            view.Hud.CheckBook(3,2);
            Capture("G11-book");
            Debug.Log($"G11 PASS {Screen.width}x{Screen.height} start={projectionResult.Start} inlet={projectionResult.Opening} end={projectionResult.End} wet={projectionResult.Wet.Count} sites={projectionResult.Sites.Count} soil={view.Earth.Free}");
        }

        IEnumerator CheckFlow()
        {
            view.Restart();
            var land=GetComponent<GapView>();
            int shore=Cell(15,8), bend=Cell(14,8), end=Cell(14,7), fork=Cell(13,8);
            var w=view.Game.Construction.Water;
            void Build(Brush brush,params int[] cells)
            {
                Require(view.PlaceEarth(brush,cells),"G9 plan "+brush);
                int revision=land.Map.Revision;
                view.Begin();
                for(int t=0;t<200 && land.Map.Revision<revision+cells.Length;t++)
                    view.Advance(SimulationTime.StepDuration);
                Require(land.Map.Revision==revision+cells.Length,"G9 "+brush+" "+view.Earth.Error);
                view.Game.Paused=true;
            }
            void Wait(int ticks)
            {
                view.Begin();
                view.Advance(SimulationTime.StepDuration*ticks);
                view.Game.Paused=true;
                Require(land.Map.Save().SequenceEqual(view.Board.Map),"G9 stale water");
                view.Frame();
                Debug.Log($"G9 tick={view.Game.Step} volume={w.Volume} in={w.Inflow} back={w.Return} out={w.Outflow}");
            }
            void Crossing(string stage, int extra, bool direct)
            {
                int from=end-1;
                int centre=SurfaceWater.First(end)+SurfaceWater.Columns+1;
                int depth=w.Level(centre)-w.Bed(centre);
                int price=view.Game.Construction.TravelCost(from,end);
                int walker=view.Game.Mission.NextCell(from,AttackerKind.Walker);
                int climber=view.Game.Mission.NextCell(from,AttackerKind.Climber);
                Debug.Log($"G10 {stage} tick={view.Game.Step} depth={depth} workerCost={price} walker={walker} climber={climber}");
                Require(price==(extra<0 ? -1 : 31+extra) && walker>=0 && climber>=0 &&
                    (walker==end)==direct && (climber==end)==direct,"G10 path "+stage);
            }
            Build(Brush.Graben,end,bend,fork);
            Crossing("dry",0,true);
            Require(w.Volume==0,"G9 diagonal leak");
            yield return rendered;
            Capture("G9-trocken");
            Build(Brush.Graben,shore);
            Wait(210);
            Crossing("wading",30,false);
            Require(w.Wet(end) && w.Wet(fork),"G9 dry fork");
            yield return rendered;
            Capture("G9-Zulauf");
            Build(Brush.Erdwall,shore);
            Wait(45);
            Require(!w.Wet(shore) && w.Return>0 && w.Wet(end),"G9 dam");
            Crossing("blocked",-1,false);
            long trapped=w.Volume, back=w.Return, supplied=w.Inflow;
            yield return rendered;
            Capture("G9-Damm");
            Build(Brush.Graben,SurfaceWater.Outlet);
            Wait(140);
            Crossing("drained",10,true);
            Require(w.Inflow==supplied && w.Outflow>0 && w.Volume<trapped && w.Volume+w.Outflow+w.Return-back==trapped,"G9 outlet balance");
            yield return rendered;
            Capture("G9-Ablauf");
            Debug.Log("G10 PASS · water costs and rerouting");
            Debug.Log("G9 PASS · branch, dam, retained water and outlet");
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
