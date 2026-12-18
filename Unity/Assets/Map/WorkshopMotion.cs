using System.Collections.Generic;
using Grimbel.Simulation;
using UnityEngine;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        const string SpeechPref="LastGap.Workshop.Speech";
        internal bool Speech=PlayerPrefs.GetInt(SpeechPref,1)!=0;
        internal readonly BuilderReactions Builder=new();
        readonly Sprite[] poses=new Sprite[9];

        void LoadPoses()
        {
            var sheet=Resources.Load<Texture2D>("A2/Builder");
            if (!sheet || sheet.width!=1254 || sheet.height!=1254) return;
            // Keep A2 for idle and blink. The draft's second cell shifts both hands and helmet.
            for (int i=2;i<poses.Length;i++)
                poses[i]=Sprite.Create(sheet,new Rect(418*(i%3),418*(2-i/3),418,418),
                    Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        }

        void ToggleSpeech()
        {
            Speech=!Speech;
#if GRIMBEL_PLAYTEST
            if (TestTime.HasValue) return;
#endif
            PlayerPrefs.SetInt(SpeechPref,Speech ? 1 : 0);
            PlayerPrefs.Save();
        }

        internal void ForgetReactions()
        {
            Builder.Reset(Now);
            completedAt=double.NegativeInfinity;
        }

        bool connected;
        internal void Observe(GameSimulation game,CoopSession coop,bool warning)
        {
            bool online=coop==null || coop.Connected;
            if (online!=connected) ForgetReactions();
            connected=online;
            bool focused=Application.isFocused;
#if GRIMBEL_PLAYTEST
            if (TestTime.HasValue) focused=true;
#endif
            bool hidden=Modal || !focused || !online || game.IsHome && coop is { Host:false };
            bool ice=coop is { ThawStep:>0 } && game.Construction.CrossingState==Crossing.Ice;
            Builder.Frame(Now,game.Mission?.Phase,ice,warning,hidden,Speech && !game.IsHome);
            if (hidden) completedAt=double.NegativeInfinity;
        }

        const string MotionPref="LastGap.Workshop.ReduceMotion";
        internal bool Reduced=PlayerPrefs.GetInt(MotionPref,0)!=0;
        internal bool SuppressGestures => Reduced || Modal || Builder.Important;
#if GRIMBEL_PLAYTEST
        internal double? TestTime;
        double Now => TestTime ?? Time.unscaledTimeAsDouble;
#else
        double Now => Time.unscaledTimeAsDouble;
#endif
        double pressedAt,openedAt,completedAt,startedAt;
        int pressedSlot=-1;

        void ResetMotion()
        {
            pressedSlot=-1;
            startedAt=Now;
            completedAt=openedAt=double.NegativeInfinity;
        }

        void ToggleMotion()
        {
            Reduced=!Reduced;
            ResetMotion();
#if GRIMBEL_PLAYTEST
            if (TestTime.HasValue) return; // Do not change the player's preference during checks.
#endif
            PlayerPrefs.SetInt(MotionPref,Reduced ? 1 : 0);
            PlayerPrefs.Save();
        }

        void OpenBook()
        {
            book=true;
            openedAt=Now;
            pressedSlot=-1;
        }

        void TurnPage()
        {
            float t=(float)(Now-openedAt)/.32f;
            if (Reduced || t<=0 || t>=1) return;
            Box(left+176,dock+26,118,74,Color.white).Pose(WorkshopImage.Layer.Page,t);
        }

        // Only confirmed state can trigger a nod. A long trench is one job.
        internal void CheckCompletion(ConstructionSnapshot board,IReadOnlyList<int> completed)
        {
            for (int i=0;i<completed.Count;i++)
                if (CelebrateIfDone(board,completed[i])) return;
        }

        internal void CheckGuestCompletion(ConstructionSnapshot before,ConstructionSnapshot after)
        {
            for (int i=0;i<after.Sections.Length;i++)
                if (after.Sections[i].State==WorkState.Done &&
                    (i>=before.Sections.Length || before.Sections[i].State!=WorkState.Done) &&
                    CelebrateIfDone(after,i)) return;
        }

        bool CelebrateIfDone(ConstructionSnapshot board,int index)
        {
            int id=board.Sections[index].Order.OrderId;
            foreach (var other in board.Sections)
                if (other.Order.OrderId==id && other.State!=WorkState.Done) return false;
            completedAt=Now;
            return true;
        }

        // For each cell, project the half-extents of its top surface plus a gutter.
        // No additional hit area: clicks keep going to the world.
        void SpeechBubble(LastGap map)
        {
            if (Modal || Builder.Line==null) return;
            float x=left+2,y=dock-134;
            var origin=Project(Vector3.zero);
            var dx=Project(Vector3.right)-origin;
            var dz=Project(Vector3.forward)-origin;
            var dy=Project(Vector3.up)-origin;
            float mx=.5f*(Mathf.Abs(dx.x)+Mathf.Abs(dz.x))+8;
            float my=.5f*(Mathf.Abs(dx.y)+Mathf.Abs(dz.y))+8;
            var safe=new Rect(x-mx,y-my,224+2*mx,84+2*my);
            for (int i=0;i<LastGap.Count;i++)
            {
                var cell=MissionModels.Point(i,map);
                if (safe.Contains(origin+dx*cell.x+dy*cell.y+dz*cell.z)) return;
            }
            Box(x+91,y+62,16,16,Paper).rectTransform.localRotation=Quaternion.Euler(0,0,45);
            Paint(Art.Pergament,x,y,224,76);
            Label(x+14,y+11,196,Builder.Line,17,Ink,true,true);
            labels[texts-1].rectTransform.sizeDelta=new Vector2(196,54);
        }

        void DrawBuilder()
        {
            int pose=Reduced ? 0 : Builder.Pose;
            if (poses[pose])
            {
                // Register each 418 px square by the bench edge, including the raised
                // fists and the folded arms. Keep the existing 176 x 154 hit area.
                (float x,float y,float side)=pose switch {
                    2=>(6,-57,174), 3=>(-2,-55,170), 4=>(3,-55,170),
                    5=>(-1,-50,172), 6=>(-1,-50,182), 7=>(2,-57,174),
                    _=>(0,-48,181)
                };
                Box(left+x,dock+y,side,side,Color.white).sprite=poses[pose];
                return;
            }
            var portrait=Paint(Art.Baumeister,left,dock-47,176,154);
            if (Reduced) return;
            float age=(float)(Now-completedAt);
            if (age<.45f)
            {
                float nod=age<.18f ? Mathf.SmoothStep(0,1,age/.18f) : Mathf.SmoothStep(1,0,(age-.18f)/.27f);
                portrait.preserveAspect=false;
                portrait.Pose(WorkshopImage.Layer.Portrait,nod);
                return;
            }
            float blink=(float)((Now-startedAt)%8.7)-6;
            if (blink<=0 || blink>=.12f) return;
            float lid=Mathf.Clamp01(Mathf.Min(blink,.12f-blink)/.035f);
            Box(left,dock-47,176,154,Color.white).Pose(WorkshopImage.Layer.Lids,lid);
        }
    }
}
