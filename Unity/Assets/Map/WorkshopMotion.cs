using System.Collections.Generic;
using Grimbel.Simulation;
using UnityEngine;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        const string MotionPref="LastGap.Workshop.ReduceMotion";
        internal bool Reduced=PlayerPrefs.GetInt(MotionPref,0)!=0;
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

        void DrawBuilder()
        {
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
            if (blink<=0 || blink>=.20f) return;
            float lid=Mathf.Clamp01(Mathf.Min(blink,.20f-blink)/.075f);
            Box(left,dock-47,176,154,Color.white).Pose(WorkshopImage.Layer.Lids,lid);
        }
    }
}
