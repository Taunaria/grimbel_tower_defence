using UnityEngine;
using Grimbel.Map;
using static UnityEngine.Mathf;

namespace ShoreProbe
{
    // Local +X is forward. As in MissionActor, stride follows travelled metres
    // and each stance cancels root travel. No simulation clock or random input.
    public sealed class Courier
    {
        readonly Transform root, body, head, scarf, pack, cart, axle;
        readonly Transform[] tail=new Transform[9];
        readonly Transform[] upper=new Transform[4], lower=new Transform[4];
        readonly float offset;
        readonly Spray spray;
        bool wet;
        float shakeStart;
        public bool LateDrop => spray.Late;
        public Vector3 DropPosition => spray.DropPosition;
        public readonly Transform[] Pads=new Transform[4];
        public readonly bool[] Planted=new bool[4];
        public Vector3 Nose => head.position;
        public Vector3 Tip => tail[^1].position;
        public Vector3 Hip { get; private set; }
        public float Swim { get; private set; }
        public int Drops => spray.Visible;
        public int Waves => spray.Waves;
        public int Contacts => spray.Contacts;
        public Vector3 LastContact => spray.LastContact;
        public float Phase { get; private set; }

        internal Courier(ShoreStage stage,int index,bool bridge)
        {
            offset=.37f*index;
            root=new GameObject(bridge ? "Karren · Brücke" : "Brief · Uferläufer "+index).transform;
            root.SetParent(stage.Root,false);
            Color teal=new(.009f,.35f,.34f), dark=new(.005f,.096f,.11f), gold=new(1,.56f,.034f),
                red=new(.85f,.045f,.012f), leather=new(.32f,.084f,.018f), ink=new(.011f,.006f,.004f);
            Transform Ball(string name,Color c) => stage.Part(root,name,c,default,Vector3.one);
            body=Ball("Rumpf",teal);
            head=Ball("Kopf",teal);
            head.localScale=new(.64f,.48f,.65f);
            stage.Part(head,"Kehle",gold,new(.12f,-.2f,0),new(.88f,.54f,.91f));
            stage.Part(head,"Mund",dark,new(.39f,-.068f,0),new(.29f,.07f,.67f));
            for (int sign=-1;sign<=1;sign+=2)
            {
                stage.Part(head,"Auge",gold,new(.16f,.21f,sign*.36f),new(.35f,.47f,.36f));
                stage.Part(head,"Pupille",ink,new(.24f,.24f,sign*.43f),new(.25f,.37f,.26f));
                stage.Part(head,"Glanz",Color.white,new(.3f,.33f,sign*.51f),Vector3.one*.092f);
                for (int j=0;j<3;j++)
                    stage.Part(head,"Fleck",gold,new(-.06f-j*.12f,.45f-j*.08f,sign*.18f),
                        new(.11f,.095f,.13f));
            }
            scarf=Ball("Halstuch",red);
            scarf.localScale=new(.26f,.48f,.64f);
            if (!bridge)
            {
                pack=stage.Part(root,"Posttasche",leather,default,new(.35f,.17f,.49f),"Cube");
                stage.Part(pack,"Brief",new(1,.86f,.52f),new(0,.52f,0),new(.72f,.08f,.8f),"Cube");
                stage.Part(pack,"Siegel",red,new(0,.59f,0),new(.22f,.17f,.17f));
            }
            else
            {
                cart=stage.Part(root,"Karren",leather,default,new(.93f,.34f,.76f),"Cube");
                stage.Part(cart,"Fracht",gold,new(0,.64f,0),new(.75f,.39f,.8f),"Cube");
                axle=new GameObject("Achse").transform;
                axle.SetParent(root,false);
                foreach (int side in new[]{-1,1})
                {
                    stage.Part(cart,"Holm",leather,new(-.69f,.2f,side*.4f),new(.68f,.18f,.08f),"Cube");
                    stage.Part(axle,"Rad",ink,new(0,0,side*.42f),new(.54f,.54f,.09f));
                    stage.Part(axle,"Speiche",gold,new(0,0,side*.47f),new(.42f,.058f,.035f),"Cube");
                }
            }
            for (int k=0;k<tail.Length;k++)
            {
                tail[k]=Ball("Schwanz "+k,teal);
                if (k%2==0) stage.Part(tail[k],"Fleck",gold,new(0,.46f,0),new(.46f,.15f,.52f));
            }
            for (int k=0;k<4;k++)
            {
                upper[k]=Ball("Oberglied",teal);
                lower[k]=Ball("Unterglied",teal);
                Pads[k]=Ball(k<2 ? "Fuß" : "Hand",dark);
                Pads[k].localScale=new(.22f,.08f,.16f);
            }
            spray=new Spray(stage);
        }

        static void Link(Transform part,Vector3 a,Vector3 b,float width)
        {
            part.localPosition=(a+b)*.5f;
            part.localRotation=Quaternion.FromToRotation(Vector3.right,b-a);
            part.localScale=new(Vector3.Distance(a,b)+width*.65f,width,width);
        }

        static float Ease(float a,float b,float x) => SmoothStep(0,1,InverseLerp(a,b,x));

        // A damped lateral pulse travels from the collar to the free end.
        static float Ripple(float age)
        {
            float t=Clamp01(age/.52f);
            return Sin(PI*t)*Sin(4*PI*t);
        }

