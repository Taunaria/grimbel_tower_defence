using System;
using UnityEngine;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        CoopSession saveSession;
        Func<LanArchive.Entry,bool> loadEntry;
        LanArchive.Entry[] choices;
        string saveName, saveNotice;
        int choice;

        internal void OpenSaves(CoopSession session, bool load, Func<LanArchive.Entry,bool> apply)
        {
            Dismiss();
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
                saveNotice=skipped>0 ? $"{skipped} beschädigte oder unpassende Stände übersprungen" : null;
                if (failedParty!=null)
                    saveNotice=choices.Length>0 && choices[0].Party==failedParty
                        ? "Laden fehlgeschlagen · letzter gültiger Stand ausgewählt"
                        : "Für diese Partie ist kein gültiger Stand mehr verfügbar.";
            }
            catch (Exception ex) when (LanArchive.FileError(ex))
            {
                choices=Array.Empty<LanArchive.Entry>();
                saveNotice="Spielstände nicht lesbar. Bitte Speicherort prüfen.";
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
                if (string.IsNullOrWhiteSpace(saveName)) { saveNotice="Bitte einen Namen eingeben."; return; }
                if (saveSession.Store(SaveReason.Manual,saveName)) Dismiss();
                else saveNotice="Sichern fehlgeschlagen. Speicherplatz prüfen oder mit Esc zurück.";
            }
            else if (choices.Length>0)
            {
                var selected=choices[choice];
                if (loadEntry(selected)) Dismiss();
                else RefreshSaves(selected.Party);
            }
        }

        internal void SaveInput(Func<KeyCode,bool> down,string typed)
        {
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
            Label(x+30,y+22,720,load ? "LAN · Spielstand laden" : "LAN · Spielstand sichern",26,Gold,true,true);
            Label(x+30,y+69,720,load ? "Passende Partien · Auswahl mit den Pfeiltasten" :
                "Name eingeben · jeder Stand bleibt einzeln erhalten",17,Soft,false,true);
            Sign(x+40,y+106,700,54);
            string value=!load ? saveName+"|" : choices.Length==0 ? "Kein passender Spielstand" : choices[choice].Label;
            Label(x+53,y+120,674,value,18,Paper,true,true);
            if (load && choices.Length>0)
            {
                Button(x+44,y+166,150,40,"Vorheriger",()=>MoveSave(-1));
                Label(x+210,y+173,360,$"{choice+1} von {choices.Length} · ersetzt laufenden Stand",16,Soft,false,true);
                Button(x+586,y+166,150,40,"Nächster",()=>MoveSave(1));
            }
            if (saveNotice!=null) Label(x+28,y+213,724,saveNotice,16,Coral,true,true);
            Button(x+105,y+251,262,50,"Zurück   Esc",Dismiss);
            if (!load || choices.Length>0)
                Button(x+413,y+251,262,50,load ? "Laden   Enter" : "Sichern   Enter",ConfirmSave,true);
        }
    }
}
