#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        internal int MenuSize => menuSize;
        internal bool GearFocused => gearFocus;

        internal void ClickMenu(string id)
        {
            Vector2 point=menuTargets.Single(t=>t.id==id).area.center;
            if (!Input(new Vector3(point.x*scale,(height-point.y)*scale),true) || flow.Open && flow.Focus!=id &&
                menuTargets.Count>0 && !book)
                throw new InvalidOperationException("Menu hit test "+id);
        }

        internal void CheckMenuLayout(MenuPage page,string focused,string selection=null)
        {
            if (!flow.Open || flow.Top!=page || flow.Focus!=focused || flow.Selection!=selection ||
                !menuTargets.Any(t=>t.id==focused))
                throw new InvalidOperationException("Menu state "+page+" / "+focused);
            foreach (var target in menuTargets)
            {
                var r=target.area;
                if (r.x<0 || r.y<0 || r.xMax>width || r.yMax>height ||
                    menuTargets.Any(t=>t.id!=target.id && r.Overlaps(t.area)))
                    throw new InvalidOperationException("Menu bounds "+target.id);
            }
            var visible=labels.Where(l=>l.enabled).ToArray();
            foreach (var l in visible)
            {
                var t=l.rectTransform;
                var r=new Rect(t.anchoredPosition.x,-t.anchoredPosition.y,t.rect.width,t.rect.height);
                if (l.resizeTextForBestFit || l.preferredHeight>r.height+1 || r.yMax>height || r.xMax>width ||
                    r.x<0 || r.y<0 || l.fontSize<Mathf.RoundToInt(16*MenuScale) ||
                    visible.Any(other=>other!=l && r.Overlaps(new Rect(other.rectTransform.anchoredPosition.x,
                        -other.rectTransform.anchoredPosition.y,other.rectTransform.rect.width,other.rectTransform.rect.height))))
                    throw new InvalidOperationException($"Menu text {l.preferredHeight} / {r}: {l.text}");
            }
        }
    }

    public sealed partial class PlaytestCheck
    {
        IEnumerator CheckMenu(string initial)
        {
            var hud=view.Hud;
            var reduced=hud.Reduced;
            void Key(KeyCode key,bool reverse=false) =>
                Require(hud.ReadOverlay(k=>k==key,k=>reverse && k==KeyCode.RightShift),"menu input");
            foreach (bool expanded in new[]{false,true})
            {
                Words.Current.Expanded=expanded;
                hud.Reduced=expanded;
                if (expanded) Key(KeyCode.O);
                else Click(1180,Screen.height/Mathf.Min(Screen.width/1220f,Screen.height/720f)-30);
                yield return rendered;
                hud.CheckMenuLayout(MenuPage.Workshop,"size");
                foreach (int size in new[]{100,125})
                {
                    hud.ClickMenu("size");
                    yield return rendered;
                    hud.ClickMenu("scale"+size);
                    yield return rendered;
                    string selected="scale"+size;
                    hud.CheckMenuLayout(MenuPage.TextSize,selected,selected);
                    foreach (string code in new[]{"en","de"})
                    {
                        hud.ClickMenu("language");
                        yield return rendered;
                        Require(Words.Current.Language==code,"menu language");
                        hud.CheckMenuLayout(MenuPage.TextSize,"language",selected);
                        if (size==125) Capture("Menu-"+code+(expanded ? "-Expanded" : ""));
                    }
                    Key(KeyCode.Tab,true);
                    Key(KeyCode.Return);
                    yield return rendered;
                    hud.CheckMenuLayout(MenuPage.Preview,"apply");
                    int before=hud.MenuSize;
                    Key(KeyCode.Space);
                    yield return rendered;
                    hud.CheckMenuLayout(MenuPage.Dialog,"cancel");
                    bool diagnostic=hud.Diagnostic;
                    Key(KeyCode.F3);
                    Require(diagnostic==hud.Diagnostic,"diagnostic through dialog");
                    Click(1180,Screen.height/Mathf.Min(Screen.width/1220f,Screen.height/720f)-30);
                    Require(view.HandleHud(Vector3.zero,true),"outside dialog");
                    hud.ReadKeys(k=>k==KeyCode.Tab || k==KeyCode.Alpha3);
                    Require(hud.Keys.Cell<0,"menu shortcut leak");
                    Key(KeyCode.Tab,true);
                    hud.CheckMenuLayout(MenuPage.Dialog,"confirm");
                    Key(KeyCode.Tab);
                    hud.CheckMenuLayout(MenuPage.Dialog,"cancel");
                    Key(KeyCode.Escape);
                    Require(view.HandleHud(Vector3.zero,true),"dismissal frame");
                    yield return rendered;
                    hud.CheckMenuLayout(MenuPage.Preview,"apply");
                    Require(hud.MenuSize==before,"cancel applied preview");
                    hud.ClickMenu("apply");
                    yield return rendered;
                    hud.ClickMenu("confirm");
                    Require(hud.MenuSize==size,"size not applied");
                    yield return rendered;
                    hud.CheckMenuLayout(MenuPage.Preview,"apply");
                    Key(KeyCode.Escape);
                    yield return rendered;
                    hud.CheckMenuLayout(MenuPage.TextSize,"preview",selected);
                    hud.ClickMenu("back");
                    yield return rendered;
                    hud.CheckMenuLayout(MenuPage.Workshop,"size");
                    if (size==125 && !expanded) Capture("Workshop-de");
                    hud.ClickMenu("language");
                    yield return rendered;
                    hud.CheckMenuLayout(MenuPage.Workshop,"language");
                    if (size==125 && !expanded) Capture("Workshop-en");
                    hud.ClickMenu("language");
                    yield return rendered;
                }
                Key(KeyCode.Escape);
                yield return rendered;
                Require(!hud.Modal && hud.GearFocused && initial==JsonUtility.ToJson(view.Game.Capture()),"menu changed game");
            }
            Key(KeyCode.Return);
            yield return rendered;
            hud.CheckMenuLayout(MenuPage.Workshop,"size");
            hud.ClickMenu("back");
            yield return rendered;
            hud.Reduced=reduced;
            Words.Current.Expanded=false;
            Debug.Log($"A2 menu passed {Screen.width}x{Screen.height} DE/EN 100/125 normal/expanded");
        }
    }
}
#endif
