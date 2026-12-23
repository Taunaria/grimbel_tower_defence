#if GRIMBEL_PLAYTEST
using System.Collections;
using System.IO;
using Grimbel.Simulation;
using UnityEngine;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    public sealed partial class PlaytestCheck
    {
        IEnumerator CheckCampaignMenu(string initial)
        {
            var hud = view.Hud;
            var archive = view.LocalSaves;
            var root = Path.Combine(Path.GetDirectoryName(Application.consoleLogPath), "Solo");
            Require(!Directory.Exists(root) && archive.Active == null, "campaign test needs a fresh test directory");
            void Press(string id) { hud.ClickMenu(id); view.Frame(); }
            void Back()
            {
                Require(hud.ReadOverlay(k=>k==KeyCode.Escape),"campaign back");
                view.Frame();
            }

            void Check(MenuPage page,string focus,string selection=null)
            {
                hud.CheckMenuLayout(page,focus,selection);
                Words.Current.Expanded = true;
                hud.CheckSoloSize(125);
                view.Frame();
                hud.CheckMenuLayout(page,focus,selection);
                hud.CheckSoloSize(100);
                Words.Current.Expanded = false;
                view.Frame();
            }

            Press("solo");
            Press("profiles");
            hud.TypeName("Fips");
            Press("apply");
            var profile = archive.Active.Id;
            Require(!File.Exists(Path.Combine(root, profile, "campaign.progress")), "opening solo wrote campaign progress");
            archive.RecordCampaignResult(CampaignProgress.Blubbern, MissionPhase.Victory);
            foreach (string language in new[]{ "de", "en" })
            {
                if (Words.Current.Language != language) Press("language");
                Press("campaign");
                yield return rendered;
                Check(MenuPage.Campaigns,CampaignProgress.Chapter,CampaignProgress.Chapter);
                Capture("M5-03-"+language);
                Press("region");
                yield return rendered;
                Check(MenuPage.Region,CampaignProgress.Mill,CampaignProgress.Mill);
                Capture("M5-04-"+language);
                Press("briefing");
                yield return rendered;
                Check(MenuPage.Briefing,"back",CampaignProgress.Mill);
                Capture("M5-06-"+language);
                Back();
                hud.CheckMenuLayout(MenuPage.Region,"briefing",CampaignProgress.Mill);
                Back();
                Back();
            }

            archive.RecordCampaignResult(CampaignProgress.Mill, MissionPhase.Victory);
            archive.RecordCampaignResult(CampaignProgress.Mill, MissionPhase.Victory);
            foreach (string language in new[]{ "de", "en" })
            {
                if (Words.Current.Language != language) Press("language");
                Press("campaign");
                Press("region");
                yield return rendered;
                Check(MenuPage.Region,CampaignProgress.Finale,CampaignProgress.Finale);
                Capture("M5-10-"+language);
                Require(archive.ReadCampaignProgress().MarketHint,"skipping the market lost the flour hint");
                Back();
                Back();
            }

            foreach (string language in new[]{ "de", "en" })
            {
                if (Words.Current.Language != language) Press("language");
                Press("campaign");
                Press("region");
                Press("market");
                yield return rendered;
                Check(MenuPage.Market,"back");
                Capture("M5-11-"+language);
                Require(!archive.ReadCampaignProgress().MarketHint,"visit did not clear flour hint");
                if (language=="en")
                {
                    Press("explore");
                    Require(view.Game.IsHome,"market did not open the profile village");
                    Back();
                    hud.CheckMenuLayout(MenuPage.Market,"explore");
                }
                Back();
                hud.CheckMenuLayout(MenuPage.Region,"market",CampaignProgress.Finale);
                Back();
                Back();
            }

            Require(initial==JsonUtility.ToJson(view.Game.Capture()),"campaign preview changed the mission");
            archive.Apply(1,"Knolle",1);
            Require(archive.ReadCampaignProgress().Completed==0,"campaign leaked between profiles");
            archive.Apply(0,"Fips",0);
            var p=archive.ReadCampaignProgress();
            Require(p.MarketVisited && p.Completed==2 && p.HasReward(CampaignProgress.Sluice),"wrong campaign after switching back");
            Debug.Log($"M5 campaign passed {Screen.width}x{Screen.height} DE/EN");
        }
    }
}
#endif
