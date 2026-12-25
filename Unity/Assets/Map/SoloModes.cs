using System;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Map.Words;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    public sealed partial class MissionView
    {
        internal Action PrepareFreePlay(string map, string goal, MissionRules rules)
        {
            if (!CanUseSolo || LocalSaves.Active==null || map!=LastGap.Id || goal!="cauldron")
                throw new InvalidOperationException();
#if GTD_G7
            var next=new MissionEarth(rules);
            var game=next.Game;
#else
            var game=GameSimulation.CreateMission(758,new Materials(6,2),rules);
#endif
            return ()=>
            {
#if GTD_G7
                terrain?.Hide();
                terrain=next;
#endif
                StartSoloParty();
                DisplayGame(game);
            };
        }
    }

    internal sealed partial class MissionHud
    {
        static readonly string[] difficultyKeys={"relaxed","normal","hard","chaotic"};
        static readonly int[] protectionSeconds={600,300,180,60};
        static readonly string[] challenges={"bridge","generator","houses"};
        static readonly string[] lessons={"build","roads","defend"};
        const string CauldronGoal="cauldron";
        readonly string freeMap=LastGap.Id;
        string freeGoal, campaignProblem;
        int difficulty, challenge, lesson;
        int? campaignCompleted;

        bool IsModePage => flow.Top is MenuPage.FreePlay or MenuPage.Challenges or MenuPage.Endless or MenuPage.Lessons;

        void OpenModeSelection()
        {
            difficulty=1;
            challenge=lesson=0;
            freeGoal=CauldronGoal;
            RefreshModePreview();
        }

        void RefreshModePreview()
        {
            campaignProblem=null;
            campaignCompleted=null;
            try { if (soloArchive.Active!=null) campaignCompleted=soloArchive.ReadCampaignProgress().Completed; }
            catch (Exception ex) when (SoloArchive.FileError(ex))
            {
                campaignProblem="modes.campaignUnreadable";
            }
        }

        void DrawModeSelection(float x,float y)
        {
            void Row(int index,string id,string key,Action action) =>
                Control(id,new Rect(x+50,y+125+index*63,398,58),T(key),action);
            Row(0,"campaign","modes.campaign",OpenCampaignSelection);
            Row(1,"free","modes.free",()=>PushMenu(MenuPage.FreePlay,"difficulty"));
            Row(2,"challenges","modes.challenges",()=>PushMenu(MenuPage.Challenges,"bridge","bridge"));
            Row(3,"endless","modes.endless",()=>PushMenu(MenuPage.Endless,"back"));
            Row(4,"load","solo.load",()=>{
                if (soloArchive.Active==null) OpenProfiles();
                else OpenList();
            });
            Row(5,"lessons","modes.lessons",()=>PushMenu(MenuPage.Lessons,"build","build"));

            PictureAt(Picture.Gap,new Rect(x+504,y+141,594,190),Art.Bauplatz);
            var active=soloArchive.Active;
            if (active!=null)
                MenuText(new Rect(x+517,y+334,568,42),active.Name,20,Ink,true);
            string campaign=campaignProblem!=null ? T(campaignProblem) :
                campaignCompleted.HasValue ? T("campaign.progress",("count",campaignCompleted.Value)) : T("modes.campaignEmpty");
            MenuText(new Rect(x+518,y+379,566,108),campaign,18,Ink);
            Control("profiles",new Rect(x+386,y+578,346,74),T("solo.profiles"),OpenProfiles);
        }

        void DrawModePage(float x,float y)
        {
            void Row(int index,string id,string key,Action action) =>
                Control(id,new Rect(x+50,y+136+index*83,398,72),T(key),action);
            void Detail(Picture picture,Art icon,string key,string extra=null)
            {
                PictureAt(picture,new Rect(x+521,y+142,558,177),icon);
                MenuText(new Rect(x+510,y+327,582,157),T(key)+(extra==null ? "" : "\n"+extra),20,Ink);
            }

            switch (flow.Top)
            {
                case MenuPage.FreePlay:
                    MenuText(new Rect(x+49,y+129,399,58),T("modes.map",("map",T("workshopBar.the.last.gap"))),18,Paper);
                    MenuText(new Rect(x+49,y+193,399,58),T("modes.goal",("goal",T("modes.cauldron"))),18,Paper);
                    Control("difficulty",new Rect(x+50,y+265,398,74),
                        T("modes.difficulty",("level",T("modes."+difficultyKeys[difficulty]))),
                        ()=>difficulty=(difficulty+1)%difficultyKeys.Length);
                    Row(3,"random","modes.random",()=>{
                        // Last Gap currently supports one solo objective at every offered protection time.
                        freeGoal=CauldronGoal;
                    });
                    Detail(Picture.Gap,Art.Kessel,"modes.cauldronDetail",
                        T("modes.protection",("count",protectionSeconds[difficulty]/60)));
                    if (soloArchive.Active==null)
                    {
                        MenuText(new Rect(x+50,y+508,1060,65),T("solo.choose"),17,Gold);
                        Control("profiles",new Rect(x+744,y+578,368,74),T("solo.profiles"),OpenProfiles);
                    }
                    else
                        Control("start",new Rect(x+744,y+578,368,74),T("modes.start"),()=>{
                            var rules=new MissionRules { BuildSeconds=protectionSeconds[difficulty] };
                            string map=freeMap, goal=freeGoal;
                            soloView.ShowSoloLoad("loading.map",()=>soloView.PrepareFreePlay(map,goal,rules),
                                ()=>soloMessage="modes.startFailed");
                        },true);
                    break;
                case MenuPage.Challenges:
                    for (int i=0;i<challenges.Length;i++)
                    {
                        int pick=i;
                        string id=challenges[i];
                        Row(i,id,"modes."+id,()=>{challenge=pick; flow.Select(id);});
                    }
                    Detail(challenge==0 ? Picture.Ice : Picture.Gap,Art.Bauplatz,"modes."+challenges[challenge]+"Detail");
                    break;
                case MenuPage.Endless:
                    Detail(Picture.Tower,Art.Kessel,"modes.endlessDetail");
                    break;
                case MenuPage.Lessons:
                    for (int i=0;i<lessons.Length;i++)
                    {
                        int pick=i;
                        string id=lessons[i];
                        Row(i,id,"modes."+id,()=>{lesson=pick; flow.Select(id);});
                    }
                    Detail(lesson==2 ? Picture.Tower : Picture.Gap,Art.Feldbuch,"modes."+lessons[lesson]+"Detail");
                    break;
            }
            if (flow.Top!=MenuPage.FreePlay)
                MenuText(new Rect(x+50,y+508,1060,65),T("modes.unavailable"),18,Gold);
        }
    }
}
