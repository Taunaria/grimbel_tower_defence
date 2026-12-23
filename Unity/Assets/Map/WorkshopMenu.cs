using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static Grimbel.Map.Words;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        MenuFlow flow=new();
        readonly List<(string id,Rect area)> menuTargets=new();
        readonly List<(int slot,string label,Action run)> options=new();
        int menuSize=100, draftSize;
        bool gearFocus;
        float MenuScale => pendingSettings!=null ? pendingSettings.size/100f : (flow.FromMain || SoloOpen || flow.Top==MenuPage.Workshop || accepted!=null ? menuSize : draftSize)/100f;

        void OpenWorkshop()
        {
            gearFocus=bookFocus=false;
            draftSize=menuSize;
            PushMenu(MenuPage.Workshop,"size");
        }

        void PushMenu(MenuPage page,string focusId,string selected=null)
        {
            pressedSign=null;
            buttons.Clear();
            menuTargets.Clear();
            flow.Push(page,focusId,selected);
        }

        void BackMenu()
        {
            if (flow.Top==MenuPage.Main) { AskQuit(); return; }
            if (pendingSettings!=null && BackSettings()) return;
            if (SoloOpen) LeaveSoloPage();
            if (flow.Top==MenuPage.Dialog) accepted=null;
            if (flow.Top==MenuPage.Workshop)
            {
                gearFocus=true;
                bookFocus=false;
            }
            flow.Back();
            if (flow.FromMain && flow.Top==MenuPage.Main)
            {
                if (SoloOpen) CloseSolo();
                RefreshContinue();
            }
            menuTargets.Clear();
            buttons.Clear();
        }

        void ReadMenu(Func<KeyCode,bool> down,Func<KeyCode,bool> modifier)
        {
            if (pendingSettings!=null && ReadSettings(down)) return;
            if (SoloOpen && ReadSolo(down)) return;
            if (down(KeyCode.Escape)) BackMenu();
            else if (down(KeyCode.Tab))
                flow.Move(modifier(KeyCode.LeftShift) || modifier(KeyCode.RightShift));
            else if (down(KeyCode.Return) || down(KeyCode.KeypadEnter) || down(KeyCode.Space))
                flow.Activate(flow.Focus);
        }

        // Measure the actual translated text, including wrapping, at the requested size.
        // Leave the pool's other HUD labels free to use their existing fitting policy.
        Text MenuText(Rect area,string value,int size,Color color,bool title=false)
        {
            var label=Element(labels,texts++,area,color);
            label.font=title ? titleFont : font;
            label.fontSize=Mathf.RoundToInt(size*MenuScale);
            label.fontStyle=FontStyle.Normal;
            label.alignment=TextAnchor.MiddleCenter;
            label.resizeTextForBestFit=false;
            label.horizontalOverflow=HorizontalWrapMode.Wrap;
            label.verticalOverflow=VerticalWrapMode.Truncate;
            label.text=value;
            return label;
        }

        void Control(string id,Rect area,string value,Action run,bool primary=false,bool selectionMark=true)
        {
            bool selected=flow.Selection==id, hover=area.Contains(cursor);
            var label=MenuText(new Rect(area.x+18,area.y,area.width-36,area.height),
                value,primary ? 22 : 18,selected ? Ink : Paper,primary);
            area.height=Mathf.Max(area.height,Mathf.Ceil(label.preferredHeight)+22);
            label.rectTransform.sizeDelta=new Vector2(area.width-36,area.height);
            if (hover && held) label.rectTransform.anchoredPosition+=Vector2.down*2;
            Paint(selected ? Art.Aktion : primary ? Art.Start : hover ? Art.Schild : Art.Tafel,
                area.x,area.y,area.width,area.height,hover && held ? Color.gray : Color.white);
            if (selected && selectionMark)
                Box(area.x+31,area.center.y-8,12,12,Ink).rectTransform.localRotation=Quaternion.Euler(0,0,45);
            flow.Register(id,run);
            menuTargets.Add((id,area));
        }

        void Option(int slot,string label,Action action) => options.Add((slot,label,action));

        void RunOption(Action action)
        {
            action();
            // A nested confirmation or the field guide returns to this exact option.
            if (flow.Open && flow.Top==MenuPage.Workshop && !book) Dismiss();
        }

        void DrawMenu()
        {
            menuTargets.Clear();
            flow.BeginLayout();
            if (flow.Top==MenuPage.Main) DrawMain();
            else if (flow.Top==MenuPage.HomeError) DrawVillageError();
            else if (pendingSettings!=null) DrawSettings();
            else if (flow.Top==MenuPage.Dialog) DrawConfirmation();
            else if (SoloOpen) DrawSolo();
            else
            {
                float x=(width-1140)/2, y=(height-600)/2;
                Paint(Art.Tafel,x,y,1140,600);
                Paint(Art.Schild,x+30,y+22,1080,91);
                Paint(Art.Pilze,x+84,y+32,92,68);
                Paint(Art.Optionen,x+971,y+38,58,58);
                string title=flow.Top switch
                {
                    MenuPage.Workshop=>"missionHud.workshop.options",
                    MenuPage.TextSize=>"menu.size",
                    _=>"menu.preview"
                };
                MenuText(new Rect(x+180,y+29,780,76),T(title),26,Paper,true);
                Paint(Art.Pergament,x+384,y+126,722,432);
                if (flow.Top==MenuPage.Workshop) DrawWorkshop(x,y);
                else DrawTextSettings(x,y);
                Control("language",new Rect(x+38,y+364,316,72),
                    T(Current.Language=="de" ? "language.english" : "language.german"),Switch);
                Control("back",new Rect(x+38,y+454,316,78),T("missionHud.back.esc"),BackMenu);
            }
            flow.EndLayout();
            foreach (var target in menuTargets)
                if (target.id==flow.Focus)
                {
                    var r=target.area;
                    if (flow.Top==MenuPage.Main && menuTargets.IndexOf(target)<signCount)
                    {
                        Box(r.x-17,r.center.y-13,18,18,Ink).rectTransform.localRotation=Quaternion.Euler(0,0,-45);
                        Box(r.x-17,r.center.y-10,14,14,Mint).rectTransform.localRotation=Quaternion.Euler(0,0,-45);
                    }
                    else FocusFrame(new Rect(r.x-3,r.y-3,r.width+6,r.height+6));
                }
        }

        void DrawWorkshop(float x,float y)
        {
            if (poses[2]) Box(x+145,y+96,100,100,Color.white).sprite=poses[2];
            else Paint(Art.Feldbuch,x+155,y+116,80,56);
            Control("settings",new Rect(x+38,y+190,316,68),T("settings.title"),OpenSettings,true);
            Control("size",new Rect(x+38,y+268,316,76),T("menu.size"),()=>{
                draftSize=menuSize;
                PushMenu(MenuPage.TextSize,"scale"+draftSize,"scale"+draftSize);
            });
            Control("down",new Rect(x+426,y+161,89,61),T("menu.quieter"),()=>ChangeLevel(-10));
            MenuText(new Rect(x+522,y+154,446,75),EffectLevel==0 ? T("missionHud.effects.muted") :
                T("missionHud.effects",("level",EffectLevel)),18,Ink);
            Control("up",new Rect(x+975,y+161,89,61),T("menu.louder"),()=>ChangeLevel(10));
            options.Clear();
            menuItems?.Invoke();
            Option(6,Speech ? T("missionHud.quips.off") : T("missionHud.quips.on"),ToggleSpeech);
            options.Sort((a,b)=>a.slot.CompareTo(b.slot));
            float row=y+236;
            for (int i=0;i<options.Count;i+=2)
            {
                float bottom=row;
                for (int j=i;j<Math.Min(i+2,options.Count);j++)
                {
                    var item=options[j];
                    Control("option"+item.slot,new Rect(x+425+(j-i)*328,row,312,59),
                        item.label,()=>RunOption(item.run));
                    bottom=Mathf.Max(bottom,menuTargets[menuTargets.Count-1].area.yMax);
                }
                row=bottom+10;
            }
        }

        void ChooseSize(int size)
        {
            draftSize=size;
            flow.Select("scale"+size);
        }

        void DrawTextSettings(float x,float y)
        {
            bool preview=flow.Top==MenuPage.Preview;
            if (preview)
            {
                Paint(Art.Feldbuch,x+105,y+139,182,130);
                Control("apply",new Rect(x+38,y+276,316,72),T("menu.apply"),
                    ()=>PushMenu(MenuPage.Dialog,"cancel"),true);
            }
            else
            {
                Control("scale100",new Rect(x+38,y+150,316,78),T("menu.percent",("size",100)),()=>ChooseSize(100));
                Control("scale125",new Rect(x+38,y+246,316,78),T("menu.percent",("size",125)),()=>ChooseSize(125));
            }
            MenuText(new Rect(x+430,y+158,630,74),T("menu.sampleTitle",("size",draftSize)),22,Ink,true);
            // Give the paragraph priority over the decorative illustration.
            float bottom=preview ? y+516 : y+434;
            var body=MenuText(new Rect(x+440,y+236,610,0),
                T(preview ? "menu.sample" : "menu.hint"),18,Ink);
            float h=Mathf.Ceil(body.preferredHeight)+8;
            float spare=bottom-y-236-h;
            float icon=Mathf.Clamp(spare-12,0,96);
            if (icon>24) Paint(preview ? Art.Kessel : Art.Feldbuch,x+745-icon/2,y+236+(spare-icon)/2,icon,icon);
            body.rectTransform.sizeDelta=new Vector2(610,h);
            body.rectTransform.anchoredPosition=new Vector2(x+440,h-bottom);
            if (!preview)
                Control("preview",new Rect(x+542,y+446,406,72),T("menu.preview"),
                    ()=>PushMenu(MenuPage.Preview,"apply"),true);
        }

        void DrawConfirmation()
        {
            float x=width/2-390,y=height/2-170;
            Paint(Art.Tafel,x,y,780,340);
            Paint(Art.Pergament,x+24,y+22,732,186);
            MenuText(new Rect(x+62,y+34,656,102),accepted!=null ? question :
                T("menu.keep",("size",draftSize)),22,Ink,true);
            MenuText(new Rect(x+64,y+138,652,54),T(accepted!=null ?
                "missionHud.this.takes.effect.immediately" : "menu.scope"),16,Ink);
            Control("cancel",new Rect(x+46,y+226,330,74),T("missionHud.cancel.esc"),BackMenu);
            Control("confirm",new Rect(x+404,y+226,330,74),T("missionHud.confirm"),()=>{
                var action=accepted;
                if (action!=null) { Dismiss(); action(); }
                else
                {
                    menuSize=draftSize;
                    BackMenu();
                }
            },true);
        }
    }
}
