using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Grimbel.Map
{
    // One world-space mesh for all short-lived fragments. Only confirmed ticks
    // write to the ring. Sampling a frame never enqueues another effect.
    internal sealed class MissionEffects : IDisposable
    {
        public enum Kind { Earth, Wood, Board, Bolt, Strike }
        struct Burst
        {
            public Kind Kind;
            public long Step;
            public Vector3 At, Source;
        }

        internal readonly MissionAudio Audio;
        readonly Burst[] bursts = new Burst[12];
        int count, next;
        readonly Mesh mesh = new() { name="Bau und Treffer" };
        readonly MeshRenderer display, bow;
        readonly Transform weapon;
        readonly MaterialPropertyBlock tension = new();
        readonly List<Vector3> points = new(768);
        readonly List<Color> colors = new(768);
        readonly List<int> indices = new(3456);
        long fired;
        float heading;
        bool recoiling;
        static readonly Color Cream = new(1,.94f,.7f), Gold = new(1,.76f,.27f),
            Timber = new(.83f,.47f,.2f), Soil = new(.53f,.29f,.16f);

        public MissionEffects(Transform root, Transform upgrade)
        {
            if (Application.isPlaying) Audio=new MissionAudio(root);
            weapon=upgrade;
            bow=upgrade.GetComponentInChildren<MeshRenderer>();
            var obj=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
            obj.transform.SetParent(root,false);
            mesh.MarkDynamic();
            obj.GetComponent<MeshFilter>().sharedMesh=mesh;
            display=obj.GetComponent<MeshRenderer>();
            display.sharedMaterial=bow.sharedMaterial;
            display.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            Reset();
        }

        public void Reset()
        {
            Audio?.Reset();
            count=next=0;
            fired=-100;
            recoiling=false;
            heading=0;
            display.enabled=false;
            weapon.localPosition=Vector3.zero;
            weapon.localRotation=Quaternion.identity;
            bow.SetPropertyBlock(null);
        }

        public void Emit(Kind kind, long step, Vector3 at)
        {
            var burst=new Burst { Kind=kind, Step=step, At=at };
            if (kind==Kind.Bolt)
            {
                fired=step;
                recoiling=weapon.gameObject.activeSelf;
                var socket=weapon.parent;
                var aim=socket.InverseTransformPoint(at);
                heading=Mathf.Atan2(aim.x,aim.z)*Mathf.Rad2Deg;
                burst.Source=socket.TransformPoint(Vector3.up*(weapon.gameObject.activeSelf ? .64f : 0));
            }
            Audio?.Emit(kind,step,at,burst.Source,recoiling);
            bursts[next]=burst;
            next=(next+1)%bursts.Length;
            count=Math.Min(count+1,bursts.Length);
        }

        public void Render(long step,float fraction)
        {
            if (count==0) return;
            float since=step-fired+fraction;
            if (recoiling)
            {
                // The kit faces +Z. Release immediately, rebound and draw again
                // over the normal four-tick interval. Never anticipate another hit.
                recoiling=since<4;
                float kick=recoiling ? Mathf.Exp(-since*1.7f)*Mathf.Cos(since*3) : 0;
                weapon.localRotation=Quaternion.Euler(-10*kick,heading,0);
                weapon.localPosition=weapon.localRotation*Vector3.back*(.24f*kick);
                tension.SetFloat("_Release",1-Mathf.SmoothStep(0,1,(since-.55f)/3.35f));
                bow.SetPropertyBlock(tension);
            }
            points.Clear();
            indices.Clear();
            colors.Clear();
            for (int i=0;i<count;i++)
            {
                var b=bursts[i];
                float age=step-b.Step+fraction;
                if (age<0 || age>=4) continue;
                if (b.Kind==Kind.Bolt && age<1.6f) Bolt(b.Source,b.At,age/1.6f);
                if (b.Kind==Kind.Board)
                {
                    float lift=.44f*(1-Mathf.SmoothStep(0,1,age/1.2f));
                    Box(b.At+Vector3.up*(lift-.12f*Mathf.Min(age,1.2f)),Quaternion.Euler(lift*30,0,0),
                        new Vector3(.26f,.13f,.91f),Timber);
                }
                Scatter(b,age);
            }
            display.enabled=points.Count>0;
            if (!display.enabled)
            {
                if (since>=4) count=next=0;
                return;
            }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
        }

        void Bolt(Vector3 from,Vector3 to,float age)
        {
            var direction=(to-from).normalized;
            var rotation=Quaternion.LookRotation(direction);
            float length=Vector3.Distance(from,to)*(1-age);
            float width=.054f*(1-age);
            Box(to-direction*(length*.5f),rotation,new Vector3(width,width,length),Gold);
            Box(to-direction*.31f,rotation,new Vector3(width*1.8f,width*1.8f,.55f),Cream);
            Box(to-direction*.55f,rotation,new Vector3(width*3,width*1.4f,.16f),Timber);
        }

        void Scatter(Burst b,float age)
        {
            bool hit=b.Kind is Kind.Bolt or Kind.Strike;
            bool dust=b.Kind==Kind.Board;
            float t=dust ? (age-.85f)/3 : age/(hit ? 2.4f : 3.5f);
            if (t<0 || t>=1) return;
            int amount=hit || dust ? 6 : 4;
            for (int n=0;n<amount;n++)
            {
                float angle=n*360f/amount+(b.Step%17)*23;
                var outward=Quaternion.Euler(0,angle,0)*Vector3.forward;
                var color=hit ? (n%2==0 ? Cream : Gold) : dust ? new Color(.93f,.77f,.54f) :
                    b.Kind==Kind.Wood ? (n%2==0 ? Gold : Timber) : (n%2==0 ? Soil : Timber);
                float rise=hit ? .2f+(n%3-1)*.43f : dust ? .35f*t : (.42f+.08f*n)*4*t*(1-t);
                var pos=b.At+outward*((hit ? .3f : .07f)+t*.51f)+Vector3.up*rise;
                var spin=Quaternion.Euler(hit ? (n%3-1)*-35 : 60+t*320,angle,25);
                float size=(dust ? .21f : .125f)*(1-t*t);
                Box(pos,spin,new Vector3(size,size,size*(hit ? 2.1f : b.Kind==Kind.Wood ? 1.65f : 1)),color);
            }
        }

        static readonly int[] Faces={0,2,3,0,3,1,4,5,7,4,7,6,0,1,5,0,5,4,
            2,6,7,2,7,3,0,4,6,0,6,2,1,3,7,1,7,5};

        void Box(Vector3 center,Quaternion rotation,Vector3 size,Color color)
        {
            int start=points.Count;
            for (int i=0;i<8;i++)
            {
                var corner=new Vector3((i&1)-.5f,((i>>1)&1)-.5f,((i>>2)&1)-.5f);
                points.Add(center+rotation*Vector3.Scale(size,corner));
                colors.Add(color);
            }
            foreach (int i in Faces) indices.Add(start+i);
        }

        public void Dispose()
        {
            Audio?.Dispose();
            if (Application.isPlaying) Object.Destroy(mesh);
            else Object.DestroyImmediate(mesh);
        }
    }
}
