using UnityEngine;

namespace Grimbel.Map
{
    internal sealed partial class MissionActor
    {
        readonly Transform hand,otherHand;
        readonly SkinnedMeshRenderer skin;
        readonly MaterialPropertyBlock expression=new();
        bool expressed;
        internal const int TapTicks=20;
        const int ContactTick=9;
        internal bool Hammering => action==GrimbelActor.Action.Hammer;
        Vector3 tapGrip;
        Quaternion tapRotation;

        // The rear end of the wooden stock and the steel face on the +X side
        // of the hammer are in kit coordinates (Tools/GrimbelSet/models.py).
        internal bool CanTap(Transform bow,long step)
        {
            var wood=bow.TransformPoint(0,.46f,-.78f);
            var front=bow.forward;
            if (Vector3.Dot(end*Vector3.left,front)<.94f || (wood-to).sqrMagnitude>2) return false;

            // Check the arm at contact, after the normal end-of-work lift.
            // Sampling a visual pose advances neither the clock nor any effects.
            Render(step+ContactTick-1,1);
            var tool=Actor.hammer.transform;
            tapRotation=Quaternion.LookRotation(Vector3.Cross(front,bow.up),bow.up);
            tapGrip=wood-tapRotation*Vector3.Scale(tool.lossyScale,new Vector3(.1525f,.36f,0));
            var reach=tapGrip-arm.position;
            float limit=Vector3.Distance(arm.position,hand.parent.position)+
                Vector3.Distance(hand.parent.position,hand.position);
            return Vector3.Dot(reach,front)>.12f && reach.magnitude<limit-.025f &&
                Mathf.Abs(Vector3.Dot(reach,model.forward))<.12f;
        }

        void ClearExpression()
        {
            if (!expressed) return;
            skin.GetPropertyBlock(expression);
            expression.SetVector("_EarBend",Vector4.zero);
            expression.SetVector("_Smudge",Vector4.zero);
            skin.SetPropertyBlock(expression);
            expressed=false;
        }

