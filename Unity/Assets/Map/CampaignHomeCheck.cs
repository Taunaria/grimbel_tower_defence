#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    public sealed partial class PlaytestCheck
    {
        IEnumerator CheckCampaignHome(string initial)
        {
            var hud=view.Hud;
            var archive=view.LocalSaves;
            bool restart=Environment.GetCommandLineArgs().Contains("-verifyHome");
            int wall=LastGap.Cell(16,8);
            void Press(string id) { hud.ClickMenu(id); view.Frame(); }
            void Key(KeyCode key)
            {
                Require(hud.ReadOverlay(k=>k==key),"village key "+key);
                view.Frame();
            }
            void Back() => Key(KeyCode.Escape);
            void CheckReturn()
            {
                hud.CheckMenuLayout(MenuPage.Solo,"home");
                Require(initial==JsonUtility.ToJson(view.Game.Capture()),"solo changed");
            }
            void CheckWall()
            {
                Require(view.Game.IsHome && view.Coop==null && view.Network==null &&
                    view.Game.Construction.IsWall(wall) && view.Game.Construction.Free.Equals(new Materials(54,18)),
                    "village ownership, wall or stock");
            }

            Require(restart ? archive.Profiles.Count==2 : archive.Active==null,"use a fresh test directory");
            Key(KeyCode.O);
            Press("option3");
            if (!restart)
            {
                hud.TypeName("Fips");
                Press("apply");
                Press("home");
                Require(view.Game.IsHome && view.Game.Construction.Free.Equals(new Materials(60,20)) &&
                    view.Place(WorkKind.Wall,wall),"first home order");
                Back();
                yield return rendered;
                CheckReturn();
                Key(KeyCode.Return);
                Require(view.Game.Capture().Pending.Length==1,"lost pending order");
                Click(1100,72);
                Require(!view.Game.Paused,"start village workers");
                for (int i=0;i<1000 && !view.Game.Construction.IsWall(wall);i++)
                    view.Advance(SimulationTime.StepDuration);
                Click(1100,72);
                Require(view.Game.Paused,"pause village");
                CheckWall();
                Key(KeyCode.O);
                Back();
                Require(!hud.Modal && view.Game.IsHome,"nested escape");
                Back();
                yield return rendered;
                CheckReturn();
                Press("profiles");
                Press("new");
                hud.TypeName("Fips");
                Press("figure2");
                Press("apply");
                Press("home");
                Require(view.Game.Step==0 && view.Game.Construction.Free.Equals(new Materials(60,20)) &&
                    !view.Game.Construction.IsWall(wall),"profile B inherited A");
                Back();
                Press("profiles");
                Press("profile0");
                Press("apply");
            }
            Require(archive.Active.Id==archive.Profiles[0].Id,"active profile A");
            foreach (string code in new[]{"de","en"})
            {
                if (Words.Current.Language!=code) Press("language");
                Press("home");
                CheckWall();
                yield return rendered;
                if (!restart) Capture("Home-"+code);
                Back();
                yield return rendered;
                CheckReturn();
                if (!restart) Capture("Home-menu-"+code);
                hud.CheckSoloSize(125);
                Words.Current.Expanded=true;
                yield return rendered;
                CheckReturn();
                Words.Current.Expanded=false;
                hud.CheckSoloSize(100);
                view.Frame();
            }
            if (restart)
            {
                // Damage only the disposable B fixture. A must remain usable.
                Press("profiles");
                Press("profile1");
                Press("apply");
                var path=Path.Combine(Path.GetDirectoryName(Application.consoleLogPath),"Solo",archive.Active.Id,"campaign.home");
                File.WriteAllText(path,"{");
                Press("home");
                yield return rendered;
                hud.CheckMenuLayout(MenuPage.HomeError,"back");
                Require(File.ReadAllText(path)=="{" && !view.Game.IsHome,"corrupt village overwritten");
                Back();
                yield return rendered;
                CheckReturn();
                Press("profiles");
                Press("profile0");
                Press("apply");
                Press("home");
                CheckWall();
                Back();
            }
            Back();
            yield return rendered;
            hud.CheckMenuLayout(MenuPage.Workshop,"option3");
            Require(archive.List().Length==0,"village appeared as solo game");
            Debug.Log($"Campaign home passed restart={restart} {Screen.width}x{Screen.height} DE/EN, return focus and solo isolation");
        }
    }
}
#endif
