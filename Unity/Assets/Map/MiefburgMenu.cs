using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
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
        enum MainSign { Continue, Solo, Network, Home, Book, Settings, Quit }
        readonly Sprite[] mainSigns=new Sprite[7];
        readonly System.Collections.Generic.List<Shadow> signShadows=new();
        int signCount;
        string pressedSign;
        bool restoreCamera;
        MissionView mainView;
        SoloArchive.Entry latest;
        string mainError,mainProfile;
        internal bool AtMain => flow.FromMain;

        internal void OpenMain(MissionView view,string focus)
        {
            Reset();
            mainView=view;
            RefreshContinue();
            restoreCamera=canvas.renderMode==RenderMode.ScreenSpaceCamera;
            if (restoreCamera) SeparateUI(true);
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
            var entry=latest;
            mainView.ShowSoloLoad("loading.resume",()=>mainView.PrepareSoloRestore(entry),()=>{
                latest=null;
                mainError="main.missing";
            });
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
            if (!texture) throw new UnityException("Missing A2 texture: "+name);
            return Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        }

        internal void DrawMainLayer()
        {
            Layout();
            BeginFrame();
            if (!miefburg) miefburg=Illustration("Miefburg");
            var size=miefburg.rect.size;
            size*=Mathf.Max(width/size.x,height/size.y);
            // Crop more from the wooded left on 16:10 to keep the signpost visible.
            float x=(width-size.x)*.72f, y=(height-size.y)*.5f;
            Box(x,y,size.x,size.y,Color.white).sprite=miefburg;
            if (!book && flow.Top==MenuPage.Main)
                DrawMainBuilderBlink(x,y,size);
            if (book || flow.Top!=MenuPage.Main) Box(0,0,width,height,new Color(0,0,0,.52f));
            if (book) DrawBook();
            else DrawMenu();
            Trim();
        }

        // The first labels in the pool belong to the signs only on the root page.
        void SignShadows(int count)
        {
            while (signShadows.Count<count)
            {
                var shadow=labels[signShadows.Count].gameObject.AddComponent<Shadow>();
                shadow.effectColor=new Color(0,0,0,.9f);
                shadow.effectDistance=new Vector2(1.3f,-2);
                signShadows.Add(shadow);
            }
            for (int i=0;i<signShadows.Count;i++) signShadows[i].enabled=i<count;
        }

        Sprite Board(MainSign sign)
        {
            int index=(int)sign;
            if (!mainSigns[index])
            {
                var sheet=Resources.Load<Texture2D>("A2/MiefburgSigns");
                // Each unlettered board has its own carved icon on the left cap.
                int h=sign switch { MainSign.Continue=>103, MainSign.Settings=>72, MainSign.Quit=>80, _=>70 };
                var rect=new Rect(0,sheet.height-index*112-h,sign==MainSign.Continue ? 488 : 470,h);
                mainSigns[index]=Sprite.Create(sheet,rect,Vector2.one*.5f,100,0,SpriteMeshType.FullRect,
                    new Vector4(132,0,34,0));
            }
            return mainSigns[index];
        }

        void DrawMain()
        {
            float x=38, y=(height-720)/2;
            if (!logo) logo=Illustration("LogoC1");
            Box(x,y,368,223,Color.white).sprite=logo;
            float row=y+226;
            string fullProfile=null;
            void Sign(string id,string key,MainSign sign,Action run)
            {
                bool primary=sign==MainSign.Continue;
                var area=new Rect(primary ? x-6 : x,row,primary ? Mathf.Max(390, 390*MenuScale) : 364,primary ? 88 : sign==MainSign.Quit ? 62 : 54);
                var label=MenuText(area,T(key),primary ? 36 : 33,new Color32(255,244,198,255),true);
                label.horizontalOverflow=HorizontalWrapMode.Overflow;
                area.width=Mathf.Max(area.width,Mathf.Ceil(label.preferredWidth)+130);
                bool over=area.Contains(cursor);
                bool down=over && pressedSign==id;
                float lift=down ? 3 : over ? -2 : 0;
                var sprite=Board(sign);
                void Plank(float dy,Color tint)
                {
                    var panel=Box(area.x,row+dy,area.width,area.height,tint);
                    panel.sprite=sprite;
                    panel.type=Image.Type.Sliced;
                    panel.pixelsPerUnitMultiplier=sprite.rect.height/area.height;
                }
                Plank(4,new Color(0,0,0,.76f));
                Plank(lift,down ? new Color(.8f,.75f,.7f) : Color.white);
                float detail=primary ? 28 : 0;
                label.rectTransform.anchoredPosition=new Vector2(area.x+103,-row-lift);
                label.rectTransform.sizeDelta=new Vector2(area.width-130,area.height-detail);
                if (primary)
                {
                    string Details(string profile) => T("main.continueDetails",("profile",profile),
                        ("mission",T("workshopBar.the.last.gap")),("date",latest.Utc.ToLocalTime()));
                    var line=new Rect(area.x+94,row+lift+area.height-detail,area.width-114,detail-3);
                    string full=Details(mainProfile);
                    var summary=MenuText(line,full,16,Paper,true);
                    summary.horizontalOverflow=HorizontalWrapMode.Overflow;
                    if (summary.preferredWidth>line.width)
                    {
                        if (over || flow.Focus==id) fullProfile=mainProfile;
                        for (int length=mainProfile.Length-1;length>=0;length--)
                        {
                            summary.text=Details(mainProfile.Substring(0,length).TrimEnd()+"…");
                            if (summary.preferredWidth<=line.width) break;
                        }
                        // Preserve the date and mission at large text settings.
                        while (summary.preferredWidth>line.width && summary.fontSize>1)
                            summary.fontSize--;
                    }
                }
                flow.Register(id,run);
                menuTargets.Add((id,area));
                row+=area.height+5;
            }
            if (latest!=null) Sign("continue","main.continue",MainSign.Continue,ContinueSolo);
            Sign("solo","solo.title",MainSign.Solo,()=>OpenSolo(mainView,MenuPage.Solo));
            Sign("network","networkHud.network.game",MainSign.Network,mainView.OpenNetwork);
            Sign("home","workshopBar.home.village",MainSign.Home,()=>OpenCampaignHome(mainView));
            Sign("book","book.field.guide",MainSign.Book,MainBook);
            Sign("settings","settings.title",MainSign.Settings,OpenSettings);
            row+=8;
            Sign("quit","main.quit",MainSign.Quit,AskQuit);
            signCount=menuTargets.Count;
            SignShadows(texts);
            DrawMainLanguage();
            if (mainError!=null)
                Control("recover",new Rect(x,row+4,364,54),T(mainError),
                    ()=>OpenSolo(mainView,MenuPage.Saves));
            if (fullProfile!=null)
            {
                float top=Mathf.Max(height-40,row);
                float footerHeight=height-top-4;
                Paint(Art.Tafel,x,top,Mathf.Min(width-210,550),footerHeight);
                MenuText(new Rect(x+10,top,Mathf.Min(width-230,530),footerHeight),fullProfile,16,Paper);
            }
        }
        void DrawMainLanguage()
        {
            string language=T(Current.Language=="de" ? "language.german" : "language.english");
            var label=MenuText(new Rect(),T("main.language",("language",language)),18,Paper);
            label.horizontalOverflow=HorizontalWrapMode.Overflow;
            float boardWidth=Mathf.Max(138,Mathf.Ceil(label.preferredWidth)+36);
            float boardHeight=Mathf.Max(40,Mathf.Ceil(label.preferredHeight)+12);
            var area=new Rect(width-boardWidth-16,height-boardHeight-10,boardWidth,boardHeight);
            bool hover=area.Contains(cursor);
            bool down=hover && pressedSign=="language";
            Paint(hover ? Art.Schild : Art.Tafel,area.x,area.y,area.width,area.height,down ? Color.gray : Color.white);
            label.rectTransform.anchoredPosition=new Vector2(area.x+18,-area.y-(down ? 2 : 0));
            label.rectTransform.sizeDelta=new Vector2(area.width-36,area.height);
            flow.Register("language",Switch);
            menuTargets.Add(("language",area));
        }
    }
}