        // All offsets are from this frame's sampled pose. The feet, pelvis and anchor
        // have already been solved and are never targets of these movements.
        void PoseGesture(Gesture gesture,float t)
        {
            var front=-model.right;
            var across=model.forward;
            var up=Vector3.up;
            float Ease(float a,float b) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
            float Pulse(float a,float b,float c,float d) => Ease(a,b)*(1-Ease(c,d));
            if (gesture==Gesture.Tap)
            {
                // Inspect, draw back, touch once, recoil and give a deliberate nod.
                // The worker wears a continuous hood, without a separate helmet.
                float look=Pulse(0,.16f,.32f,.46f), nod=Pulse(.60f,.70f,.73f,.88f);
                head.Rotate(up,28*look,Space.World);
                head.Rotate(across,15*look+39*nod-10*Pulse(.50f,.57f,.60f,.68f),Space.World);
                spine.Rotate(across,10*look+13*nod,Space.World);
                float hold=Pulse(0,.24f,.68f,.95f);
                const float touch=(float)ContactTick/TapTicks;
                float back=1-Ease(.34f,touch)+.72f*Ease(touch,.55f);
                Actor.hammer.SetActive(true);
                var tool=Actor.hammer.transform;
                var restHand=hand.rotation;
                Reach(hand,tapGrip+(.09f*up-.08f*front)*back,across-up,hold);
                var target=Quaternion.AngleAxis(-32*back,across)*tapRotation;
                hand.rotation=Quaternion.Slerp(restHand,target*Quaternion.Inverse(tool.rotation)*hand.rotation,hold);
                return;
            }
            if (gesture==Gesture.Measure)
            {
                float look=Pulse(0,.27f,.32f,.55f), check=Pulse(.3f,.49f,.62f,.77f);
                float grab=Pulse(.55f,.84f,.87f,1);
                spine.Rotate(-across,26*look+12*check-8*grab,Space.World);
                head.Rotate(-across,34*look-17*check+38*grab,Space.World);
                head.Rotate(up,27*check,Space.World);
                Reach(hand,arm.position+front*.23f+across*.045f+up*(.04f+.21f*grab),
                    -up+across, Pulse(.18f,.46f,.92f,1));
                Reach(otherHand,otherHand.parent.parent.position+front*.18f+up*.22f,-up-across,grab);
                return;
            }

            var rest=head.rotation;
            skin.GetPropertyBlock(expression);
            if (gesture==Gesture.Wipe)
            {
                float wipe=Pulse(0,.23f,.48f,.64f), inspect=Pulse(.46f,.64f,.82f,1);
                float sweep=Ease(.22f,.51f);
                spine.Rotate(-across,-12*wipe+10*inspect,Space.World);
                head.Rotate(-across,-24*wipe-32*inspect,Space.World);
                head.Rotate(up,-38*inspect,Space.World);
                var brow=head.position+head.rotation*Quaternion.Inverse(rest)*(front*.205f+up*.254f);
                // Lift the near clavicle so the forearm can cross the brow without
                // stretching the short upper arm or disappearing behind the hood.
                var shoulder=otherHand.parent.parent;
                shoulder.parent.Rotate(model.right,38*wipe,Space.World);
                var sleeve=shoulder.position+front*.31f+up*.045f-across*.055f;
                Reach(otherHand,Vector3.Lerp(brow+across*Mathf.Lerp(.065f,-.19f,sweep),sleeve,Ease(.48f,.65f)),
                    -across+front*.45f,Pulse(0,.24f,.82f,1));
                // The dirty cuff leaves a second streak just as the hand drops.
                expression.SetVector("_Smudge",new Vector4(brow.x,brow.y,brow.z,
                    Pulse(0,.09f,.21f,.31f)+Pulse(.45f,.55f,.9f,1)));
            }
            else
            {
                float hold=Pulse(0,.15f,.88f,1), slump=Pulse(.14f,.61f,.63f,.71f);
                float snap=Pulse(.62f,.71f,.72f,.81f);
                float glance=Pulse(.69f,.76f,.79f,.84f)-Pulse(.8f,.86f,.91f,.99f);
                spine.Rotate(-across,-13*hold-20*slump+24*snap,Space.World);
                head.Rotate(-across,-28*slump+20*snap,Space.World);
                head.Rotate(up,49*glance,Space.World);
                var axis=head.rotation*Quaternion.Inverse(rest)*across;
                var pivot=head.position;
                expression.SetVector("_EarPivot",pivot);
                expression.SetVector("_EarBend",new Vector4(axis.x,axis.y,axis.z,
                    .108f*Pulse(.23f,.64f,.68f,.78f)-.03f*Pulse(.74f,.79f,.8f,.88f)));

                // The blade is .41 tool units below its grip. Plant it beside the
                // worker and lean both hands against the shaft, never emit a dig.
                Actor.shovel.SetActive(true);
                var tool=Actor.shovel.transform;
                var plant=model.position+front*.17f+across*.19f;
                plant.y=Floor(plant,out _);
                var down=(Vector3.down+across*.32f-front*.1f).normalized;
                var grip=plant-down*(.41f*tool.lossyScale.y);
                Reach(hand,grip,across-up,hold);
                Reach(otherHand,grip-down*.14f,-across-up,hold);
                hand.rotation=Quaternion.FromToRotation(tool.up,down)*hand.rotation;
            }
            skin.SetPropertyBlock(expression);
            expressed=true;
        }

        // Two-link arm solve, clamped to the rig's reach and blended from the clip.
        static void Reach(Transform wrist,Vector3 target,Vector3 pole,float weight)
        {
            var elbow=wrist.parent;
            var shoulder=elbow.parent;
            float upper=Vector3.Distance(shoulder.position,elbow.position);
            float lower=Vector3.Distance(elbow.position,wrist.position);
            var axis=target-shoulder.position;
            float length=Mathf.Clamp(axis.magnitude,Mathf.Abs(upper-lower)+.001f,upper+lower-.001f);
            axis.Normalize();
            float along=(upper*upper-lower*lower+length*length)/(2*length);
            var bend=Vector3.ProjectOnPlane(pole,axis).normalized;
            var offset=axis*along+bend*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
            var original=shoulder.localRotation;
            var flex=elbow.localRotation;
            shoulder.rotation=Quaternion.FromToRotation(elbow.position-shoulder.position,offset)*shoulder.rotation;
            elbow.rotation=Quaternion.FromToRotation(wrist.position-elbow.position,axis*length-offset)*elbow.rotation;
            shoulder.localRotation=Quaternion.Slerp(original,shoulder.localRotation,weight);
            elbow.localRotation=Quaternion.Slerp(flex,elbow.localRotation,weight);
        }
    }
}
