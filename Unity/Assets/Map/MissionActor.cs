using System.Linq;
using UnityEngine;
using Motion = Grimbel.Map.GrimbelActor.Action;

namespace Grimbel.Map
{
    // One anchor per simulation unit. Only the child model is interpolated, posed and grounded.
    internal sealed partial class MissionActor
    {
        public readonly GrimbelActor Actor;
        public Vector3 Position => model.position;
        public int Section { get; private set; }
        public bool Approaching { get; set; }
        public bool Striking { get; set; }
        readonly Transform anchor, model, hips, spine, head, arm;
        readonly Leg left, right;
        readonly int index;
        readonly bool worker;
        Vector3 from, to;
        Quaternion start, end;
        float climbFrom, climbTo, leapFrom, leapTo, distance, travel;
        Motion action;
        bool ice;
        long finished, hit, sleepy;
        internal const int FinishTicks=7;
        internal bool Working => action is Motion.Dig or Motion.Hammer;
        internal bool SleepDue(long step) => step==sleepy;
        internal void SkipLift() => finished=-100;

        public MissionActor(GameObject instance, int index)
        {
            this.index=index;
            Actor=instance.GetComponent<GrimbelActor>();
            worker=Actor.hammer!=null;
            model=instance.transform;
            anchor=new GameObject(instance.name+" anchor").transform;
            anchor.SetParent(model.parent,false);
            model.SetParent(anchor,false);
            Actor.Sample(Motion.Idle,0);
            skin=Actor.GetComponentInChildren<SkinnedMeshRenderer>();
            var bones=skin.bones;
            Transform Bone(string name) => bones.Single(b=>b.name=="mixamorig:"+name);
            hips=Bone("Hips");
            spine=Bone("Spine");
            head=Bone("Head");
            arm=Bone("RightArm");
            hand=Bone("RightHand");
            otherHand=Bone("LeftHand");
            left=new Leg(Bone("LeftFoot"),model);
            right=new Leg(Bone("RightFoot"),model);
            Reset();
        }

        public void Reset()
        {
            if (Actor.gameObject.activeSelf) Actor.gameObject.SetActive(false);
            ClearExpression();
            finished=hit=sleepy=-100;
            Section=-1;
            Approaching=Striking=false;
        }

        public void Hit(long step) => hit=step;

        public void Assign(int section, bool done, long step)
        {
            if (section>=0) finished=sleepy=-100;
            else if (done)
            {
                finished=step;
                if (action==Motion.Dig) sleepy=step+6*Grimbel.Simulation.SimulationTime.StepsPerSecond;
            }
            Section=section;
        }

        public void Move(Vector3 position, Vector3 facing, Motion next, float progress, float height=0, bool ice=false, float leap=0)
        {
            this.ice=ice;
            bool first=!Actor.gameObject.activeSelf;
            if (first) Actor.gameObject.SetActive(true);
            from=to;
            start=end;
            climbFrom=climbTo;
            climbTo=height;
            leapFrom=leapTo;
            leapTo=leap;
            if (!first && worker && anchor.position!=position && (next is Motion.Hammer or Motion.Dig))
            {
                next=Motion.Run;
                facing=position-anchor.position;
            }
            anchor.position=position;

            // Pilot FBX faces local -X. Keep the last heading on cell boundaries and at rest.
            facing.y=0;
            if (facing.sqrMagnitude>.001f || first)
            {
                if (facing.sqrMagnitude<.001f) facing=worker ? Vector3.back : Vector3.right;
                end=Quaternion.LookRotation(Vector3.Cross(Vector3.up,facing));
            }
            var lane=worker ? end*Vector3.forward*.4f : Vector3.forward*.23f;
            to=position+lane*(index==0 ? -1 : 1);
            if (next is Motion.Hammer or Motion.Dig)
                to+=end*(Vector3.left*.18f-Vector3.forward*.12f);
            if (first)
            {
                from=to;
                start=end;
                climbFrom=climbTo;
                leapFrom=leapTo;
                distance=progress;
            }
            var delta=to-from;
            delta.y=0;
            travel=delta.magnitude;
            distance=Mathf.Repeat(distance+travel,1);
            action=next;
            if ((next is Motion.Run or Motion.Walk) && travel<.001f && facing==Vector3.zero)
                action=Motion.Idle;
        }

