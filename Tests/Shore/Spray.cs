using UnityEngine;
using static UnityEngine.Mathf;

namespace ShoreProbe
{
    // One three-drop burst and six pairs of tapering foam marks per courier.
    // Contacts are crossings of the pad's lower surface, including emergence.
    sealed class Spray
    {
        readonly Transform[] drops=new Transform[3], foam=new Transform[12];
        readonly Vector3[] previous=new Vector3[4];
        float emitted=-1;
        Vector3 release;
        public bool Late { get; private set; }
        public Vector3 DropPosition => drops[0].position;
        public int Contacts { get; private set; }
        public int Visible { get; private set; }
        public int Waves { get; private set; }
        public Vector3 LastContact { get; private set; }

        public Spray(ShoreStage stage)
        {
            foreach (var group in new[]{drops,foam})
                for (int i=0;i<group.Length;i++)
                    group[i]=stage.Part(stage.Root,group==drops ? "Tropfen" : "Kielspur",
                        new Color(.78f,1,1),default,Vector3.one);
        }

        public void Sample(Transform[] pads,Transform root,float time,bool active,bool reset,
                           float shakeAge,Vector3 tip)
        {
            Visible=Waves=0;
            if (reset || !active)
            {
                emitted=-1;
                Contacts=0;
                LastContact=default;
            }
            for (int i=0;i<pads.Length;i++)
            {
                var a=previous[i];
                var b=previous[i]=pads[i].position-Vector3.up*.04f;
                if (reset || !active || time-emitted<.33f || (a.y<0)==(b.y<0)) continue;
                var hit=Vector3.Lerp(a,b,InverseLerp(a.y,b.y,0));
                if (Abs(hit.x)>=ShoreStage.Bank-.04f) continue;
                LastContact=hit;
                emitted=time;
                Contacts++;
            }
            float age=time-emitted;
            for (int i=0;i<drops.Length;i++)
            {
                float u=age/(.22f+.043f*i);
                var p=LastContact+new Vector3((i-1)*.18f*u,1.22f*u*(1-u),(.38f-.32f*i)*u);
                bool show=active && emitted>=0 && u<1 && Abs(p.x)<ShoreStage.Bank-.04f;
                var drop=drops[i];
                drop.gameObject.SetActive(show);
                if (!show) continue;
                drop.position=p;
                drop.localScale=new Vector3(.079f,.13f,.079f)*(1-u*.58f);
                Visible++;
            }
            // The contact burst has long expired. Borrow its first drop, detach
            // once in world space and let it fall behind the moving tail.
            float flight=shakeAge-1.08f;
            bool falling=active && flight>=0 && flight<.37f;
            if (falling)
            {
                if (!Late) release=tip;
                var drop=drops[0];
                drop.gameObject.SetActive(true);
                drop.position=release+new Vector3(0,1.55f*flight-4.9f*flight*flight,-.88f*flight);
                drop.localScale=new Vector3(.14f,.22f,.14f)*(1-SmoothStep(0,1,InverseLerp(.28f,.37f,flight)));
                Visible++;
            }
            Late=falling;
            // A distance-based trail stays on the surface as the snout climbs out.
            for (int i=0;i<foam.Length;i++)
            {
                int side=i%2==0 ? -1 : 1;
                float t=(i/2)/5f;
                var p=root.TransformPoint(.76f-t*1.63f,.011f,side*(.21f+t*.61f));
                float amount=Clamp01((ShoreStage.Bank-.16f-Abs(p.x))*3)*(1-.74f*t);
                var mark=foam[i];
                bool show=active && amount>0;
                mark.gameObject.SetActive(show);
                if (!show) continue;
                mark.position=p;
                mark.rotation=root.rotation*Quaternion.Euler(0,side*21,0);
                mark.localScale=new(.39f*Min(1,amount*2),.019f,.093f*amount);
                Waves++;
            }
        }
    }
}
