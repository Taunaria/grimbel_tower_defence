#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        internal void CheckModes(MenuPage page,string focus)
        {
            CheckMenuLayout(page,focus,flow.Selection);
            if (page is MenuPage.Challenges or MenuPage.Endless or MenuPage.Lessons)
                if (menuTargets.Any(t=>t.id=="start"))
                    throw new InvalidOperationException("Unsupported mode offers a start");
        }
    }

    public sealed partial class PlaytestCheck
    {
        IEnumerator CheckSoloModes(string initial)
        {
            var hud=view.Hud;
            var archive=view.LocalSaves;
            void Press(string id) { hud.ClickMenu(id); view.Frame(); }
            void Back()
            {
                Require(hud.ReadOverlay(k=>k==KeyCode.Escape),"mode back");
                view.Frame();
            }

            Press("solo");
            var soloRoot=Path.Combine(Path.GetDirectoryName(Application.consoleLogPath),"Solo");
            Require(!Directory.Exists(soloRoot),"empty menu wrote a save");
            Press("profiles");
            hud.TypeName("Fips");
            Press("apply");
            var owner=archive.Active.Id;
            var campaignPath=Path.Combine(soloRoot,owner,"campaign.home");
            Require(!File.Exists(campaignPath),"preview created a campaign");
            var campaign=new SoloArchive.Campaign(archive,h=>JsonUtility.ToJson(h),
                JsonUtility.FromJson<Grimbel.Simulation.HomeVillage>);
            byte[] baseline=File.ReadAllBytes(campaignPath);
            Back();
            view.OpenMainMenu();
            foreach (string language in new[]{"de","en"})
            {
                if (Words.Current.Language!=language) Press("language");
                Press("solo");
                yield return rendered;
                hud.CheckModes(MenuPage.Solo,"profiles");
                Capture("M4-01-"+language);
                foreach (var (id,page,focus,number) in new[]{
                    ("free",MenuPage.FreePlay,"difficulty","16"),
                    ("challenges",MenuPage.Challenges,"bridge","17"),
                    ("endless",MenuPage.Endless,"back","18"),
                    ("lessons",MenuPage.Lessons,"build","19")
                })
                {
                    Press(id);
                    yield return rendered;
                    hud.CheckModes(page,focus);
                    Capture("M4-"+number+"-"+language);
                    Words.Current.Expanded=true;
                    hud.CheckSoloSize(125);
                    view.Frame();
                    hud.CheckModes(page,focus);
                    hud.CheckSoloSize(100);
                    Words.Current.Expanded=false;
                    view.Frame();
                    Back();
                    hud.CheckModes(MenuPage.Solo,id);
                    Require(File.ReadAllBytes(campaignPath).SequenceEqual(baseline),"campaign changed");
                }
                Back();
                hud.CheckMenuLayout(MenuPage.Main,"solo");
            }
            Require(initial==JsonUtility.ToJson(view.Game.Capture()),"menu changed the current mission");
            Press("solo");
            Press("free");
            Press("difficulty"); // Normal to Challenging
            Press("random");
            Press("random");
            Press("start");
            yield return AwaitSoloLoad();
            Require(!hud.Modal && view.OwnsMission && view.Game.Mission.Rules.BuildSeconds==180,"wrong launch rules");
            view.Restart();
            Require(view.Game.Mission.Rules.BuildSeconds==180,"restart lost selected difficulty");
            Require(File.ReadAllBytes(campaignPath).SequenceEqual(baseline) && archive.List().Length==0,"launch wrote progress");
            Debug.Log($"M4 modes passed {Screen.width}x{Screen.height} DE/EN");
        }
    }
}
#endif
