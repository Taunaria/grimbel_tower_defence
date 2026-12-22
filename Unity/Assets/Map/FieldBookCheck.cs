#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        internal void CheckBook(int count,int index,bool guestView=false)
        {
            if (!book || Chapters!=count || Index!=index || visitor!=guestView || ShowingSpeech ||
                (reader!=Reader.Solo && !labels.Any(l=>l.enabled && l.text==Words.T("book.the.game.continues"))) ||
                (visitor && labels.Any(l=>l.enabled && (l.text==Words.T("book.construction") || l.text.Contains("Ctrl+") || l.text.Contains("Strg+")))))
                throw new InvalidOperationException($"Field book {mode}/{reader}: {chapter}, tabs {Chapters}");
            foreach (var l in labels.Where(l=>l.enabled && !l.resizeTextForBestFit))
                if (l.preferredHeight>l.rectTransform.rect.height+1 || l.fontSize*scale<14)
                    throw new InvalidOperationException($"Field book text {l.preferredHeight} / {l.rectTransform.rect.height}: {l.text}");
        }

        internal void CheckReaders()
        {
            if (chapter!=Chapter.Building) throw new InvalidOperationException("building bookmark");
            SetReader(BookMode.Home,Reader.Guest,stock);
            SelectPage(1);
            if (Chapters!=1 || !visitor || chapter!=Chapter.Basics) throw new InvalidOperationException("visitor tabs");
            SetReader(BookMode.Classic,Reader.Guest,stock);
            if (chapter!=Chapter.Basics || visitor) throw new InvalidOperationException("guest bookmark");
            SetReader(BookMode.Weather,Reader.Guest,stock);
            SelectPage(Pages-1);
            if (chapter!=Chapter.Ice) throw new InvalidOperationException("weather tab");
            SetReader(BookMode.Classic,Reader.Solo,stock);
            if (chapter!=Chapter.Building) throw new InvalidOperationException("lost bookmark");
        }

        internal int BookFocus => focus;
        internal bool HasBookFocus => bookFocus;
        internal void BookKey(KeyCode code) => ReadOverlay(k=>k==code);
    }

    public sealed partial class PlaytestCheck
    {
        IEnumerator CheckFieldBook(string initial)
        {
            var hud=view.Hud;
            int chapters=view.Game.Construction.Water==null ? 2 : 3;
            float scale=Mathf.Min(Screen.width/1220f,Screen.height/720f);
            float mid=Screen.height/(2*scale);
            bool compact=scale<.95f;
            float edge=610-67+(compact ? 348 : 464);
            void Key(KeyCode key) => hud.BookKey(key);
            Click(256,65);
            yield return rendered;
            hud.CheckBook(chapters,0);
            Capture("Help");
            Require(view.HandleHud(Vector3.zero,true),"book click-through");
            hud.ReadKeys(k=>k==KeyCode.Tab || k==KeyCode.Alpha3);
            Require(hud.Keys.Cell<0,"tool input through book");
            if (compact)
            {
                Key(KeyCode.RightArrow);
                yield return rendered;
                hud.CheckBook(chapters,0);
                Capture("HelpRules");
            }
            Click(edge+80,mid+96);
            yield return rendered;
            hud.CheckBook(chapters,1);
            Capture("Ballista");
            Require(Words.Current.Language=="de" && hud.VisibleResult("Die Balliste"),"DE book");
            Click(edge+80,mid-225);
            yield return rendered;
            hud.CheckBook(chapters,1);
            Require(Words.Current.Language=="en" && hud.VisibleResult("The ballista"),"EN book");
            Capture("Ballista-EN");
            int focus=hud.BookFocus;
            Key(KeyCode.Return);
            yield return rendered;
            Require(hud.BookFocus==focus && Words.Current.Language=="de" &&
                initial==JsonUtility.ToJson(view.Game.Capture()),"switch changed focus or state");
            Words.Current.Expanded=true;
            yield return rendered;
            hud.CheckBook(chapters,1);
            Key(KeyCode.RightArrow);
            yield return rendered;
            hud.CheckBook(chapters,1);
            Capture("Ballista-Expanded");
            Words.Current.Expanded=false;
            yield return rendered;
            hud.CheckReaders();
            Key(KeyCode.Escape);
            yield return rendered;
            Require(!hud.Modal && hud.HasBookFocus,"trigger focus");
            Key(KeyCode.Return);
            yield return rendered;
            hud.CheckBook(chapters,1);
            Key(KeyCode.LeftArrow);
            yield return rendered;
            hud.CheckBook(chapters,0);
            Click(edge-70,mid-285);
            yield return rendered;
            hud.CheckBook(chapters,1);
            Click(edge+80,mid-225);
            yield return rendered;
            hud.CheckBook(chapters,1);
            Click(edge+80,mid-225);
            yield return rendered;
            Click(edge+80,mid+168);
            yield return rendered;
            hud.CheckBook(chapters,0);
            Click(edge+80,mid+260);
            yield return rendered;
            Require(!hud.Modal && hud.HasBookFocus && initial==JsonUtility.ToJson(view.Game.Capture()),"book close");
            Debug.Log("Field book passed: tabs, pages, focus, role change, bookmark, input shield");
        }
    }
}
#endif