        // Wind up, accelerate to the bottom of the baked arc, then spend most of
        // the cycle following through and recovering. Contact is at 3/8 of a cycle.
        int SwingTick(long step) => (int)((step+index*4)%8);

        public void Contact(long step,MissionEffects effects)
        {
            if (SwingTick(step)!=3 || action is not (Motion.Hammer or Motion.Dig)) return;
            // Pose the actual tool even if the frame spans several simulation ticks.
            Render(step,0);
            bool dig=action==Motion.Dig;
            var tip=(dig ? Actor.shovel : Actor.hammer).transform.TransformPoint(Vector3.up*(dig ? .64f : .36f));
            tip.y=Mathf.Max(tip.y,model.position.y+.06f);
            effects.Emit(dig ? MissionEffects.Kind.Earth : MissionEffects.Kind.Wood,step,tip);
        }

        static float Swing(float phase)
        {
            if (phase<.2f) return 0;
            if (phase<.375f) return .5f*Mathf.Pow((phase-.2f)/.175f,2);
            return Mathf.SmoothStep(.5f,1,(phase-.375f)/.625f);
        }

        public void Render(long step, float fraction,Gesture gesture=Gesture.None,float phaseTime=0)
        {
            if (!Actor.gameObject.activeSelf) return;
            ClearExpression();
            var rotation=Quaternion.Slerp(start,end,Mathf.SmoothStep(0,1,fraction));
            var pos=Vector3.Lerp(from,to,fraction);
            float rise=Mathf.Lerp(climbFrom,climbTo,fraction);
            bool climbing=climbFrom>0 || climbTo>0;
            if (!climbing && !ice) pos.y=Floor(pos,out _);
            // The one-metre lip of the kit cauldron is scaled by 2/2.4.
            // Land on the near rim as the unit reaches the goal. The anchor stays on the road.
            float leap=Mathf.Lerp(leapFrom,leapTo,fraction);
            if (leap>0)
            {
                pos+=rotation*Vector3.right*(.43f*leap);
                pos.y+=leap*(2f/2.4f+1.55f*(1-leap));
            }
            model.SetPositionAndRotation(pos+Vector3.up*rise,rotation);
            float stride=Mathf.Repeat(distance-travel*(1-fraction)+index*.37f,1);
            bool walking=action is Motion.Run or Motion.Walk;
            float sinceHit=step-hit+fraction;
            if (sinceHit<2)
                Actor.Sample(Motion.Hurt,.12f+.88f*sinceHit/2);
            else if (climbing)
                Actor.Sample(Motion.Climb,Mathf.Repeat(rise*1.35f+index*.37f,1));
            else if (walking)
                Actor.Sample(action,stride);
            else if (action is Motion.Dig or Motion.Hammer)
                Actor.Sample(action,Swing((SwingTick(step)+fraction)/8));
            else
                Actor.Sample(Motion.Idle,Mathf.Repeat((step%20+fraction)/20+index*.37f,1));

            var side=-model.forward;
            if (action is Motion.Hammer or Motion.Dig)
            {
                float phase=(SwingTick(step)+fraction)/8;
                float windup=Mathf.Sin(Mathf.PI*Mathf.Clamp01(phase/.32f));
                float contact=Mathf.Sin(Mathf.PI*Mathf.Clamp01((phase-.25f)/.25f));
                arm.Rotate(side,24*windup+(action==Motion.Dig ? 18*contact : 0),Space.World);
                spine.Rotate(side,9*windup-5*contact,Space.World);
            }
            if (step-finished<FinishTicks)
            {
                float lift=Mathf.Sin(Mathf.PI*(step-finished+fraction)/FinishTicks);
                spine.Rotate(side,18*lift,Space.World);
                head.Rotate(side,12*lift,Space.World);
                arm.Rotate(side,75*lift,Space.World);
            }
            if (leap>0)
            {
                float strike=Striking ? 1 : Approaching ? fraction : 0;
                spine.Rotate(side,leap*16-54*strike,Space.World);
                arm.Rotate(side,leap*125-83*strike,Space.World);
                return;
            }
            if (climbing) return;
            if (!worker && walking && sinceHit>=2)
            {
                // Stooped, quick climber versus the upright, heavy guard.
                float swing=Mathf.Sin(stride*2*Mathf.PI);
                spine.Rotate(side,index==1 ? -24 : 5,Space.World);
                arm.Rotate(side,(index==1 ? 36 : 17)*swing,Space.World);
            }
            // Lower the pelvis only as much as the lower foothold requires.
            float drop=Mathf.Max(left.Target(model,stride,walking,action==Motion.Run,ice),
                right.Target(model,Mathf.Repeat(stride+.5f,1),walking,action==Motion.Run,ice));
            hips.position-=Vector3.up*Mathf.Clamp(drop,0,.18f);
            left.Solve(model);
            right.Solve(model);
            if (gesture!=Gesture.None && sinceHit>=2) PoseGesture(gesture,phaseTime);
        }

