using System;
using UnityEngine;
using static Grimbel.Map.Words;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        static readonly string[] Categories={"graphics","audio","controls","game","hud","access","language"};
        static string S(string key) => T("settings."+key);
        static string Percent(int value) => T("menu.percent",("size",value));
        static int Next(int value,params int[] values) => values[(Array.IndexOf(values,value)+1)%values.Length];

        void DrawSettings()
        {
            if (flow.Top!=MenuPage.Settings) { SettingsDialog(); return; }
            var d=pendingSettings;
            float x=(width-1180)/2,y=(height-696)/2;
            Paint(Art.Tafel,x,y,1180,696);
            Paint(Art.Schild,x+36,y+20,1108,92);
            Paint(Art.Optionen,x+79,y+36,60,60);
            if (poses[2]) Box(x+986,y+12,100,100,Color.white).sprite=poses[2];
            else Paint(Art.Pilze,x+977,y+17,112,96);
            MenuText(new Rect(x+160,y+26,860,78),errorKey==null ? S("title") : T(errorKey),errorKey==null?26:17,Paper,true);
            Paint(Art.Pergament,x+368,y+118,778,461);
            for (int i=0;i<Categories.Length;i++)
            {
                int page=i;
                Control("cat"+i,new Rect(x+37,y+121+65*i,303,57),S(Categories[i]),()=>{
                    category=page;
                    flow.Select("cat"+page);
                    errorKey=null;
                });
            }
            float row=y+138;
            void Value(string id,string label,string value,Action change)
            {
                MenuText(new Rect(x+396,row,369,57),label,17,Ink);
                if (change!=null) Control(id,new Rect(x+782,row,325,55),value,change);
                else MenuText(new Rect(x+782,row,325,55),value,16,Ink);
                row+=60;
            }
            void Toggle(string name,bool value,Action change) => Value(name,S(name),S(value?"on":"off"),change);
            void Level(string name,int value,Action<int> change)
            {
                MenuText(new Rect(x+395,row,365,56),S(name),17,Ink);
                Control(name+"Less",new Rect(x+782,row,76,54),"–",()=>change(Math.Max(0,value-10)));
                MenuText(new Rect(x+864,row,154,43),Percent(value),18,Ink);
                Box(x+870,row+43,145,5,Ink);
                if (value>0) Box(x+870,row+43,1.45f*value,5,new Color32(42,112,56,255));
                Control(name+"More",new Rect(x+1030,row,76,54),"+",()=>change(Math.Min(100,value+10)));
                row+=60;
            }
            void Note(string text,bool dark=false)
            {
                if (dark) Box(x+400,row+5,710,84,Color.black);
                MenuText(new Rect(x+409,row+6,692,82),text,17,dark?Color.white:Ink,true);
            }
            void Language(bool subtitle)
            {
                string code=subtitle ? d.subtitle : d.language;
                string id=subtitle ? "subLang" : "textLang";
                Value(id,S(id),T(code=="de"?"language.german":"language.english"),()=>{
                    string next=code=="de" ? "en" : "de";
                    if (subtitle) d.subtitle=next;
                    else { d.language=next; PreviewLanguage(next); }
                });
            }
            switch(category)
            {
                case 0:
                    if (!advanced)
                    {
                        Value("resolution",S("resolution"),Resolution(d),()=>{
                            var r=resolutions[(Array.IndexOf(resolutions,new Vector2Int(d.width,d.height))+1)%resolutions.Length];
                            d.width=r.x;
                            d.height=r.y;
                        });
                        Toggle("full",d.full,()=>d.full=!d.full);
                        Value("quality",S("quality"),T("settings.tier",("n",d.quality+1)),
                            ()=>d.quality=(d.quality+1)%QualitySettings.names.Length);
                        Value("fps",S("fps"),d.sync!=0 ? S("sync") : d.fps<=0 ? S("auto") : d.fps.ToString(),
                            ()=>{ d.sync=0; d.fps=Next(d.fps,-1,30,60,120); });
                        Toggle("sync",d.sync!=0,()=>d.sync=d.sync==0?1:0);
                    }
                    else
                    {
                        Toggle("shadow",d.shadows,()=>d.shadows=!d.shadows);
                        Toggle("aa",d.aa,()=>d.aa=!d.aa);
                        Toggle("bloom",d.bloom,()=>d.bloom=!d.bloom);
                    }
                    Control("advanced",new Rect(x+460,row+7,586,64),S(advanced?"basic":"advanced"),()=>advanced=!advanced);
                    break;
                case 1:
                    Level("master",d.master,v=>d.master=v);
                    Level("music",d.music,v=>d.music=v);
                    Level("effects",d.effects,v=>d.effects=v);
                    Level("voice",d.voice,v=>d.voice=v);
                    Level("ambient",d.ambience,v=>d.ambience=v);
                    Value("sample",S("onlyEffects"),S("test"),TestSound);
                    if (sample) sample.volume=d.Gain;
                    break;
                case 2:
                    for (int i=0;i<Actions.Length;i++)
                    {
                        int index=i;
                        Value("key"+i,T(Actions[i]),DraftKey(i),()=>{
                            binding=index;
                            PushMenu(MenuPage.Bind,"cancel");
                        });
                    }
                    Note(S("assign"));
                    break;
                case 3:
                    Value("autosave",S("autosave"),d.saveMinutes==0?S("off"):T("settings.minutes",("n",d.saveMinutes)),
                        ()=>d.saveMinutes=Next(d.saveMinutes,0,5,10,15));
                    Toggle("hints",d.hints,()=>d.hints=!d.hints);
                    Toggle("warnings",d.warnings,()=>d.warnings=!d.warnings);
                    Toggle("edge",d.edge,()=>d.edge=!d.edge);
                    Value("speed",S("speed"),Percent(d.speed),()=>d.speed=Next(d.speed,50,75,100,125,150));
                    Toggle("speech",d.speech,()=>d.speech=!d.speech);
                    break;
                case 4:
                    Value("scale",S("scale"),Percent(d.hud),()=>d.hud=Next(d.hud,80,90,100));
                    Value("map",S("map"),S(d.map==0?"off":d.map==1?"left":"right"),()=>d.map=Next(d.map,0,1,2));
                    Value("bars",S("bars"),S(d.bars==0?"off":d.bars==1?"hurt":"on"),()=>d.bars=Next(d.bars,0,1,2));
                    Toggle("resources",d.resources,()=>d.resources=!d.resources);
                    Toggle("progress",d.progress,()=>d.progress=!d.progress);
                    var preview=d.progress ? T("settings.example",("percent",Percent(65))) : T("workshopBar.wall");
                    if (d.contrast) Box(x+400,row+5,710,84,Color.black);
                    MenuText(new Rect(x+409,row+6,692,82),preview,Mathf.RoundToInt(20*d.hud*.01f),
                        d.contrast ? Color.white : Ink,true);
                    break;
                case 5:
                    Value("size",S("size"),Percent(d.size),()=>d.size=Next(d.size,100,125));
                    Toggle("contrast",d.contrast,()=>d.contrast=!d.contrast);
                    Toggle("reduced",d.reduced,()=>d.reduced=!d.reduced);
                    Toggle("captions",d.captions,()=>d.captions=!d.captions);
                    Toggle("symbols",d.symbols,()=>d.symbols=!d.symbols);
                    Note((d.symbols?"!  ":"")+S("warning"),d.contrast);
                    break;
                case 6:
                    Language(false);
                    Value("track",S("track"),S("noVoice"),null);
                    Toggle("captions",d.captions,()=>d.captions=!d.captions);
                    Language(true);
                    Note(d.captions ? Current.Localized(d.subtitle,"settings.warning") : S("subOff"),d.contrast);
                    break;
            }
            Control("back",new Rect(x+41,y+593,303,73),T("missionHud.back.esc"),BackMenu);
            Control("defaults",new Rect(x+375,y+593,358,73),S("defaults"),()=>{
                d.ResetCategory(category,defaults);
                PreviewLanguage(d.language);
            });
            Control("apply",new Rect(x+762,y+593,374,73),T("menu.apply"),ApplySettings,true);
        }

        static string Mode(WorkshopSettings s) =>
            T("settings.mode",("mode",S(s.full?"full":"window")),("resolution",Resolution(s)));

        static string Resolution(WorkshopSettings s) => T("settings.pixels",("w",s.width),("h",s.height));

        void SettingsDialog()
        {
            float x=(width-880)/2,y=(height-448)/2;
            Paint(Art.Tafel,x,y,880,448);
            Paint(Art.Pergament,x+24,y+105,832,204);
            string title,detail,confirm=null;
            switch(flow.Top)
            {
                case MenuPage.Bind:
                    title=T(Actions[binding]);
                    detail=S(errorKey==null?"press":"reserved");
                    break;
                case MenuPage.Conflict:
                    title=S("taken");
                    string Change(int a,int b)=>T("settings.change",("action",T(Actions[a])),("old",DraftKey(a)),("new",DraftKey(b)));
                    detail=Change(binding,conflict)+"\n"+Change(conflict,binding);
                    confirm=S("swap");
                    break;
                case MenuPage.Display:
                    title=S("keep");
                    detail=T("settings.restore",("new",Mode(pendingSettings)),("break","\n"),("old",Mode(Settings)))+"\n"+
                        T("display.remaining",("count",Math.Max(0,(int)Math.Ceiling(deadline-Time.realtimeSinceStartupAsDouble))));
                    confirm=S("retain");
                    break;
                default:
                    title=S("discard");
                    detail=S("dirty");
                    confirm=S("throwAway");
                    break;
            }
            MenuText(new Rect(x+45,y+15,790,86),title,24,Paper,true);
            MenuText(new Rect(x+61,y+116,758,183),detail,21,Ink);
            Control("cancel",new Rect(x+43,y+330,379,82),flow.Top==MenuPage.Discard ? S("edit") :
                flow.Top==MenuPage.Display ? S("revert") : T("missionHud.cancel.esc"),BackMenu);
            if (confirm!=null) Control("confirm",new Rect(x+458,y+330,379,82),confirm,ConfirmSettingsDialog,true);
        }
    }
}
