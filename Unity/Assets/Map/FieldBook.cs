using static Grimbel.Map.Words;
using System;
using System.Collections.Generic;
using Grimbel.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        // Session-only bookmarks survive scene HUD replacement when changing variants.
        static readonly Dictionary<(BookMode,Reader),Chapter> bookmarks=new();
        BookMode mode;
        Reader reader;
        Materials stock;
        bool visitor => mode==BookMode.Home && reader==Reader.Guest;
        bool compact => scale<.95f || Words.Current.Expanded;
        bool bookFocus,reversePage;
        Chapter chapter;
        int focus;
        int Chapters => mode is BookMode.Home or BookMode.Ground ? 1 :
            mode==BookMode.Classic && reader==Reader.Solo && waterBook ? 3 : 2;
        bool waterBook;
        WadingRules wading;
        Chapter Tab(int index) => index==0 ? Chapter.Basics : index==1 ? Second : Chapter.Earth;
        Chapter Second => mode==BookMode.Weather ? Chapter.Ice : Chapter.Building;
        int Index => chapter==Chapter.Basics ? 0 : chapter==Chapter.Earth ? 2 : 1;
        int Pages => Chapters*(compact ? 2 : 1);
        int Page => compact ? Index*2+(reversePage ? 1 : 0) : Index;
        int Controls => Chapters+(Pages>1 ? 2 : 0)+2;

        void BookContext(BookMode next,CoopSession session,Materials initial) =>
            SetReader(next,session==null ? Reader.Solo : session.Host ? Reader.Host : Reader.Guest,initial);

        void SetReader(BookMode next,Reader role,Materials initial)
        {
            stock=initial;
            if (mode==next && reader==role) return;
            mode=next;
            reader=role;
            bookFocus=false;
            RestoreChapter();
        }

        void RestoreChapter()
        {
            bookmarks.TryGetValue((mode,reader),out var saved);
            chapter=Chapters>=2 && saved==Second || Chapters==3 && saved==Chapter.Earth ? saved : Chapter.Basics;
            reversePage=false;
            focus=Index;
        }

        void OpenBook()
        {
            gearFocus=bookFocus=false;
            book=true;
            buttons.Clear();
            openedAt=Now;
            pressedSlot=-1;
            RestoreChapter();
        }

        void CloseBook()
        {
            book=false;
            menuTargets.Clear();
            bookFocus=true;
            buttons.Clear();
        }

        void SelectPage(int page)
        {
            page=(page+Pages)%Pages;
            chapter=Tab(page/(compact ? 2 : 1));
            reversePage=compact && page%2==1;
            bookmarks[(mode,reader)]=chapter;
            focus=Index;
        }

        void Activate(int control)
        {
            if (control<Chapters) SelectPage(control*(compact ? 2 : 1));
            else if (control==Controls-1) CloseBook();
            else if (control==Controls-2) Words.Switch();
            else SelectPage(Page+(control==Chapters ? -1 : 1));
        }

        void ReadBook(Func<KeyCode,bool> down)
        {
            if (down(KeyCode.Escape)) CloseBook();
            else if (down(KeyCode.LeftArrow)) SelectPage(Page-1);
            else if (down(KeyCode.RightArrow)) SelectPage(Page+1);
            else if (down(KeyCode.Tab))
            {
                bool back=UnityEngine.Input.GetKey(KeyCode.LeftShift) || UnityEngine.Input.GetKey(KeyCode.RightShift);
                focus=(focus+Controls+(back ? -1 : 1))%Controls;
            }
            else if (down(KeyCode.Return) || down(KeyCode.Space)) Activate(focus);
        }

        // FullRect uses only unlettered regions of the approved sheets (top-left pixels).
        enum Picture { Gap, Tower, Ice, Compass, Castle, Wave }
        readonly Dictionary<Picture,Sprite> pictures=new();
        Sprite Illustration(Picture id)
        {
            if (pictures.TryGetValue(id,out var sprite)) return sprite;
            var (sheet,x,y,w,h)=id switch {
                Picture.Gap=>("Gap",138,279,610,480),
                Picture.Tower=>("Tower",135,281,610,471),
                Picture.Ice=>("Ice",135,285,610,430),
                Picture.Compass=>("Gap",813,222,155,126),
                Picture.Castle=>("Tower",795,208,175,145),
                _=>("Ice",805,234,166,101)
            };
            var texture=Resources.Load<Texture2D>("A2/Book"+sheet);
            if (texture && texture.width>=x+w && texture.height>=y+h)
                sprite=Sprite.Create(texture,new Rect(x,texture.height-y-h,w,h),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
            pictures[id]=sprite;
            return sprite;
        }

        void PictureAt(Picture id,Rect rect,Art fallback)
        {
            var sprite=Illustration(id);
            if (!sprite) { Paint(fallback,rect.x,rect.y,rect.width,rect.height); return; }
            var image=Box(rect.x,rect.y,rect.width,rect.height,Color.white);
            image.sprite=sprite;
            image.preserveAspect=true;
        }

        float cover,rules,top;
        float Leaf => Words.Current.Expanded ? 928 : compact ? 696 : 464;
        void Paragraph(float x,float y,float w,float h,string value,int size,bool title=false,bool center=false)
        {
            var line=Element(labels,texts++,new Rect(x,y,w,h),Ink);
            line.font=title ? titleFont : font;
            line.fontStyle=FontStyle.Normal;
            line.fontSize=Math.Max(Words.Current.Expanded ? Mathf.CeilToInt(size*1.25f) : size,Mathf.CeilToInt(14/scale));
            line.resizeTextForBestFit=false;
            line.alignment=center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            line.horizontalOverflow=HorizontalWrapMode.Wrap;
            line.verticalOverflow=VerticalWrapMode.Truncate;
            line.text=value;
        }

        void Cover(string title,string caption)
        {
            if (compact && reversePage) return;
            float x=cover+(Leaf-464)/2;
            Paint(Art.Schild,x+139,top+29,186,42);
            Label(x+150,top+37,164,ChapterName(chapter),17,Gold,true,true);
            Paragraph(cover+22,top+69,Leaf-44,54,title,30,true,true);
            var (picture,fallback)=chapter switch {
                Chapter.Building=>(Picture.Tower,Art.Balliste),
                Chapter.Ice=>(Picture.Ice,Art.Frost),
                _=>(Picture.Gap,Art.Kessel)
            };
            if(chapter==Chapter.Earth) Paint(Art.Graben,x+92,top+144,280,280);
            else PictureAt(picture,new Rect(x+26,top+124,412,324),fallback);
            Paragraph(cover+39,top+449,Leaf-78,76,caption,22,true,true);
        }

        void Heading(string title)
        {
            if (!compact || reversePage) Paragraph(rules+20,top+30,Leaf-40,50,title,26,true,true);
        }

        void Rule(int i,Art icon,string title,string body)
        {
            if (compact && !reversePage) return;
            float y=top+83+117*i;
            Box(rules+34,y,Leaf-68,1,new Color32(148,78,27,135));
            var area=new Rect(rules+26,y+20,74,72);
            if (chapter==Chapter.Ice && i==0) PictureAt(Picture.Wave,area,icon);
            else if (chapter==Chapter.Basics && i==0) PictureAt(Picture.Compass,area,icon);
            else Paint(icon,area.x,area.y,area.width,area.height);
            Paragraph(rules+110,y+4,Leaf-138,31,title,19,true);
            Paragraph(rules+110,y+32,Leaf-138,84,body,16);
        }

        void Note(string text)
        {
            if (compact && !reversePage) return;
            Paint(Art.Pergament,rules+28,top+437,Leaf-56,94,new Color32(255,230,178,255));
            Paint(Art.Baumeister,rules+37,top+446,89,76);
            Paragraph(rules+130,top+444,Leaf-182,78,text,17,false,true);
        }

        void Control(int id,Rect r,string label,bool selected=false,Chapter? tab=null)
        {
            bool hover=r.Contains(cursor),press=hover && held;
            buttons.Add((r,()=>{ focus=id; Activate(id); }));
            Paint(selected || hover ? Art.Aktion : Art.Schild,r.x,r.y,r.width,r.height,press ? Color.gray : Color.white);
            if (focus==id) FocusFrame(new Rect(r.x-2,r.y-2,r.width+4,r.height+4));
            float offset=press ? 2 : 0;
            if (tab!=null)
            {
                var area=new Rect(r.x+8,r.y+10+offset,44,44);
                if (tab==Chapter.Ice) Paint(Art.Frost,area.x,area.y,44,44);
                else if (tab==Chapter.Earth) Paint(Art.Graben,area.x,area.y,44,44);
                else if (tab==Chapter.Building) PictureAt(Picture.Castle,area,Art.Balliste);
                else PictureAt(Picture.Compass,area,Art.Feldbuch);
            }
            float inset=tab==null ? 0 : 46;
            Label(r.x+6+inset,r.center.y-13+offset,r.width-12-inset,label,17,selected || hover ? Ink : Paper,true,true);
        }

        void DrawBook()
        {
            TurnPage();
            if (!compact) reversePage=false;
            if (focus>=Controls) focus=Index;
            top=height/2-278;
            float span=compact ? Leaf : Leaf*2;
            float center=width/2-67;
            cover=center-span/2;
            rules=cover+span-Leaf;
            float edge=cover+span;
            Paint(Art.Werkbank,cover-17,top-12,span+34,584);
            Paint(Art.Pergament,cover,top,Leaf,556);
            if (!compact)
            {
                Paint(Art.Pergament,rules,top,Leaf,556);
                for (int i=0;i<12;i++)
                    Box(center-2-i,top+14,4+i*2,528,new Color(0.27f,.10f,.03f,.045f));
            }
            Paint(Art.Schild,center-149,top-45,298,66);
            Label(center-135,top-31,270,T("book.field.guide"),26,Paper,true,true);
            if (chapter==Chapter.Ice) IcePage();
            else if (chapter==Chapter.Building) BuildingPage();
            else if (chapter==Chapter.Earth) EarthPage();
            else BasicsPage();
            for (int i=0;i<Chapters;i++)
            {
                Chapter tab=Tab(i);
                Control(i,new Rect(edge+5,top+78+72*i,159,64),ChapterName(tab),chapter==tab,tab);
            }
            Control(Controls-1,new Rect(edge+32,top-9,108,52),T("book.close"));
            Control(Controls-2,new Rect(edge+32,top+478,108,50),Words.Current.Language=="en" ? T("language.german") : T("language.english"));
            if (Pages>1)
            {
                Control(Chapters,new Rect(cover+8,top+538,124,50),T("book.back"));
                Control(Chapters+1,new Rect(edge-132,top+538,124,50),T("book.next"));
                Sign(center-65,top+537,130,48);
                Label(center-55,top+547,110,$"{Page+1}  /  {Pages}",18,Gold,true,true);
            }
            if (reader!=Reader.Solo)
            {
                Sign(center-168,top+594,336,41);
                Label(center-156,top+600,312,T("book.the.game.continues"),17,Gold,true,true);
            }
        }
    }
}