        static float Floor(Vector3 point,out Vector3 normal)
        {
            if (Physics.Raycast(point+Vector3.up*4,Vector3.down,out var hit,9,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {
                normal=hit.normal;
                return hit.point.y;
            }
            normal=Vector3.up;
            return point.y;
        }

        // Solve the thigh and shin analytically, preserving both bone lengths. During
        // stance the ankle moves backwards by exactly the distance travelled.
        sealed class Leg
        {
            readonly Transform thigh, shin, foot;
            readonly Vector3 rest;
            readonly Quaternion flat;
            readonly float upper, lower;
            Vector3 target, normal;

            public Leg(Transform foot,Transform model)
            {
                this.foot=foot;
                shin=foot.parent;
                thigh=shin.parent;
                rest=model.InverseTransformPoint(foot.position);
                flat=Quaternion.Inverse(model.rotation)*foot.rotation;
                upper=Vector3.Distance(thigh.position,shin.position);
                lower=Vector3.Distance(shin.position,foot.position);
            }

            public float Target(Transform model,float phase,bool walking,bool run,bool ice)
            {
                target=model.TransformPoint(rest);
                float lift=0;
                if (walking)
                {
                    float stance=run ? .28f : .38f;
                    float swing=Mathf.InverseLerp(stance,1,phase);
                    float offset=stance*.5f-phase+Mathf.SmoothStep(0,1,swing);
                    target-=model.right*(offset+rest.x*model.lossyScale.x);
                    lift=(run ? .14f : .09f)*Mathf.Sin(Mathf.PI*swing);
                }
                float above=target.y-model.position.y;
                target.y=model.position.y;
                normal=Vector3.up;
                target.y=(ice ? target.y : Floor(target,out normal))+above+lift;
                var delta=thigh.position-target;
                float length=upper+lower-.001f;
                return delta.y-Mathf.Sqrt(Mathf.Max(0,length*length-delta.x*delta.x-delta.z*delta.z));
            }

            public void Solve(Transform model)
            {
                var axis=target-thigh.position;
                float reach=Mathf.Clamp(axis.magnitude,Mathf.Abs(upper-lower)+.001f,upper+lower-.0001f);
                axis.Normalize();
                float along=(upper*upper-lower*lower+reach*reach)/(2*reach);
                var bend=Vector3.ProjectOnPlane(-model.right,axis).normalized;
                var knee=axis*along+bend*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
                thigh.rotation=Quaternion.FromToRotation(shin.position-thigh.position,knee)*thigh.rotation;
                shin.rotation=Quaternion.FromToRotation(foot.position-shin.position,axis*reach-knee)*shin.rotation;
                foot.rotation=Quaternion.RotateTowards(Quaternion.identity,
                    Quaternion.FromToRotation(Vector3.up,normal),35)*model.rotation*flat;
            }
        }
    }
}
