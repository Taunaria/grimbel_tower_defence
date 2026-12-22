using System;
using System.Collections.Generic;
using Grimbel.Simulation;
using UnityEngine;
using Object = UnityEngine.Object;
using Motion = Grimbel.Map.GrimbelActor.Action;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    public sealed class MissionModels : IDisposable
    {
        private readonly GameObject root = new("Die letzte Lücke");
        // Register each placed model once, before effects and upgrades are attached.
        internal readonly Dictionary<GameObject,Renderer[]> Silhouettes = new();
        private readonly Dictionary<int,GameObject> sites = new();
        private readonly MissionActor[] workers = new MissionActor[2], enemies = new MissionActor[3];
        private readonly MaterialPropertyBlock tint = new();
        public GameObject Gate { get; }
        public GameObject Upgrade { get; }
        internal Attacker[] Attackers { get; private set; }
        public int ShotTarget { get; private set; } = -1;
        public Vector3 Target => enemies[ShotTarget].Position;
        readonly MissionEffects effects;
        internal MissionAudio Audio => effects.Audio;
        internal readonly GestureDirector<MissionActor> Gestures=new();
        internal Func<bool> SuppressGestures=()=>false;
        float lastFraction;
        int approach=-1;
        ConstructionSnapshot prior;
        float tail;
        private long lastShot = -100, lastStep = -1;
        private readonly float wallHeight;
        private readonly Renderer oakWest, oakEast;
        private readonly MaterialPropertyBlock breeze = new();
        private readonly Transform bubble;
        private readonly Mesh foam;
        private readonly GameObject foundation;
#if GTD_SQUARE_PERF
        internal static bool DisableFoundationForProfile;
#endif
        private float villageTime = -1;

        public MissionModels()
        {
            var tower = Place("Watchtower",Tower,175,.82f);
            Upgrade = Place("Ballista",Tower);
            Upgrade.transform.SetParent(tower.transform.Find("Upgrade"),false);
            Upgrade.transform.localPosition = Vector3.zero;
            Upgrade.transform.localScale = Vector3.one;
            effects=new MissionEffects(root.transform,Upgrade.transform);
            Place("Workshop",Construction.Home,205,.74f).transform.position += Vector3.forward*1.35f;
            var kettle=Place("Cauldron",Goal,150);
            // This visual foundation has no collider and never reserves adjacent cells.
            var foundationPrefab=Resources.Load<GameObject>("Square/Stone");
            if (foundationPrefab)
            {
                foundation=Object.Instantiate(foundationPrefab,root.transform,false);
                foundation.name="Kesselsteine";
                foundation.transform.position=Point(Goal);
            }
            foam=BubbleMesh();
            var bead=new GameObject("Kesselblase",typeof(MeshFilter),typeof(MeshRenderer));
            bead.GetComponent<MeshFilter>().sharedMesh=foam;
            bead.GetComponent<MeshRenderer>().sharedMaterial=kettle.GetComponentInChildren<Renderer>().sharedMaterial;
            bubble=bead.transform;
            bubble.SetParent(kettle.transform,false);
            bead.SetActive(false);
            Place("Barrow",Cell(20,12),120);
            oakEast=Place("Tree",Cell(19,13),32).GetComponentInChildren<Renderer>();
            oakWest=Place("Tree",Cell(2,12),117).GetComponentInChildren<Renderer>();
            Place("Boulder",Cell(3,3),75);
            // The kit module is two cells wide. Match the single-cell opening exactly.
            for (int i=0; i<Count; i++)
            {
                if (!Wall(i) && i!=Gap) continue;
                var wall = Place("Wall",i,90);
                var scale = wall.transform.localScale;
                scale.x *= .5f;
                wall.transform.localScale = scale;
                if (i==Gap) Gate=wall;
            }
            wallHeight=Gate.GetComponentInChildren<Renderer>().bounds.max.y-Gate.transform.position.y;
            for (int i=0; i<2; i++)
            {
                workers[i]=new MissionActor(Place("Worker",Construction.Home,0,1.3f),i);
                enemies[i]=new MissionActor(Place(i==0 ? "Walker" : "Climber",Entrance,0,1.22f),i);
            }
            enemies[2]=new MissionActor(Place("Walker",Entrance,0,1.22f),0);
            tint.SetFloat("_Blue",1);
            workers[1].Actor.GetComponentInChildren<SkinnedMeshRenderer>().SetPropertyBlock(tint);
        }

        public static Vector3 Point(int cell, LastGap map = null) =>
            new(cell%Width+.5f, map==null ? 1.5f : map.Height(cell)*.25f, cell/Width+.5f);

        private GameObject Place(string name, int cell, float yaw=0, float scale=1)
        {
            var model=Object.Instantiate(Resources.Load<GameObject>("Grimbel/"+name),root.transform,false);
            model.name=name;
            model.transform.localScale*=scale;
            model.transform.SetPositionAndRotation(Point(cell),Quaternion.Euler(0,yaw,0));
            Silhouettes.Add(model,model.GetComponentsInChildren<Renderer>(true));
            return model;
        }

        // A small faceted bubble in the kit's vertex colours. No collider or particle clock.
        private static Mesh BubbleMesh()
        {
            const int sides=10;
            var points=new Vector3[sides*3+2];
            var colors=new Color[points.Length];
            var faces=new List<int>();
            points[0]=Vector3.down;
            points[^1]=Vector3.up;
            colors[0]=new Color(.35f,.64f,.02f);
            colors[^1]=new Color(.98f,1,.5f);
            for (int row=1; row<=3; row++)
            for (int col=0; col<sides; col++)
            {
                float a=col*2*Mathf.PI/sides, b=(row-2)*Mathf.PI/4;
                int i=1+(row-1)*sides+col;
                points[i]=new Vector3(Mathf.Cos(b)*Mathf.Cos(a),Mathf.Sin(b),Mathf.Cos(b)*Mathf.Sin(a));
                colors[i]=Color.Lerp(colors[0],colors[^1],row*.25f);
                int next=1+(row-1)*sides+(col+1)%sides;
                if (row==1) faces.AddRange(new[]{0,i,next});
                if (row==3) faces.AddRange(new[]{i,points.Length-1,next});
                else faces.AddRange(new[]{i,i+sides,next, next,i+sides,next+sides});
            }
            return new Mesh {name="Kesselschaum", vertices=points, normals=points,
                colors=colors, triangles=faces.ToArray()};
        }

        internal void Village(GapView land,GameSimulation game,long remainder,bool warning)
        {
#if GTD_SQUARE_PERF
            if (!DisableFoundationForProfile)
#endif
            if (foundation)
            {
                var map=land.Map;
                int height=map.Height(Goal);
                bool level=true;
                for (int z=6; z<=8 && level; z++)
                    for (int x=19; x<=21; x++)
                    {
                        int cell=Cell(x,z);
                        if (map.Height(cell)!=height || map.IsTrench(cell)) { level=false; break; }
                    }
                foundation.SetActive(level);
            }
            // Derive the pose from the current snapshot, also on load and on guests.
            float seconds=(float)(game.Step*SimulationTime.StepDuration.TotalSeconds +
                remainder/(double)TimeSpan.TicksPerSecond);
            if (villageTime==seconds) return;
            villageTime=seconds;
            land.ShowVillage(seconds,game.Construction.CrossingState,warning);
            void Bend(Renderer tree,float phase)
            {
                breeze.SetFloat("_Bend",.075f*Mathf.Sin(1.65f*seconds+phase));
                tree.SetPropertyBlock(breeze);
            }
            Bend(oakWest,.4f);
            Bend(oakEast,2.1f);

            float cycle=seconds%6;
            bool second=cycle>3;
            float age=(cycle-(second ? 4.1f : 1.15f))/.7f;
            bubble.gameObject.SetActive(age>=0 && age<1);
            if (!bubble.gameObject.activeSelf) return;
            bubble.localPosition=new Vector3(second ? .15f : -.19f,1.04f+.51f*age,.09f);
            bubble.localScale=Vector3.one*((second ? .1f : .14f)*Mathf.Sin(Mathf.PI*age));
        }

        internal void Interrupt()
        {
            var actor=Gestures.Owner;
            if (actor==null) return;
            Gestures.Cancel();
            actor.Render(lastStep,lastFraction);
        }

        public void Reset()
        {
            Gestures.Reset();
            approach=-1;
            villageTime=-1;
            bubble.gameObject.SetActive(false);
            ShotTarget=-1;
            lastShot=-100;
            lastStep=-1;
            prior=null;
            tail=0;
            effects.Reset();
            foreach (var actor in workers) actor.Reset();
            foreach (var actor in enemies) actor.Reset();
            foreach (var item in sites.Values) Release(item);
            sites.Clear();
        }

        public void Sites(ConstructionSnapshot board, LastGap map, Construction live)
        {
            Gate.SetActive(live.IsWall(Gap));
            Upgrade.SetActive(live.TowerUpgraded);
            for (int i=0;i<board.Sections.Length;i++)
            {
                var job=board.Sections[i];
                sites.TryGetValue(i,out var old);
                if (job.Order.Kind==WorkKind.Support && job.State==WorkState.Done && !job.Removed)
                {
                    int high=job.Order.Cell, low=job.Order.Foot;
                    if (!old || old.name!="Wall")
                    {
                        if (old) Release(old);
                        sites[i]=old=Place("Wall",high,Math.Abs(high-low)==1 ? 90 : 0);
                        old.transform.localScale=Vector3.Scale(old.transform.localScale,new Vector3(.5f,1,.4f));
                    }
                    var a=Point(high,map);
                    var b=Point(low,map);
                    old.transform.position=new Vector3((a.x+b.x)/2,b.y,(a.z+b.z)/2);
                    var scale=old.transform.localScale;
                    scale.y=Gate.transform.localScale.y*Mathf.Max(.28f,a.y-b.y+(job.Remnant ? 0 : .22f))/wallHeight;
                    old.transform.localScale=scale;
                    continue;
                }
                bool tower=job.Order.Kind is WorkKind.TowerUpgrade or WorkKind.Repair;
                bool wall=job.State==WorkState.Done && job.Order.Kind==WorkKind.Wall && job.Order.Cell!=Gap;
                string stage=wall ? "Wall" : job.State==WorkState.Cancelled || job.State==WorkState.Done ? null :
                    job.Progress==0 ? "Stake" : job.Progress*3<job.Order.WorkSteps ? "Logs" : "Scaffold";
                if (old && old.name==stage) continue;
                if (old) { Release(old); sites.Remove(i); }
                if (stage==null) continue;
                var model=Place(stage,job.Order.Cell,tower ? 180 : 90,stage is "Stake" or "Wall" ? 1 : .65f);
                if (wall) model.transform.localScale=Vector3.Scale(model.transform.localScale,new Vector3(.5f,1,1));
                model.transform.position=Point(job.Order.Cell,map)+(tower ? Vector3.back*.87f : Vector3.zero);
                sites.Add(i,model);
            }
        }

        // A confirmed tick changes anchors and events. Render frames only sample the visual children.
        public void Pose(ConstructionSnapshot board, GameSimulation game, LastGap map, int shot)
        {
            if (lastStep==game.Step) return;
            // The first pose after loading is a snapshot, not an event.
            bool continuous=lastStep>=0 && game.Step==lastStep+1;
            lastStep=game.Step;
            if (!continuous)
            {
                effects.Reset();
                lastShot=-100;
                Gestures.Reset();
                approach=-1;
                foreach (var actor in workers) actor.Reset();
                shot=-1;
            }
            else
            {
                for (int i=0;i<board.Sections.Length;i++)
                {
                    var job=board.Sections[i];
                    if (job.State!=WorkState.Done || i<prior.Sections.Length && prior.Sections[i].State==WorkState.Done)
                        continue;
                    if (job.Order.Kind==WorkKind.Wall)
                        effects.Emit(MissionEffects.Kind.Board,lastStep,Point(job.Order.Cell,map)+Vector3.up*wallHeight);
                    else if (job.Order.Kind==WorkKind.TowerUpgrade)
                        effects.Emit(MissionEffects.Kind.Board,lastStep,Upgrade.transform.parent.position);
                }
            }
            var live=game.Construction;
            var units=game.Mission?.Capture().Attackers;
            if (continuous && Attackers?.Length==1 && units?.Length==3)
                (enemies[0],enemies[2])=(enemies[2],enemies[0]);
            Attackers=units;
            bool blocked=!continuous || shot>=0 || SuppressGestures() || game.Mission?.Finished==true ||
                game.Mission is { Phase:MissionPhase.Attack } wave && wave.PhaseStart==lastStep ||
                board.Sections.Length!=prior.Sections.Length;
            if (units!=null)
                for (int i=0;i<units.Length;i++)
                    blocked |= units[i].Struck && enemies[i].Approaching;
            Gestures.Tick(lastStep,blocked);
            prior=board;
            bool flooded=live.CrossingState!=Crossing.Dry;
            Vector3 Surface(int cell) => Point(cell, flooded && cell==Gap ? null : map);
            MissionActor wipe=null,doze=null,tap=null;
            for (int i=0;i<workers.Length;i++)
            {
                var actor=workers[i];
                var w=board.Workers[i];
                var pos=Surface(w.Cell);
                var facing=Vector3.zero;
                var action=Motion.Idle;
                float progress=0;
                if (w.Section>=0 || w.NextCell>=0)
                {
                    var job=w.Section>=0 ? board.Sections[w.Section] : null;
                    // NextCell is cleared on arrival. The visible last part of the
                    // edge still needs a running stride, including at a corner.
                    action=Motion.Run;
                    if (w.NextCell>=0)
                    {
                        facing=Surface(w.NextCell)-pos;
                        int cost=w.EdgeCost>0 ? w.EdgeCost : Math.Max(1,live.ExitCost(w.Cell,w.NextCell));
                        progress=Mathf.Clamp01(1-w.TravelLeft/(float)cost);
                        pos+=facing*progress;
                    }
                    else if (job.State==WorkState.Working &&
                        Math.Abs(job.Order.Cell-w.Cell) is 1 or Width)
                    {
                        facing=Surface(job.Order.Cell)-pos;
                        action=job.Order.Kind is WorkKind.Trench or WorkKind.Terrain ? Motion.Dig : Motion.Hammer;
                    }
                }
                bool done=actor.Section>=0 && actor.Section<board.Sections.Length &&
                    board.Sections[actor.Section].State==WorkState.Done;
                if (w.Section>=0 && Gestures.Owner==actor) Gestures.Cancel();
                bool free=done && w.Section<0 && actor.Working;
                bool hammer=free && actor.Hammering;
                if (free) wipe??=actor;
                actor.Assign(w.Section,done,game.Step);
                if (actor.SleepDue(game.Step)) doze??=actor;
                actor.Move(pos,facing,action,progress,ice:flooded && (w.Cell==Gap || w.NextCell==Gap));
                if (hammer && !blocked && tap==null && live.TowerUpgraded && lastStep-lastShot>=4 &&
                    actor.CanTap(Upgrade.transform,lastStep)) tap=actor;
                if (continuous) actor.Contact(lastStep,effects);
            }
            // Both workers can finish one section together. Roll only once for the occasion.
            if (!blocked && (wipe!=null || doze!=null) &&
                !Array.Exists(board.Sections,s=>s.State is WorkState.Waiting or WorkState.Walking or WorkState.Working))
            {
                // A tap replaces the wipe, so there is still just one draw per finish.
                if (tap!=null)
                {
                    Gestures.Offer(Gesture.Tap,tap,lastStep,MissionActor.TapTicks);
                    if (Gestures.Owner==tap) tap.SkipLift();
                }
                else if (wipe!=null)
                {
                    Gestures.Offer(Gesture.Wipe,wipe,lastStep,MissionActor.FinishTicks);
                    if (Gestures.Owner==wipe) wipe.SkipLift();
                }
                if (doze!=null) Gestures.Offer(Gesture.Doze,doze,lastStep,24);
            }

            if (shot>=0) { ShotTarget=shot; lastShot=game.Step; }
            if (game.Step-lastShot>=2) ShotTarget=-1;
            for (int i=0;i<enemies.Length;i++)
            {
                var actor=enemies[i];
                if (units==null || i>=units.Length || !(units[i].OnMap || i==ShotTarget || units[i].Struck && actor.Approaching))
                {
                    if (Gestures.Owner==actor) Gestures.Cancel();
                    if (i==1) approach=-1;
                    actor.Reset();
                    continue;
                }
                var a=units[i];
                var pos=Surface(a.Cell);
                bool onWall=i==1 && live.IsWall(a.Cell);
                var facing=Vector3.zero;
                float progress=0;
                bool entering=i==1 && a.NextCell>=0 && live.IsWall(a.NextCell);
                if (a.NextCell>=0)
                {
                    facing=Surface(a.NextCell)-pos;
                    int cost=a.EdgeCost>0 ? a.EdgeCost : live.ExitCost(a.Cell,a.NextCell);
                    // The ordinary map excludes permanent walls. Climbers can cross them.
                    if (cost<0) cost=(Road(a.NextCell) ? 10 : 24)+Math.Abs(map.Height(a.Cell)-map.Height(a.NextCell));
                    progress=Mathf.Clamp01(a.TravelSpent/(float)cost);
                    pos+=facing*progress;
                }
                float height=onWall ? 1-progress : entering ? progress : 0;
                if (i==1)
                {
                    // The climb clip already owns the first rising tick. Look up only on
                    // the final approach edge, rechecking the live route until arrival.
                    int landing=a.NextCell<0 ? a.Cell : a.NextCell;
                    int beyond=game.Mission.NextCell(landing,AttackerKind.Climber);
                    bool wall=a.Active && !onWall && !entering && beyond>=0 && live.IsWall(beyond);
                    if (approach!=landing || !wall)
                    {
                        if (Gestures.Owner==actor) Gestures.Cancel();
                        approach=-1;
                    }
                    if (wall && a.NextCell>=0 && approach<0)
                    {
                        approach=landing;
                        if (!blocked && a.TravelSpent==2) Gestures.Offer(Gesture.Measure,actor,lastStep,5);
                    }
                }
                actor.Move(pos,facing,Motion.Walk,progress,height*wallHeight,
                    flooded && (a.Cell==Gap || a.NextCell==Gap),
                    a.Cell==Goal ? 1 : a.NextCell==Goal ? progress : 0);
                if (continuous && a.Struck && actor.Approaching)
                    effects.Emit(MissionEffects.Kind.Strike,lastStep,Surface(Goal)+Vector3.up+.32f*(i==0 ? Vector3.back : Vector3.forward));
                actor.Striking=a.Struck;
                actor.Approaching=a.Active && a.Cell==Goal;
                if (shot==i)
                {
                    actor.Hit(game.Step);
                    actor.Render(lastStep,0);
                    effects.Emit(MissionEffects.Kind.Bolt,lastStep,actor.Position+Vector3.up*.6f);
                }
            }
        }

        public void Render(float fraction)
        {
            if (lastStep<0) return;
            lastFraction=fraction;
            void Sample(MissionActor actor)
            {
                if (actor==Gestures.Owner) actor.Render(lastStep,fraction,Gestures.Active,Gestures.Phase(lastStep,fraction));
                else actor.Render(lastStep,fraction);
            }
            foreach (var actor in workers) Sample(actor);
            foreach (var actor in enemies) Sample(actor);
            effects.Render(lastStep,fraction+tail);
        }

        // Let the final hit expire after the game clock has stopped.
        internal void FinishEffects(TimeSpan elapsed)
        {
            if (tail>=4) return;
            tail=Mathf.Min(4,tail+(float)(elapsed.TotalSeconds/SimulationTime.StepDuration.TotalSeconds));
            effects.Render(lastStep,1+tail);
        }

        private void Release(GameObject obj)
        {
            if (!obj) return;
            Silhouettes.Remove(obj);
            obj.SetActive(false);
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        public void Dispose()
        {
            effects.Dispose();
            Release(root);
            if (Application.isPlaying) Object.Destroy(foam);
            else Object.DestroyImmediate(foam);
        }
    }
}
