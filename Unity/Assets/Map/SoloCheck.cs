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
    internal sealed partial class MissionHud
    {
        internal void CheckSoloLayout(MenuPage page)
        {
            CheckMenuLayout(page,flow.Focus,flow.Selection);
            if (page is MenuPage.Saves or MenuPage.Backups && selectedSave is { Broken:false } && !SlotPicture(selectedSave))
                throw new InvalidOperationException("Missing solo thumbnail");
        }

        internal void CheckSoloSize(int size) => menuSize=size;
    }

    public sealed partial class MissionView
    {
        internal void ReopenArchive() => archive=null;
    }

    public sealed partial class PlaytestCheck
    {
        IEnumerator CheckSolo()
        {
            var hud=view.Hud;
            void Back() => Require(hud.ReadOverlay(k=>k==KeyCode.Escape),"Solo back");
            void ClickSolo(string id) { hud.ClickMenu(id); view.Frame(); }
            void Open() { hud.ReadOverlay(k=>k==KeyCode.O); view.Frame(); ClickSolo("option3"); }
            Open();
            yield return rendered;
            hud.CheckSoloLayout(MenuPage.Profiles);
            hud.TypeName("Fips");
            ClickSolo("figure1");
            Back();
            Require(view.LocalSaves.Active==null,"cancelled creation");
            view.Frame();
            ClickSolo("profiles");
            hud.TypeName("Fips");
            ClickSolo("figure0");
            ClickSolo("apply");
            var first=view.LocalSaves.Active;
            Require(first?.Name=="Fips","first profile");
            Back();
            Back();
            Require(view.Place(WorkKind.Wall,LastGap.Gap),"solo wall");
            Open();
            ClickSolo("save");
            yield return rendered;
            yield return rendered;
            Require(view.LocalSaves.List().Length==1,"first save");
            Back();
            Back();
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(1));
            view.Game.Paused=true;
            string state=JsonUtility.ToJson(view.Game.Capture());
            Open();
            ClickSolo("save");
            yield return rendered;
            yield return rendered;
            Require(view.LocalSaves.List().Length==2,"second save");
            ClickSolo("profiles");
            ClickSolo("new");
            hud.TypeName("Fips");
            ClickSolo("figure2");
            ClickSolo("apply");
            Require(!view.OwnsMission && view.LocalSaves.List().Length==0,"profile isolation");
            ClickSolo("profiles");
            ClickSolo("profile0");
            ClickSolo("figure1");
            Back();
            Require(view.LocalSaves.Active.Figure==2 && view.LocalSaves.Profiles[0].Figure==0,"cancel preview");
            view.Frame();
            ClickSolo("profiles");
            ClickSolo("profile0");
            ClickSolo("figure1");
            ClickSolo("apply");
            Back();
            Back();
            view.ReopenArchive();
            Require(view.LocalSaves.Active.Id==first.Id && view.LocalSaves.Active.Figure==1 &&
                view.LocalSaves.Profiles[1].Figure==2,"profile restart");
            Open();
            foreach (bool expanded in new[]{false,true})
            {
                hud.CheckSoloSize(expanded ? 125 : 100);
                Words.Current.Expanded=expanded;
                ClickSolo("profiles");
                foreach (string code in new[]{"de","en"})
                {
                    if (Words.Current.Language!=code) ClickSolo("language");
                    yield return rendered;
                    hud.CheckSoloLayout(MenuPage.Profiles);
                    if (!expanded) Capture("Profile-"+code);
                }
                Back();
                view.Frame();
                ClickSolo("load");
                foreach (string code in new[]{"en","de"})
                {
                    if (Words.Current.Language!=code) ClickSolo("language");
                    yield return rendered;
                    hud.CheckSoloLayout(MenuPage.Saves);
                    if (!expanded) Capture("Saves-"+code);
                }
                ClickSolo("backups");
                yield return rendered;
                hud.CheckSoloLayout(MenuPage.Backups);
                Back();
                yield return rendered;
                hud.CheckMenuLayout(MenuPage.Saves,"backups","entry0");
                Back();
                yield return rendered;
                hud.CheckMenuLayout(MenuPage.Solo,"load");
            }
            Words.Current.Expanded=false;
            Require(state==JsonUtility.ToJson(view.Game.Capture()),"selection changed game");
            ClickSolo("load");
            var newest=view.LocalSaves.List().First();
            var root=Path.Combine(Path.GetDirectoryName(Application.consoleLogPath),"Solo");
            File.WriteAllText(Path.Combine(root,first.Id,newest.Party,newest.Id,"game.json"),"{");
            ClickSolo("play");
            yield return rendered;
            hud.CheckSoloLayout(MenuPage.Saves);
            Require(state==JsonUtility.ToJson(view.Game.Capture()),"corrupt save replaced game");
            ClickSolo("backups");
            ClickSolo("play");
            yield return rendered;
            Require(!hud.Modal && view.Game.Step==0 && view.Game.Capture().Pending.Length==1,"backup not restored");
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(1));
            view.Game.Paused=true;
            Require(state==JsonUtility.ToJson(view.Game.Capture()),"backup replay diverged");
#if GTD_G7
            view.Restart();
            Require(view.PlaceEarth(Brush.Graben,LastGap.Cell(12,7)),"ground order");
            view.Begin();
            for (int i=0;i<200 && view.Earth.Soil==0;i++) view.Advance(SimulationTime.StepDuration);
            view.Game.Paused=true;
            Require(view.Earth.Soil==27 && view.PlaceEarth(Brush.Erdwall,LastGap.Cell(16,7)),"ground reserve");
            var saved=view.LocalSaves.Save(Guid.NewGuid().ToString("N"),view.Game.Capture(),new byte[]{1});
            view.LoadSolo(saved);
            Require(view.Earth.Free==9 && view.Earth.Reserved==18 && view.Earth.Surface!=null &&
                view.Game.Construction.IsTrench(LastGap.Cell(12,7)),"ground restoration");
#endif
            Debug.Log($"Solo check passed {Screen.width}x{Screen.height} DE/EN 100/125 profiles, backups, replay");
        }
    }
}
#endif
