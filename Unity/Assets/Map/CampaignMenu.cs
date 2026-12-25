using System;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Map.Words;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        CampaignProgress campaignProgress;
        bool IsCampaignPage => flow.Top is MenuPage.Campaigns or MenuPage.Region or MenuPage.Briefing or MenuPage.Market;

        void OpenCampaignSelection()
        {
            PushMenu(MenuPage.Campaigns, CampaignProgress.Chapter, CampaignProgress.Chapter);
            RefreshCampaignProgress();
        }

        bool RefreshCampaignProgress()
        {
            if (flow.Top == MenuPage.Campaigns) campaignProgress = null;
            if (soloArchive.Active == null) return false;
            try
            {
                campaignProgress = soloArchive.ReadCampaignProgress();
                return true;
            }
            catch (Exception ex) when (SoloArchive.FileError(ex))
            {
                soloMessage = "campaign.readError";
                return false;
            }
        }

        void OpenRegion()
        {
            if (soloArchive.Active == null) { OpenProfiles(); return; }
            if (!RefreshCampaignProgress()) return;
            var mission = CampaignProgress.MissionAt(Math.Min(campaignProgress.Completed, 2));
            PushMenu(MenuPage.Region, mission, mission);
        }

        void OpenMarket()
        {
            try
            {
                soloArchive.VisitCampaignMarket();
                if (RefreshCampaignProgress()) PushMenu(MenuPage.Market, "back");
            }
            catch (Exception ex) when (SoloArchive.FileError(ex))
            {
                soloMessage = "campaign.writeError";
            }
        }

        void DrawCampaignPage(float x, float y)
        {
            switch (flow.Top)
            {
                case MenuPage.Campaigns: DrawCampaignSelection(x, y); break;
                case MenuPage.Region: DrawRegion(x, y); break;
                case MenuPage.Briefing: DrawBriefing(x, y); break;
                case MenuPage.Market: DrawMarket(x, y); break;
            }
        }

        void DrawCampaignSelection(float x, float y)
        {
            Control(CampaignProgress.Chapter, new Rect(x+49,y+158,399,86), T("campaign.chapter"), OpenRegion);
            MenuText(new Rect(x+68,y+275,365,136), T("campaign.future"), 20, Paper);
            Paint(Art.Pergament,x+480,y+126,643,382);
            if (!miefburg) miefburg = Illustration("Miefburg");
            Box(x+506,y+149,590,216,Color.white).sprite = miefburg;
            var profile = soloArchive.Active;
            if (profile == null)
                MenuText(new Rect(x+510,y+382,580,105), T("solo.choose"), 20, Ink);
            else
            {
                MenuText(new Rect(x+510,y+374,580,49), profile.Name, 23, Ink, true);
                if (campaignProgress != null)
                    MenuText(new Rect(x+510,y+428,580,53),
                        T("campaign.progress", ("count", campaignProgress.Completed)), 20, Ink);
            }
            Control("profiles",new Rect(x+372,y+578,326,74),T("solo.profiles"),
                OpenProfiles);
            Control("region",new Rect(x+741,y+578,377,74),T(profile==null ? "solo.profiles" : "campaign.toRegion"),OpenRegion,true);
        }

        static string MissionText(string mission, string field) =>
            T("campaign." + mission.Replace('-', '.') + "." + field);

        static Picture Landmark(int index) => index switch { 0 => Picture.Castle, 1 => Picture.Gap, _ => Picture.Tower };

        void DrawRegion(float x, float y)
        {
            var selectedMission = flow.Selection;
            Paint(Art.Pergament,x+42,y+126,695,380);
            Paint(Art.Pergament,x+752,y+126,368,380);
            MenuText(new Rect(x+66,y+133,642,62), T(campaignProgress.MillerPresent ? "campaign.millRunning" : "campaign.chapter"), 23, Ink, true);
            for (int i=0; i<3; i++)
            {
                string mission = CampaignProgress.MissionAt(i);
                float left = x+67+i*218, top = y+212+(i==1 ? -5 : 12);
                if (i<2) Paint(Art.Holz,left+166,top+40,64,16);
                PictureAt(Landmark(i), new Rect(left,top,192,94), Art.Bauplatz);
                var status = campaignProgress.IsCompleted(mission) ? "campaign.complete" :
                    campaignProgress.IsUnlocked(mission) ? "campaign.open" : "campaign.locked";
                Control(mission, new Rect(left,top+105,200,102), MissionText(mission,"name"),
                    ()=> { flow.Select(mission); soloMessage=null; }, selectionMark:false);
                if (!campaignProgress.IsUnlocked(mission))
                    Paint(Art.Gesperrt,left+148,top+55,38,38);
                else if (mission==selectedMission)
                    Paint(Art.Auswahl,left+148,top+55,38,38);
                MenuText(new Rect(left,top+227,200,46),T(status),16,Ink);
            }
            MenuText(new Rect(x+768,y+139,336,93),MissionText(selectedMission,"name"),23,Ink,true);
            MenuText(new Rect(x+770,y+237,332,135),MissionText(selectedMission,"goal"),19,Ink);
            MenuText(new Rect(x+770,y+378,332,111),MissionText(selectedMission,"reward"),19,Ink,true);
            if (campaignProgress.MillerPresent)
            {
                var visit = campaignProgress.MarketHint ? "campaign.flour" : "campaign.market";
                Control("market",new Rect(x+369,y+578,347,74),T(visit),OpenMarket);
            }
            if (campaignProgress.IsUnlocked(selectedMission))
                Control("briefing",new Rect(x+741,y+578,378,74),T("campaign.toBriefing"),
                    ()=>PushMenu(MenuPage.Briefing,"back",selectedMission),true);
            else
                MenuText(new Rect(x+741,y+578,378,74),T("campaign.prerequisite"),19,Paper);
        }

        void DrawBriefing(float x, float y)
        {
            string mission = flow.Selection;
            int index = mission==CampaignProgress.Blubbern ? 0 : mission==CampaignProgress.Mill ? 1 : 2;
            Paint(Art.Pergament,x+45,y+128,1074,379);
            PictureAt(Landmark(index),new Rect(x+67,y+166,435,295),Art.Bauplatz);
            MenuText(new Rect(x+525,y+144,565,70),MissionText(mission,"name"),28,Ink,true);
            MenuText(new Rect(x+525,y+217,565,146),MissionText(mission,"goal"),22,Ink);
            MenuText(new Rect(x+525,y+369,565,106),MissionText(mission,"reward"),22,Ink,true);
            MenuText(new Rect(x+390,y+574,380,81),T("campaign.notPlayable"),16,Paper);
            Control("waves",new Rect(x+782,y+578,336,74),WaveDrill.Title,()=>OpenWaves(mission),true);
        }

        internal void OpenWaves(string mission)
        {
            var land = camera.GetComponent<GapView>();
            if (!land || !land.enabled || land.Mission?.Coop != null) return;
            camera.gameObject.AddComponent<WaveDrill>().Open(land, canvas, mission);
        }

        void DrawMarket(float x, float y)
        {
            Paint(Art.Pergament,x+45,y+128,1074,379);
            if (!miefburg) miefburg = Illustration("Miefburg");
            Box(x+70,y+154,565,323,Color.white).sprite = miefburg;
            Paint(Art.Pilze,x+809,y+157,90,78);
            MenuText(new Rect(x+650,y+237,440,103),T("campaign.miller"),28,Ink,true);
            MenuText(new Rect(x+655,y+346,430,144),T("campaign.millerText"),21,Ink);
            Control("explore",new Rect(x+722,y+578,397,74),T("campaign.explore"),()=>OpenCampaignHome(soloView),true);
        }

        string CampaignBackKey => flow.Top is MenuPage.Briefing or MenuPage.Market ?
            "campaign.toRegion" : "missionHud.back.esc";
    }
}
