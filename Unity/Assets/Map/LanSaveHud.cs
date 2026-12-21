using static Grimbel.Map.Words;
using System;
using UnityEngine;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        CoopSession saveSession;
        Func<LanArchive.Entry,bool,bool> loadEntry;
        LanArchive.Entry[] choices;
        string saveName, saveNotice;
        int choice;
        bool replacing, approve;

        internal void OpenSaves(CoopSession session, bool load, Func<LanArchive.Entry,bool,bool> apply)
        {
            Dismiss();
            replacing=approve=false;
            saveSession=session;
            saveName="";
            saveNotice=null;
            loadEntry=apply;
            choices=null;
            if (load) RefreshSaves();
        }

        void RefreshSaves(string failedParty=null)
        {
            choice=0;
            try
            {
                choices=saveSession.Archive.Choices(out int skipped,failedParty);
                saveNotice=skipped>0 ? T("lanSaveHud.skipped.damaged.or.incompatible.saves", ("count", skipped)) : null;
                if (failedParty!=null)
                    saveNotice=choices.Length>0 && choices[0].Party==failedParty
                        ? T("lanSaveHud.load.failed.last.valid.save")
                        : T("lanSaveHud.no.valid.save.remains.for");
            }
            catch (Exception ex) when (LanArchive.FileError(ex))
            {
                choices=Array.Empty<LanArchive.Entry>();
                saveNotice=T("lanSaveHud.cannot.read.saves.check.storage");
            }
        }

        void MoveSave(int direction)
        {
            if (choices.Length>0) choice=(choice+direction+choices.Length)%choices.Length;
        }

        void ConfirmSave()
        {
            if (choices==null)
            {
                if (string.IsNullOrWhiteSpace(saveName)) { saveNotice=T("lanSaveHud.enter.a.name"); return; }
                if (saveSession.Store(SaveReason.Manual,saveName)) Dismiss();
                else saveNotice=T("lanSaveHud.save.failed.check.free.space");
            }
            else if (choices.Length>0)
            {
                var selected=choices[choice];
                if (selected.NeedsConfirmation && !replacing)
                {
                    replacing=true;
                    approve=false;
                    return;
                }
                bool confirmed=replacing;
                replacing=false;
                if (loadEntry(selected,confirmed)) Dismiss();
                else if (confirmed) saveNotice=T("profile.failed");
                else RefreshSaves(selected.Party);
            }
        }

        internal void SaveInput(Func<KeyCode,bool> down,string typed)
        {
            if (replacing)
            {
                if (down(KeyCode.Escape)) replacing=false;
                else if (down(KeyCode.Tab) || down(KeyCode.LeftArrow) || down(KeyCode.RightArrow)) approve=!approve;
                else if (down(KeyCode.Return) || down(KeyCode.KeypadEnter))
                {
                    if (approve) ConfirmSave();
                    else replacing=false;
                }
                return;
            }
            if (down(KeyCode.Escape)) { Dismiss(); return; }
            if (choices==null)
            {
                foreach (char c in typed)
                {
                    if (c=='\b' && saveName.Length>0) saveName=saveName.Substring(0,saveName.Length-1);
                    else if (saveName.Length<24 && !char.IsControl(c) && !char.IsSurrogate(c) && c!='<' && c!='>') saveName+=c;
                }
            }
            else if (down(KeyCode.UpArrow) || down(KeyCode.LeftArrow)) MoveSave(-1);
            else if (down(KeyCode.DownArrow) || down(KeyCode.RightArrow) || down(KeyCode.Tab)) MoveSave(1);
            if (down(KeyCode.Return) || down(KeyCode.KeypadEnter)) ConfirmSave();
        }

        void DrawSaves()
        {
            bool load=choices!=null;
            float x=width/2-390,y=height/2-165;
            Panel(x,y,780,330);
            if (replacing)
            {
                var e=choices[choice];
                Label(x+28,y+20,724,T("profile.replace",("party",e.Party.Substring(0,6))),25,Gold,true,true);
                Label(x+30,y+74,720,T("profile.reserved",("name",e.PreviousName),
                    ("id",e.PreviousProfile.Substring(0,10))),20,Paper,true,true);
                Label(x+30,y+111,720,T("profile.new",("name",e.CandidateName),
                    ("id",e.CandidateProfile.Substring(0,10))),20,Paper,true,true);
                Label(x+26,y+162,728,T("profile.scope"),18,Coral,true,true);
                Label(x+26,y+198,728,T("profile.keys"),17,Soft,false,true);
                Button(x+414,y+249,310,52,T("lanSaveHud.back.esc"),()=>replacing=false,!approve);
                Button(x+56,y+249,310,52,T("profile.confirm"),ConfirmSave,approve);
                return;
            }
            Label(x+30,y+22,720,load ? T("lanSaveHud.lan.load.game") : T("lanSaveHud.lan.save.game"),26,Gold,true,true);
            Label(x+30,y+69,720,load ? T("lanSaveHud.matching.games.use.arrow.keys") :
                T("lanSaveHud.enter.a.name.saves.stay"),17,Soft,false,true);
            Sign(x+40,y+106,700,54);
            string value=!load ? saveName+"|" : choices.Length==0 ? T("lanSaveHud.no.matching.save") : choices[choice].Label;
            Label(x+53,y+120,674,value,18,Paper,true,true);
            if (load && choices.Length>0)
            {
                Button(x+44,y+166,150,40,T("lanSaveHud.previous"),()=>MoveSave(-1));
                Label(x+210,y+173,360,T("lanSaveHud.of.replaces.current.game", ("index", choice+1), ("total", choices.Length)),16,Soft,false,true);
                Button(x+586,y+166,150,40,T("lanSaveHud.next"),()=>MoveSave(1));
            }
            if (saveNotice!=null) Label(x+28,y+213,724,saveNotice,16,Coral,true,true);
            Button(x+105,y+251,262,50,T("lanSaveHud.back.esc"),Dismiss);
            if (!load || choices.Length>0)
                Button(x+413,y+251,262,50,load ? T("lanSaveHud.load.enter") : T("lanSaveHud.save.enter"),ConfirmSave,true);
        }
    }
}
