using System;
using System.Linq;
using UnityEngine;
using static Grimbel.Map.Words;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    public sealed partial class MissionView
    {
        internal void OpenMainMenu(string focus=null)
        {
            if (!CanUseSolo) return;
            models.Audio?.Reset();
            models.Interrupt();
            hud.OpenMain(this,focus);
            Frame();
        }
    }

    internal sealed partial class MissionHud
    {
        Sprite miefburg,logo;
        MissionView mainView;
        SoloArchive.Entry latest;
        string mainError,mainProfile;
        internal bool AtMain => flow.FromMain;

        internal void OpenMain(MissionView view,string focus)
        {
            Reset();
            mainView=view;
            RefreshContinue();
            PushMenu(MenuPage.Main,focus ?? (latest!=null ? "continue" : "solo"));
        }

        // Keep the advertised slot stable. Never substitute a different game at activation.
        void RefreshContinue()
        {
            latest=null;
            mainProfile=mainError=null;
            try
            {
                var archive=mainView.LocalSaves;
                mainProfile=archive.Active?.Name;
                var entry=archive.List().FirstOrDefault();
                if (entry?.Broken==true) mainError="main.missing";
                else latest=entry;
            }
            catch (Exception ex) when (SoloArchive.FileError(ex) || ex is UnityException)
            {
                mainError="solo.unreadable";
            }
        }

        void ContinueSolo()
        {
            try { mainView.LoadSolo(latest); }
            catch (Exception ex) when (SoloArchive.FileError(ex) || ex is UnityException)
            {
                latest=null;
                mainError="main.missing";
            }
        }

        void MainBook()
        {
            waterBook=mainView.Game.Construction.Water!=null;
            if (waterBook) wading=mainView.Game.Mission.Rules.Wading;
            BookContext(BookMode.Classic,null,mainView.Board.Initial);
            OpenBook();
        }

        void AskQuit() => Ask(T("main.quitPrompt"),()=>{
            // Quitting can be vetoed by the platform.
            PushMenu(MenuPage.Main,"quit");
            Application.Quit();
        });

        static Sprite Illustration(string name)
        {
            var texture=Resources.Load<Texture2D>("A2/"+name);
            return Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        }

        internal void DrawMainLayer()
        {
            Layout();
            BeginFrame();
            if (!miefburg) miefburg=Illustration("Miefburg");
            var size=miefburg.rect.size;
            size*=Mathf.Max(width/size.x,height/size.y);
            Box((width-size.x)*.5f,(height-size.y)*.5f,size.x,size.y,Color.white).sprite=miefburg;
            if (book || flow.Top!=MenuPage.Main) Box(0,0,width,height,new Color(0,0,0,.52f));
            if (book) DrawBook();
            else DrawMenu();
            Trim();
        }

        void DrawMain()
        {
            float x=32, y=(height-720)/2;
            if (!logo) logo=Illustration("LogoC1");
            Box(x,y+3,360,219,Color.white).sprite=logo;
            float row=y+226;
            void Sign(string id,string key,Art icon,Action run)
            {
                var area=new Rect(x,row,360,58);
                var label=MenuText(new Rect(x+65,row,272,58),T(key),22,Paper,true);
                area.width=Mathf.Max(area.width,Mathf.Ceil(label.preferredWidth)+88);
                label.rectTransform.sizeDelta=new Vector2(area.width-88,58);
                bool over=area.Contains(cursor);
                Paint(id=="continue" ? Art.Start : over ? Art.Schild : Art.Tafel,
                    x-4,row-3,area.width+8,64,over && held ? Color.gray : Color.white);
                Paint(icon,x+20,row+7,48,44);
                flow.Register(id,run);
                menuTargets.Add((id,area));
                row+=65;
            }
            if (latest!=null) Sign("continue","main.continue",Art.Sonne,ContinueSolo);
            Sign("solo","solo.title",Art.Balliste,()=>OpenSolo(mainView,MenuPage.Solo));
            Sign("network","networkHud.network.game",Art.Tausch,mainView.OpenNetwork);
            Sign("home","workshopBar.home.village",Art.Mauer,()=>OpenCampaignHome(mainView));
            Sign("book","book.field.guide",Art.Feldbuch,MainBook);
            Sign("settings","settings.title",Art.Optionen,OpenSettings);
            row+=8;
            Sign("quit","main.quit",Art.Sanduhr,AskQuit);
            Control("language",new Rect(width-211,16,190,60),
                T(Current.Language=="de" ? "language.english" : "language.german"),Switch);
            if (mainError!=null)
            {
                Control("recover",new Rect(width-560,96,540,118),T(mainError),
                    ()=>OpenSolo(mainView,MenuPage.Saves));
            }
            else if (mainProfile!=null)
            {
                string info=mainProfile;
                if (latest!=null)
                    info+="  ·  "+T("solo.title")+"  ·  "+T("workshopBar.the.last.gap")+"\n"+
                        T("solo.time",("time",latest.Utc.ToLocalTime()));
                Control("profile",new Rect(width-732,16,512,60),info,()=>OpenSolo(mainView,MenuPage.Profiles));
            }
        }
    }
}