        internal void Pose(float x,float yaw,float lane,float distance,float time,bool ice,bool effects,bool reset,
                           GestureDirector<Courier> gestures,long gestureTick,bool reduced)
        {
            bool changed=Abs(DeltaAngle(root.eulerAngles.y,yaw))>.01f;
            root.SetPositionAndRotation(new(x,0,lane),Quaternion.Euler(0,yaw,0));
            float along=distance>=18 ? Abs(x) : x*root.right.x;
            bool river=!cart && !ice;
            float Floor(float dx)
            {
                if (cart) return ShoreStage.Deck;
                float y=ShoreStage.Ground(x+root.right.x*dx);
                return ice ? Max(0,y) : y;
            }
            float enter=river ? Ease(-4.48f,-3.04f,along) : 0;
            float exit=river ? Ease(3.05f,4.38f,along) : 0;
            Swim=enter-exit;
            // Turning on dry ground can sweep the projected x across both banks.
            // Only a continuous swim followed by a completed brace counts.
            if (reset || changed || !river || reduced)
            {
                wet=false;
                if (gestures.Owner==this) gestures.Cancel();
            }
            else if (Swim==1) wet=true;
            else if (wet && exit==1)
            {
                wet=false;
                gestures.Offer(Gesture.Shake,this,gestureTick,16);
                if (gestures.Owner==this) shakeStart=time;
            }
            float age=gestures.Owner==this ? time-shakeStart : -1;
            float shake=Ripple(age);
            float push=Sin(PI*enter), brace=Sin(PI*exit);
            Phase=Repeat(distance+offset,1);
            float beat=2*PI*(time*1.12f+offset);
            float hipY=Lerp(Floor(0)+.42f+.034f*Cos(4*PI*Phase),.048f+.013f*Cos(beat),Swim)
                       -.1f*push-.035f*brace;
            var hip=new Vector3(-.14f,hipY,0);
            Hip=root.TransformPoint(hip);
            var neck=new Vector3(.21f+.24f*Swim,hipY+.32f-.22f*Swim+.07f*brace,.17f*Ripple(age-.055f));
            Link(body,hip,neck,.46f);
            head.localPosition=neck+new Vector3(.16f,.13f-.09f*Swim,.039f*Swim*Sin(beat)+.19f*shake);
            head.localRotation=Quaternion.Euler(19*shake,-39*shake,0);
            scarf.localPosition=neck-new Vector3(.075f,.01f,0);
            scarf.localRotation=body.localRotation;
            if (pack)
            {
                pack.localPosition=(hip+neck)*.5f+body.localRotation*Vector3.up*.235f;
                pack.localRotation=body.localRotation;
            }
            if (cart)
            {
                cart.localPosition=new(1.38f,ShoreStage.Deck+.44f,0);
                axle.localPosition=new(1.38f,ShoreStage.Deck+.27f,0);
                axle.localRotation=Quaternion.Euler(0,0,-distance/.27f*Rad2Deg);
            }

            var end=hip;
            for (int k=0;k<tail.Length;k++)
            {
                float ripple=Ripple(age-.23f-.052f*k);
                float wave=Sin(beat-.55f*k)*Lerp(.16f,.69f,Swim)+.95f*ripple;
                var next=end+new Vector3(-.166f*Cos(wave),0,.166f*Sin(wave));
                next.y=Max(Floor(next.x)+.115f,hipY-.022f*k+.0018f*k*k+.013f*k*Swim);
                next.y+=.035f*k*Abs(ripple);
                Link(tail[k],end,next,.25f-.022f*k);
                end=next;
            }
            for (int k=0;k<4;k++)
            {
                bool hand=k>=2;
                int side=k%2==0 ? -1 : 1;
                float phase=Repeat(Phase+(k==0 || k==3 ? 0 : .5f),1);
                float swing=InverseLerp(.5f,1,phase);
                float step=.25f-phase+SmoothStep(0,1,swing);
                var joint=(hand ? neck : hip)+new Vector3(0,-.045f,.15f*side);
                float dx=hand ? .27f-step*.57f : -.09f+step;
                float height=hand ? Floor(0)+.39f+.1f*step : Floor(dx)+.04f+.15f*Sin(PI*swing);
                var target=new Vector3(dx,height,side*(hand ? .31f : .25f));
                if (cart && hand) target=new(.46f,.51f+ShoreStage.Deck,side*.30f);
                // Fix the rear pads against the submerged slope for push-off.
                // Plant both hands at a fixed world point before raising the hips.
                float support=hand ? brace : push;
                float anchor=(hand ? 4.27f : -4.11f)-along;
                float weight=Ease(.25f,.82f,support);
                var folded=new Vector3(hand ? -.04f : -.66f,-.066f,side*.18f);
                target=Vector3.Lerp(target,folded,Swim);
                target=Vector3.Lerp(target,new(anchor,Floor(anchor)+.04f,side*.32f),weight);
                target.y=Max(target.y,Floor(target.x)+.04f);
                Planted[k]=weight>=1 || (!hand && phase<.5f && Swim==0 && weight==0);
                Pads[k].localPosition=target;
                var bend=new Vector3(hand ? -.095f : .12f,.066f,side*.12f)*(1-.8f*Swim);
                var elbow=(joint+target)*.5f+bend;
                Link(upper[k],joint,elbow,hand ? .116f : .18f);
                Link(lower[k],elbow,target,.113f);
            }
            spray.Sample(Pads,root,time,river && effects,reset,age,root.TransformPoint(end));
        }
    }
}
