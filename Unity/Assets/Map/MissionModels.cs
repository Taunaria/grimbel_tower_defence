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
        private readonly Dictionary<int,GameObject> sites = new();
        private readonly GrimbelActor[] workers = new GrimbelActor[2], enemies = new GrimbelActor[2];
        private readonly MaterialPropertyBlock tint = new();
        public GameObject Gate { get; }
        public GameObject Upgrade { get; }
        public int ShotTarget { get; private set; } = -1;
        public Vector3 Target => enemies[ShotTarget].transform.position;
        private long lastShot;

        public MissionModels()
        {
            var tower = Place("Watchtower",Tower,175,.82f);
            Upgrade = Place("Ballista",Tower);
            Upgrade.transform.SetParent(tower.transform.Find("Upgrade"),false);
            Upgrade.transform.localPosition = Vector3.zero;
            Upgrade.transform.localScale = Vector3.one;
            Place("Workshop",Construction.Home,205,.74f).transform.position += Vector3.forward*1.35f;
            Place("Cauldron",Goal,150);
            Place("Barrow",Cell(20,12),120);
            Place("Tree",Cell(19,13),32);
            Place("Tree",Cell(2,12),117);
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
            for (int i=0; i<2; i++)
            {
                workers[i]=Place("Worker",Construction.Home,0,1.3f).GetComponent<GrimbelActor>();
                enemies[i]=Place(i==0 ? "Walker" : "Climber",Entrance,0,1.22f).GetComponent<GrimbelActor>();
            }
            tint.SetFloat("_Blue",1);
            workers[1].GetComponentInChildren<SkinnedMeshRenderer>().SetPropertyBlock(tint);
        }

        public static Vector3 Point(int cell, LastGap map = null) =>
            new(cell%Width+.5f, map==null ? 1.5f : map.Height(cell)*.25f, cell/Width+.5f);

        private GameObject Place(string name, int cell, float yaw=0, float scale=1)
        {
            var model=Object.Instantiate(Resources.Load<GameObject>("Grimbel/"+name),root.transform,false);
            model.name=name;
            model.transform.localScale*=scale;
            model.transform.SetPositionAndRotation(Point(cell),Quaternion.Euler(0,yaw,0));
            return model;
        }

        public void Reset()
        {
            ShotTarget=-1;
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

        private static void Act(GrimbelActor actor, Vector3 position, Vector3 facing, Motion motion, float cycle)
        {
            facing.y=0;
            actor.transform.SetPositionAndRotation(position,Quaternion.LookRotation(
                facing.sqrMagnitude>.001f ? facing : Vector3.back));
            actor.Sample(motion,Mathf.Repeat(cycle,1));
        }

        public void Pose(ConstructionSnapshot board, GameSimulation game, LastGap map, int shot)
        {
            bool flooded = game.Construction.CrossingState != Crossing.Dry;
            Vector3 Surface(int cell) => Point(cell, flooded && cell == Gap ? null : map);
            float cycle=game.Step*.125f;
            for (int i=0;i<workers.Length;i++)
            {
                var w=board.Workers[i];
                var pos=Surface(w.Cell);
                var facing=Vector3.back;
                var action=Motion.Idle;
                if (w.Section>=0)
                {
                    var job=board.Sections[w.Section];
                    facing=Point(job.Order.Cell,map)-pos;
                    if (w.NextCell>=0)
                    {
                        facing=Surface(w.NextCell)-pos;
                        int cost=game.Construction.ExitCost(w.Cell,w.NextCell);
                        pos+=facing*Mathf.Clamp01(1-w.TravelLeft/(float)Math.Max(1,cost));
                        action=Motion.Walk;
                    }
                    else if (job.State==WorkState.Working && Mathf.Abs(facing.x)+Mathf.Abs(facing.z)<1.1f)
                        action=job.Order.Kind is WorkKind.Trench or WorkKind.Terrain ? Motion.Dig : Motion.Hammer;
                    else action=Motion.Walk;
                }
                var offset=Vector3.Cross(Vector3.up,facing.normalized)*(i==0 ? -.5f : .5f);
                Act(workers[i],pos+offset,facing,action,cycle+i*.4f);
            }
            if (shot>=0) { ShotTarget=shot; lastShot=game.Step; }
            if (game.Step-lastShot>=2) ShotTarget=-1;
            var units=game.Mission?.Capture().Attackers;
            for (int i=0;i<enemies.Length;i++)
            {
                bool active=units!=null && i<units.Length && (units[i].Active || i==ShotTarget);
                enemies[i].gameObject.SetActive(active);
                if (!active) continue;
                var a=units[i];
                var pos=Surface(a.Cell);
                bool climb=i==1 && game.Construction.IsWall(a.Cell);
                if (climb) pos.y+=1.3f;
                var facing=Vector3.right;
                if (a.NextCell>=0)
                {
                    var target=Surface(a.NextCell);
                    if (i==1 && game.Construction.IsWall(a.NextCell)) { climb=true; target.y+=1.3f; }
                    facing=target-pos;
                    int cost = flooded && i==0 ? game.Construction.ExitCost(a.Cell,a.NextCell)
                        : map.TravelCost(a.Cell,a.NextCell);
                    pos+=facing*Mathf.Clamp01(a.TravelSpent/(float)Math.Max(1,cost));
                }
                var motion=shot==i ? Motion.Hurt : climb ? Motion.Climb : Motion.Walk;
                Act(enemies[i],pos+Vector3.forward*(i==0 ? -.23f : .23f),facing,motion,cycle);
            }
        }

        private static void Release(GameObject obj)
        {
            if (!obj) return;
            obj.SetActive(false);
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        public void Dispose() => Release(root);
    }
}
