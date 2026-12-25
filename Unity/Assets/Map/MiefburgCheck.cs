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
        internal bool OffersContinue => menuTargets.Any(t=>t.id=="continue");
        internal bool MainStyleCleared => canvas.renderMode==RenderMode.ScreenSpaceCamera &&
            signShadows.All(shadow=>!shadow.enabled);

        internal void CheckMainArt()
        {
            foreach (var sprite in new[]{miefburg,logo,mainSigns[1]})
            {
                var texture=sprite.texture;
                Debug.Log($"Miefburg {texture.name} {texture.width}x{texture.height} {texture.graphicsFormat} mips={texture.mipmapCount}");
                if (!texture.isDataSRGB || texture.mipmapCount!=1 ||
                    UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsCompressedFormat(texture.graphicsFormat))
                    throw new InvalidOperationException("Menu import "+texture.name);
            }
            if (canvas.renderMode!=RenderMode.ScreenSpaceOverlay || panels[0].sprite!=miefburg ||
                panels[0].color!=Color.white || panels[1].sprite!=logo)
                throw new InvalidOperationException("Miefburg backdrop");
            Debug.Log($"Miefburg {QualitySettings.activeColorSpace}, {canvas.renderMode}, untinted");
        }

        internal void PointAtSign(string id,bool hold,bool press=false)
        {
            var point=menuTargets.Single(t=>t.id==id).area.center;
            TestPointer=(new Vector2(point.x-left,height-point.y),hold);
            Input(Vector3.zero,press);
            if (press && pressedSign!=id) throw new InvalidOperationException("Sign press "+id);
        }
    }

    public sealed partial class PlaytestCheck
    {
        IEnumerator CheckMiefburg(string initial)
        {
            var hud=view.Hud;
            var args=Environment.GetCommandLineArgs();
            if (args.Contains("-miefburgLanguagePersistence"))
            {
                if (args.Contains("-writeMiefburgLanguage"))
                {
                    if (Words.Current.Language=="en") hud.ClickMenu("language");
                    view.Frame();
                    hud.ClickMenu("language");
                    view.Frame();
                    hud.CheckMenuLayout(MenuPage.Main,"language");
                }
                Require(Words.Current.Language=="en","saved language after switch or process restart");
                Debug.Log(args.Contains("-writeMiefburgLanguage") ?
                    "Miefburg language saved: en" : "Miefburg language restored: en");
                yield break;
            }
            var store=view.LocalSaves;
            void Press(string id)
            {
                hud.ClickMenu(id);
                if (view.Network==null) view.Frame();
            }
            void Key(KeyCode key)
            {
                Require(hud.ReadOverlay(k=>k==key),"main key "+key);
                view.Frame();
            }
            void Back() => Key(KeyCode.Escape);
            void Root(string focus) => hud.CheckMenuLayout(MenuPage.Main,focus);
            Require(store.Active==null && !hud.OffersContinue,"use a fresh test directory");
            Root("solo");
            hud.CheckMainArt();
            Capture("Miefburg-empty");
            Words.Current.Expanded=true;
            hud.CheckSoloSize(125);
            yield return rendered;
            Root("solo");
            Capture("Miefburg-empty-125");
            Words.Current.Expanded=false;
            hud.CheckSoloSize(100);
            yield return rendered;
            hud.PointAtSign("book",false);
            yield return rendered;
            Capture("Miefburg-hover");
            hud.PointAtSign("book",true,true);
            yield return rendered;
            Root("solo");
            Capture("Miefburg-pressed");
            hud.PointAtSign("home",false);
            Root("solo");
            hud.TestPointer=null;
            Key(KeyCode.Tab);
            Root("network");
            hud.PointAtSign("book",true,true);
            hud.PointAtSign("book",false);
            hud.TestPointer=null;
            view.Frame();
            Back();
            Root("book");
            Press("settings");
            Back();
            Root("settings");
            Press("quit");
            hud.CheckMenuLayout(MenuPage.Dialog,"cancel");
            Back();
            Root("quit");
            Press("network");
            for (int i=0;i<500 && view.Network.PreparingProfile;i++) yield return rendered;
            hud.NetworkClick("resume");
            yield return rendered;
            Require(view.Network.Page==LanPage.Saves && view.Coop==null,"LAN browser");
            hud.NetworkClick("back");
            yield return rendered;
            hud.NetworkClick("back");
            yield return rendered;
            Root("network");
            Require(JsonUtility.ToJson(view.Game.Capture())==initial,"main changed game");
            Press("home");
            hud.TypeName("WWWWWWWWWWWWWWWW");
            Press("apply");
            Root("home");
            Press("home");
            int wall=LastGap.Cell(16,8);
            Require(view.Game.IsHome && view.Place(WorkKind.Wall,wall),"home order");
            Click(1100,72);
            for (int i=0;i<1000 && !view.Game.Construction.IsWall(wall);i++)
                view.Advance(SimulationTime.StepDuration);
            Back();
            Root("home");
            Key(KeyCode.Return);
            Require(view.Game.IsHome && view.Game.Construction.IsWall(wall) &&
                view.Game.Construction.Free.Equals(new Materials(54,18)),"home persistence");
            Back();
            Root("home");
            Press("solo");
            Press("free");
            Press("start");
            yield return AwaitSoloLoad();
            Require(!hud.Modal && view.OwnsMission && hud.MainStyleCleared,"new game and camera restoration");
            string party=Guid.NewGuid().ToString("N");
            var preview=File.ReadAllBytes(Path.Combine(output,"Miefburg-empty.jpg"));
            store.Save(party,view.Game.Capture(),preview);
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(1));
            view.Game.Paused=true;
            var saved=store.Save(party,view.Game.Capture(),preview);
            var step=view.Game.Step;
            Require(step>0,"distinct save");
            Key(KeyCode.O);
            Press("option3");
            Press("main");
            Back();
            Require(!hud.AtMain,"cancel discard");
            Press("main");
            Key(KeyCode.Tab);
            hud.CheckMenuLayout(MenuPage.Dialog,"confirm");
            Key(KeyCode.Return);
            Root("solo");
            Press("solo");
            Press("profiles");
            Press("new");
            hud.TypeName("WWWWWWWWWWWWWWWW");
            Press("apply");
            Back();
            Root("solo");
            Require(!hud.OffersContinue,"same name other profile");
            Press("solo");
            Press("profiles");
            Press("profile0");
            Press("apply");
            Back();
            Root("solo");
            Require(hud.OffersContinue,"restored profile");
            view.OpenMainMenu();
            foreach (var code in new[]{"de","en"})
            {
                if (Words.Current.Language!=code)
                {
                    Press("language");
                    Root("language");
                    Require(Words.Current.Language==code,"language changes immediately");
                }
                view.OpenMainMenu();
                yield return rendered;
                Root("continue");
                Capture("Miefburg-"+code);
                Words.Current.Expanded=true;
                hud.CheckSoloSize(125);
                yield return rendered;
                Root("continue");
                Capture("Miefburg-"+code+"-125");
                Words.Current.Expanded=false;
                hud.CheckSoloSize(100);
                view.Frame();
            }
            var before=view.Game;
            Key(KeyCode.Return);
            yield return AwaitSoloLoad();
            Require(!hud.Modal && view.Game!=before && view.Game.Step==step && view.OwnsMission,"direct solo");
            view.OpenMainMenu();
            before=view.Game;
            string file=Path.Combine(Path.GetDirectoryName(Application.consoleLogPath),"Solo",saved.Owner,saved.Party,saved.Id,"game.json");
            File.WriteAllText(file,"{");
            Press("continue");
            yield return AwaitSoloLoad();
            Require(hud.AtMain && !hud.OffersContinue && view.Game==before,"changed file");
            Root("solo");
            yield return rendered;
            Capture("Miefburg-damaged");
            view.OpenMainMenu();
            Root("solo");
            Require(!hud.OffersContinue,"corrupt latest");
            File.Delete(file);
            view.OpenMainMenu();
            Require(!hud.OffersContinue,"missing latest");
            Press("recover");
            Press("backups");
            Press("play");
            yield return AwaitSoloLoad();
            Require(!hud.Modal && view.Game.Step==0 && view.OwnsMission,"explicit backup");
            Debug.Log($"Miefburg passed {Screen.width}x{Screen.height} {Application.buildGUID}");
        }
    }
}
#endif
