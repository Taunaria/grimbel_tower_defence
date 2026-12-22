using System;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Map.Words;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        Action leaveVillage;
        bool villageWriteFailed;

        // Call from a registered menu control so MenuFlow retains the actual invoking focus.
        internal void OpenCampaignHome(MissionView view)
        {
            if (!view.CanUseSolo || capturing || !flow.Open) return;
            SoloArchive.Campaign village;
            try
            {
                if (view.LocalSaves.Active==null) { OpenSolo(view,MenuFlow.Page.Profiles); return; }
                village=new SoloArchive.Campaign(view.LocalSaves,h=>JsonUtility.ToJson(h),JsonUtility.FromJson<HomeVillage>);
            }
            catch (Exception ex) when (SoloArchive.FileError(ex) || ex is UnityException)
            {
                VillageError(false);
                return;
            }

            // The village has its own workshop. Suspend the caller through both HUD resets.
            var caller=flow;
            var parent=soloView;
            flow=new MenuFlow();
            leaveVillage=view.EnterVillage(village,()=>{
                flow=caller;
                soloView=parent;
                soloArchive=parent?.LocalSaves;
                leaveVillage=null;
            });
        }

        internal void VillageError(bool writing)
        {
            villageWriteFailed=writing;
            PushMenu(MenuFlow.Page.HomeError,"back");
        }

        void DrawVillageError()
        {
            float x=width/2-390,y=height/2-170;
            Paint(Art.Tafel,x,y,780,340);
            Paint(Art.Pergament,x+24,y+22,732,186);
            MenuText(new Rect(x+65,y+42,650,145),
                T(villageWriteFailed ? "home.write" : "home.read"),19,Ink);
            Control("back",new Rect(x+190,y+226,400,74),T("missionHud.back.esc"),BackMenu);
        }
    }

    public sealed partial class MissionView
    {
        SoloArchive.Campaign campaign;
        internal int VillageSeals => campaign?.SealCount ?? Coop.Current.Seals.Length;

        internal Action EnterVillage(SoloArchive.Campaign village,Action restoreMenu)
        {
            var mission=Game;
            var counters=(sequence,nextId,priority,elapsedTicks,walkingSteps,selected,pendingSelection);
            var cameraState=(angle,zoom);
#if GTD_G7
            Earth?.Hide();
#endif
            campaign=village;
            DisplayGame(village.Game);
            Application.wantsToQuit+=SaveVillage;

            void Return()
            {
                if (!SaveVillage()) return;
                Application.wantsToQuit-=SaveVillage;
                campaign=null;
                (angle,zoom)=cameraState;
                DisplayGame(mission);
                (sequence,nextId,priority,elapsedTicks,walkingSteps,selected,pendingSelection)=counters;
                if (mission.Paused && !mission.Mission.Finished && mission.Capture().Pending.Length>0) Preview();
                restoreMenu();
                Frame();
            }
            return Return;
        }

        bool SaveVillage()
        {
            try { campaign.Save(); return true; }
            catch (Exception ex) when (SoloArchive.FileError(ex) || ex is UnityException)
            {
                hud.VillageError(true);
                return false;
            }
        }

        // Use the same owner validation, reservations and pending-order projection as #763,
        // without opening a network session or giving a guest access to this archive.
        bool VillageOrder(CoopRequest request)
        {
            var result=CoopOrders.Submit(Game,null,CoopOrders.Host,request);
            if (result!=OrderResult.Accepted)
            {
                noticeText=()=>T(result==OrderResult.Insufficient ? "missionView.missing.materials" :
                    "missionView.site.occupied.or.unsuitable");
                return false;
            }
            models.Interrupt();
            Board=CoopOrders.Project(Game.Capture());
            if (request.Action==WorkAction.Add)
            {
                selected=Board.Sections.Last().Order.OrderId;
                hud.Builder.Offer(BuilderEvent.Build);
            }
            models.Sites(Board,land.Map,Game.Construction);
            return true;
        }
    }
}
