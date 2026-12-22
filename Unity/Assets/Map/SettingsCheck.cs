#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using static Grimbel.Simulation.LastGap;
using MenuPage=Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        internal void ExpireDisplay() => deadline=Time.realtimeSinceStartupAsDouble-1;
        internal void CheckSettingsPage()
        {
            CheckMenuLayout(flow.Top,flow.Focus,flow.Selection);
        }
        internal WorkshopSettings Pending => pendingSettings;
        internal MenuPage CurrentPage => flow.Top;
        internal float SampleLevel => sample.volume;
    }

    public sealed partial class PlaytestCheck
    {
        IEnumerator CheckSettings(string initial)
        {
            var h=view.Hud;
            void ClickControl(string id) { h.ClickMenu(id); view.Frame(); }
            void Key(KeyCode key) { Require(h.ReadOverlay(k=>k==key,_=>false),"overlay"); view.Frame(); }
            void Bind(int slot,KeyCode key) { ClickControl("key"+slot); Key(key); }
            void Verify()
            {
                var s=h.Settings;
                Require(s.language=="de" && s.subtitle=="en" && s.captions && s.track=="" && s.master==90,"saved language/audio");
                Require(s.bindings[2]==KeyCode.Alpha2 && s.bindings[3]==KeyCode.Alpha1 && s.bindings[4]==KeyCode.B,"saved bindings");
                h.Keys.Focus(Goal);
                for (int j=0;j<2;j++)
                {
                    h.ReadKeys(k=>k==KeyCode.Alpha1,_=>false);
                    Require(h.Keys.Cell==Tower,"direct watchtower");
                }
                h.ReadKeys(k=>k==KeyCode.B,_=>false);
                Require(h.Keys.Cell!=Tower,"cycle");
                h.ReadKeys(k=>k==KeyCode.Alpha2,_=>false);
                Require(h.Keys.Cell<0 && initial==JsonUtility.ToJson(view.Game.Capture()),"ballista selects without order");
            }
            if (Environment.GetCommandLineArgs().Contains("-verifySettings"))
            {
                Verify();
                Debug.Log("M6 restart passed");
                yield break;
            }
            Key(KeyCode.O);
            ClickControl("settings");
            ClickControl("cat1");
            ClickControl("masterLess");
            ClickControl("cat6");
            ClickControl("textLang");
            ClickControl("back");
            Key(KeyCode.Escape);
            Require(h.Pending.master==90 && Words.Current.Language=="en","keep editing");
            ClickControl("back");
            ClickControl("confirm");
            Require(h.Settings.master==100 && Words.Current.Language=="de","discard");
            ClickControl("settings");
            ClickControl("cat1");
            for (int i=0;i<10;i++) ClickControl("masterLess");
            ClickControl("sample");
            Require(h.SampleLevel==0,"muted preview");
            ClickControl("defaults");
            ClickControl("masterLess");
            ClickControl("cat5");
            ClickControl("captions");
            ClickControl("contrast");
            ClickControl("size");
            ClickControl("cat6");
            ClickControl("subLang");
            Require(h.Pending.captions && h.Pending.master==90,"shared subtitles and category defaults");
            ClickControl("cat2");
            Bind(0,KeyCode.J);
            Bind(1,KeyCode.K);
            Bind(2,KeyCode.Alpha1);
            Bind(3,KeyCode.Alpha2);
            Bind(4,KeyCode.B);
            foreach (bool expanded in new[]{false,true})
            foreach (string lang in new[]{"de","en"})
            {
                Words.Current.Expanded=expanded;
                ClickControl("cat6");
                if (Words.Current.Language!=lang) ClickControl("textLang");
                Require(h.Pending.master==90 && h.Pending.subtitle=="en","draft lost on language switch");
                IEnumerator Shot(string id)
                {
                    yield return rendered;
                    h.CheckSettingsPage();
                    if (!expanded) Capture("M6-"+lang+"-"+id);
                }
                for (int i=0;i<7;i++)
                {
                    ClickControl("cat"+i);
                    yield return Shot(new[]{"02","22","23","24","26","25","27"}[i]);
                }
                ClickControl("cat2");
                Bind(2,KeyCode.Alpha2);
                Require(h.CurrentPage==MenuPage.Conflict,"missing conflict");
                h.ReadKeys(k=>true,k=>false);
                yield return Shot("28");
                Key(KeyCode.Escape);
                Require(h.Pending.bindings[2]==KeyCode.Alpha1 && h.Pending.bindings[3]==KeyCode.Alpha2,"cancel both");
                ClickControl("cat0");
                ClickControl("advanced");
                yield return Shot("21");
                ClickControl("advanced");
                ClickControl("full");
                ClickControl("apply");
                Require(h.CurrentPage==MenuPage.Display && view.Game.Paused,"display confirmation");
                yield return Shot("29");
                if (!expanded && lang=="de")
                {
                    double start=Time.realtimeSinceStartupAsDouble;
                    while (Screen.fullScreen!=h.Pending.full && Time.realtimeSinceStartupAsDouble-start<5)
                        yield return rendered;
                    Debug.Log($"M6 preview {Screen.width}x{Screen.height} {Screen.fullScreenMode} focused={Application.isFocused}");
                    Require(Screen.fullScreen==h.Pending.full,"actual preview mode");
                    while (h.CurrentPage==MenuPage.Display && Time.realtimeSinceStartupAsDouble-start<20)
                        yield return rendered;
                    double elapsed=Time.realtimeSinceStartupAsDouble-start;
                    Require(elapsed>=13 && elapsed<20,"real-time display deadline");
                    Debug.Log($"M6 real countdown {elapsed:F2}s paused");
                }
                else
                {
                    h.ExpireDisplay();
                    yield return rendered;
                }
                Require(h.CurrentPage==MenuPage.Settings && h.Pending.SameDisplay(h.Settings) &&
                    h.Pending.master==90 && view.Game.Paused,"paused timeout");
                double until=Time.realtimeSinceStartupAsDouble+5;
                do { yield return rendered; }
                while ((Screen.width!=h.Settings.width || Screen.height!=h.Settings.height ||
                    Screen.fullScreen!=h.Settings.full) && Time.realtimeSinceStartupAsDouble<until);
                Debug.Log($"M6 {lang} {expanded} actual {Screen.width}x{Screen.height} {Screen.fullScreenMode} expected {h.Settings.width}x{h.Settings.height} full={h.Settings.full}");
                Require(Screen.width==h.Settings.width && Screen.height==h.Settings.height &&
                    Screen.fullScreen==h.Settings.full,"actual screen restored");
            }
            Words.Current.Expanded=false;
            if (!h.Settings.full && h.Settings.width>1280)
            {
                // Exercise a size-only change and the manual return path too.
                h.Pending.width=1280;
                h.Pending.height=720;
                ClickControl("apply");
                double until=Time.realtimeSinceStartupAsDouble+5;
                while ((Screen.width!=1280 || Screen.height!=720) && Time.realtimeSinceStartupAsDouble<until)
                    yield return rendered;
                Require(Screen.width==1280 && Screen.height==720 && !Screen.fullScreen,"resize preview");
                Key(KeyCode.Escape);
                until=Time.realtimeSinceStartupAsDouble+5;
                while ((Screen.width!=h.Settings.width || Screen.height!=h.Settings.height) && Time.realtimeSinceStartupAsDouble<until)
                    yield return rendered;
                Require(Screen.width==h.Settings.width && Screen.height==h.Settings.height && !Screen.fullScreen,"resize escape");
                Debug.Log($"M6 resize and Escape passed {Screen.width}x{Screen.height}");
            }
            ClickControl("cat6");
            ClickControl("textLang");
            ClickControl("cat2");
            Bind(2,KeyCode.Alpha2);
            ClickControl("confirm");
            ClickControl("apply");
            Key(KeyCode.Escape);
            yield return rendered;
            Verify();
            Debug.Log("M6 settings passed");
        }
    }
}
#endif
