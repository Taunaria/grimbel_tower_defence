using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Grimbel.Map.Words;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        MissionView soloView;
        SoloArchive soloArchive;
        SoloArchive.Entry[] allSaves, rows;
        SoloArchive.Entry selectedSave;
        readonly Dictionary<SoloArchive.Entry,Sprite> thumbnails=new();
        int profileIndex, figure, firstRow, parentRow;
        string profileName, soloMessage;
        bool capturing;
        internal bool SoloOpen => soloView!=null;
        internal void HideForPicture(bool hidden) => canvas.enabled=!hidden;

        internal void OpenSolo(MissionView view,MenuPage page)
        {
            if (!view.CanUseSolo) return;
            soloView=view;
            PushMenu(MenuPage.Solo,page==MenuPage.Saves ? "load" : "profiles");
            try { soloArchive=view.LocalSaves; }
            catch (Exception ex) when (SoloArchive.FileError(ex)) { soloMessage="solo.unreadable"; return; }
            if (AtMain && page==MenuPage.Profiles) flow.Back();
            if (AtMain && page==MenuPage.Solo)
            {
                OpenModeSelection();
                return;
            }
            if (page==MenuPage.Profiles || soloArchive.Active==null) OpenProfiles();
            else if (page==MenuPage.Saves) OpenList();
        }

        void ClearPictures()
        {
            foreach (var sprite in thumbnails.Values)
                if (sprite)
                {
                    GapView.Release(sprite.texture);
                    GapView.Release(sprite);
                }
            thumbnails.Clear();
        }

        void CloseSolo()
        {
            ClearPictures();
            soloView=null;
            soloArchive=null;
            allSaves=rows=null;
            selectedSave=null;
            profileName=soloMessage=null;
        }

        void LeaveSoloPage()
        {
            if (flow.Top==MenuPage.Solo) CloseSolo();
            else if (flow.Top==MenuPage.Backups)
            {
                firstRow=parentRow;
                SelectRows(null);
            }
            else if (flow.Top==MenuPage.Saves) ClearPictures();
            if (flow.Top!=MenuPage.Dialog) soloMessage=null;
        }

        void OpenProfiles()
        {
            int index=soloArchive.Profiles.ToList().IndexOf(soloArchive.Active);
            firstRow=Math.Max(0,index)/3*3;
            PushMenu(MenuPage.Profiles,index<0 ? "new" : "profile"+index);
            ChooseProfile(Math.Max(0,index));
        }

        void ChooseProfile(int index)
        {
            profileIndex=index;
            var selected=soloArchive.Profiles.ElementAtOrDefault(index);
            profileName=selected?.Name ?? "";
            figure=selected?.Figure ?? 0;
            flow.Select(selected==null ? "new" : "profile"+index);
            soloMessage=null;
        }

        bool Creating => flow.Top==MenuPage.Profiles && profileIndex==soloArchive.Profiles.Count;

        internal void TypeName(string typed)
        {
            foreach (char c in typed)
            {
                if (c=='\b' && profileName.Length>0) profileName=profileName.Substring(0,profileName.Length-1);
                else if (profileName.Length<16 && (char.IsLetterOrDigit(c) || c==' ' || c=='-' || c=='\''))
                    profileName+=c;
            }
        }

        bool ReadSolo(Func<KeyCode,bool> down)
        {
            if (capturing) return true;
            if (!Creating) return false;
            TypeName(UnityEngine.Input.inputString);
            return down(KeyCode.Space);
        }

        void ApplyProfile()
        {
            if (!SoloArchive.ValidName(profileName.Trim())) { soloMessage="solo.invalid"; return; }
            try
            {
                soloArchive.Apply(profileIndex,profileName,figure);
                soloView.BindFirstProfile();
                BackMenu();
                if (AtMain && flow.Top==MenuPage.Solo) RefreshModePreview();
                else if (flow.Top==MenuPage.Campaigns) RefreshCampaignProgress();
            }
            catch (Exception ex) when (SoloArchive.FileError(ex)) { soloMessage="solo.writeError"; }
        }

        void OpenList()
        {
            try { allSaves=soloArchive.List(); }
            catch (Exception ex) when (SoloArchive.FileError(ex)) { soloMessage="solo.unreadable"; return; }
            firstRow=parentRow=0;
            soloMessage=null;
            PushMenu(MenuPage.Saves,allSaves.Length>0 ? "entry0" : "back");
            SelectRows(null);
        }

        void SelectRows(string party)
        {
            rows=party==null ? allSaves.GroupBy(e=>e.Party).Select(g=>g.First()).ToArray() :
                allSaves.Where(e=>e.Party==party).Skip(1).ToArray();
            selectedSave=rows.ElementAtOrDefault(firstRow);
            ClearPictures();
        }

        void Backups()
        {
            parentRow=Array.IndexOf(rows,selectedSave);
            string party=selectedSave.Party;
            PushMenu(MenuPage.Backups,"entry0");
            firstRow=0;
            SelectRows(party);
            soloMessage=null;
        }

        void LoadSelected()
        {
            var entry=selectedSave;
            soloView.ShowSoloLoad("loading.resume",()=>soloView.PrepareSoloRestore(entry),()=>{
                entry.Broken=true;
                ClearPictures();
                soloMessage="loading.failed";
            });
        }

        Sprite SlotPicture(SoloArchive.Entry entry)
        {
            if (entry.Broken) return null;
            if (thumbnails.TryGetValue(entry,out var sprite)) return sprite;
            var texture=new Texture2D(2,2);
            try
            {
                if (texture.LoadImage(soloArchive.Picture(entry),true))
                    sprite=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),Vector2.one*.5f);
            }
            catch (Exception ex) when (SoloArchive.FileError(ex) || ex is UnityException) { }
            if (!sprite) GapView.Release(texture);
            thumbnails[entry]=sprite;
            return sprite;
        }

        // Portraits use the three unlettered medallions in the existing A2 artwork.
        void Portrait(int variant,float x,float y,float side)
        {
            ArtPart("Assignment",new Rect(variant==2 ? 520 : 139,variant==1 ? 346 : 281,70,70),
                new Rect(x,y,side,side));
        }

        string ProfileLabel(int index)
        {
            var profile=soloArchive.Profiles[index];
            return T("solo.number",("number",index+1),("name",profile.Name));
        }

        void DrawSolo()
        {
            float x=(width-1160)/2,y=(height-680)/2;
            Paint(Art.Tafel,x,y,1160,680);
            Paint(Art.Schild,x+32,y+21,1096,96);
            Paint(Art.Pilze,x+84,y+35,88,64);
            string title=flow.Top switch
            {
                MenuPage.Profiles=>"solo.profiles", MenuPage.Saves=>"solo.saves",
                MenuPage.Backups=>"solo.backups", MenuPage.FreePlay=>"modes.free",
                MenuPage.Challenges=>"modes.challenges", MenuPage.Endless=>"modes.endless",
                MenuPage.Lessons=>"modes.lessons",
                MenuPage.Campaigns=>"campaign.choose", MenuPage.Region=>"campaign.region",
                MenuPage.Briefing=>"campaign.briefing", MenuPage.Market=>"campaign.market", _=>"solo.title"
            };
            MenuText(new Rect(x+184,y+30,742,77),T(title),28,Paper,true);
            Control("language",new Rect(x+936,y+37,172,62),
                T(Current.Language=="de" ? "language.english" : "language.german"),Switch);
            if (!IsCampaignPage) Paint(Art.Pergament,x+480,y+126,643,382);
            if (soloArchive!=null)
            {
                if (flow.Top==MenuPage.Profiles) DrawProfiles(x,y);
                else if (flow.Top==MenuPage.Solo)
                {
                    if (AtMain) DrawModeSelection(x,y);
                    else DrawLocalGame(x,y);
                }
                else if (IsModePage) DrawModePage(x,y);
                else if (IsCampaignPage) DrawCampaignPage(x,y);
                else DrawSlots(x,y);
            }
            if (soloMessage!=null)
                MenuText(new Rect(x+50,y+508,1060,65),T(soloMessage),17,Gold);
            Control("back",new Rect(x+43,y+578,305,74),T(IsCampaignPage ? CampaignBackKey : "missionHud.back.esc"),BackMenu);
        }

        void DrawLocalGame(float x,float y)
        {
            Control("profiles",new Rect(x+49,y+150,405,78),T("solo.profiles"),OpenProfiles);
            if (!AtMain)
                Control("main",new Rect(x+372,y+578,348,74),T("main.title"),()=>{
                    var caller=soloView;
                    Ask(T("main.discard"),()=>caller.OpenMainMenu("solo"));
                });
            var activeProfile=soloArchive.Active;
            if (activeProfile==null) { soloMessage="solo.choose"; return; }
            int index=soloArchive.Profiles.ToList().IndexOf(activeProfile);
            Portrait(activeProfile.Figure,x+727,y+164,148);
            MenuText(new Rect(x+526,y+326,550,54),ProfileLabel(index),23,Ink,true);
            MenuText(new Rect(x+526,y+380,550,85),T("workshopBar.the.last.gap"),20,Ink);
            Control("load",new Rect(x+49,y+239,405,78),T("solo.load"),OpenList);
            Control("restart",new Rect(x+49,y+328,405,78),T("solo.restart"),()=>
                Ask(T("missionView.discard.game.and.restart"),soloView.Restart));
            Control("home",new Rect(x+49,y+417,405,78),T("workshopBar.home.village"),()=>OpenCampaignHome(soloView));
            if (!soloView.OwnsMission)
            {
                soloMessage ??= "solo.other";
                return;
            }
            Control("save",new Rect(x+744,y+578,368,74),T("solo.save"),()=>{
                capturing=true;
                soloView.SaveSolo(ok=>{
                    capturing=false;
                    soloMessage=ok ? "solo.saved" : "solo.writeError";
                });
            },true);
        }

        void Pager(float x,float y,int count,Action<int> choose)
        {
            if (count<=3) return;
            void MoveRows(int delta)
            {
                firstRow=(firstRow+delta+count)%count;
                choose(firstRow);
            }
            Control("prev",new Rect(x+48,y+409,195,66),T("solo.previous"),()=>MoveRows(-1));
            Control("next",new Rect(x+254,y+409,195,66),T("solo.next"),()=>MoveRows(1));
        }

        void DrawProfiles(float x,float y)
        {
            int count=soloArchive.Profiles.Count;
            for (int i=0;i<Math.Min(3,count);i++)
            {
                int index=(firstRow+i)%count;
                float top=y+129+i*90;
                Portrait(soloArchive.Profiles[index].Figure,x+48,top+7,68);
                Control("profile"+index,new Rect(x+120,top,343,82),ProfileLabel(index),()=>ChooseProfile(index));
            }
            Pager(x,y,count,ChooseProfile);
            Control("new",new Rect(x+380,y+578,348,74),T("solo.new"),()=>ChooseProfile(count));
            Control("apply",new Rect(x+755,y+578,352,74),T("menu.apply"),ApplyProfile,true);
            MenuText(new Rect(x+527,y+150,550,57),Creating ? T("solo.name",("name",profileName+"|")) :
                ProfileLabel(profileIndex),21,Ink,true);
            Portrait(figure,x+734,y+210,135);
            MenuText(new Rect(x+536,y+345,530,48),T("solo.figure"),17,Ink);
            for (int n=0;n<3;n++)
            {
                int choice=n;
                float at=x+598+n*148;
                Paint(n==figure ? Art.Aktion : Art.Tafel,at,y+391,112,84);
                Portrait(n,at+23,y+400,66);
                if (n==figure) Box(at+9,y+429,10,10,Ink).rectTransform.localRotation=Quaternion.Euler(0,0,45);
                string id="figure"+n;
                flow.Register(id,()=>figure=choice);
                menuTargets.Add((id,new Rect(at,y+391,112,84)));
            }
            if (soloMessage==null)
                MenuText(new Rect(x+50,y+508,1060,65),T(Creating ? "solo.editHint" : "solo.hint"),17,Soft);
        }

        void DrawSlots(float x,float y)
        {
            if (selectedSave==null)
            {
                soloMessage="solo.empty";
                Paint(Art.Feldbuch,x+701,y+227,200,170);
                return;
            }
            flow.Select("entry"+Array.IndexOf(rows,selectedSave));
            for (int i=0;i<Math.Min(3,rows.Length);i++)
            {
                int index=(firstRow+i)%rows.Length;
                var entry=rows[index];
                float top=y+129+i*90;
                var thumb=SlotPicture(entry);
                if (thumb) Box(x+43,top+12,100,58,Color.white).sprite=thumb;
                else Paint(Art.Gesperrt,x+57,top+9,66,66);
                Control("entry"+index,new Rect(x+151,top,313,82),T("solo.time",("time",entry.Utc.ToLocalTime())),
                    ()=>selectedSave=entry);
            }
            Pager(x,y,rows.Length,i=>{ ClearPictures(); selectedSave=rows[i]; });
            var picture=SlotPicture(selectedSave);
            if (picture)
            {
                var image=Box(x+559,y+155,486,226,Color.white);
                image.sprite=picture;
                image.preserveAspect=true;
            }
            else MenuText(new Rect(x+529,y+205,546,108),T(selectedSave.Broken ? "solo.broken" : "solo.noImage"),19,Ink);
            MenuText(new Rect(x+518,y+384,568,53),T("workshopBar.the.last.gap"),22,Ink,true);
            MenuText(new Rect(x+517,y+437,570,47),T("solo.details",("profile",ProfileLabel(
                soloArchive.Profiles.ToList().IndexOf(soloArchive.Active)))),17,Ink);
            if (flow.Top==MenuPage.Saves && allSaves.Any(e=>e.Party==selectedSave.Party && e!=selectedSave))
                Control("backups",new Rect(x+374,y+578,344,74),T("solo.backups"),Backups);
            if (!selectedSave.Broken)
            {
                Control("play",new Rect(x+748,y+578,360,74),T("solo.load"),LoadSelected,true);
                MenuText(new Rect(x+50,y+508,1060,65),T("solo.replace",("wave",selectedSave.Wave)),17,Gold);
            }
        }
    }
}
