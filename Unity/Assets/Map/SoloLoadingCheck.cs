#if GRIMBEL_PLAYTEST
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        internal Vector2 LoadingGoatPosition =>
            panels.First(panel=>panel.enabled && panel.sprite==loadGoat).rectTransform.anchoredPosition;
        internal bool ShowsLoadingText(string value) =>
            labels.Any(label=>label.enabled && label.text==value);
    }

    public sealed partial class PlaytestCheck
    {
        IEnumerator AwaitSoloLoad()
        {
            Require(view.Hud.ShowingLoad,"loading was not shown on activation");
            for (int i=0;i<6 && view.Hud.ShowingLoad;i++) yield return rendered;
            Require(!view.Hud.ShowingLoad,"loading held after completion");
        }

        IEnumerator CheckSoloLoading(string initial)
        {
            view.OpenMainMenu();
            var hud=view.Hud;
            var (clock,reduced,speech)=(hud.TestTime,hud.Reduced,hud.Speech);
            foreach (string language in new[]{"de","en"})
            {
                if (Words.Current.Language!=language)
                {
                    hud.ClickMenu("language");
                    view.Frame();
                }
                Require(Words.Current.Language==language,"loading locale");
                hud.Speech=true;
                hud.Reduced=false;
                hud.TestTime=100;
                hud.BeginSoloLoad("loading.map");
                view.Frame();
                yield return rendered;
                Require(hud.ShowsLoadingText(Words.T("loading.map")) &&
                    hud.ShowsLoadingText(Words.T("loading.wisdom")),"loading texts");
                var goat=hud.LoadingGoatPosition;
                Capture("M11-loading-"+language);
                hud.TestTime=101;
                view.Frame();
                Require(hud.LoadingGoatPosition!=goat,"slow load animation");
                hud.Reduced=true;
                hud.Speech=false;
                view.Frame();
                goat=hud.LoadingGoatPosition;
                hud.TestTime=102;
                view.Frame();
                Require(hud.LoadingGoatPosition==goat && !hud.ShowsLoadingText(Words.T("loading.wisdom")),
                    "reduced motion and advice preferences");
                yield return rendered;
                Capture("M11-static-"+language);
                hud.EndSoloLoad();
                view.Frame();
                yield return rendered;
                Capture("M11-main-"+language);

                bool failed=false;
                view.ShowSoloLoad("loading.resume",()=>throw new InvalidDataException(),()=>failed=true);
                yield return AwaitSoloLoad();
                Require(failed && hud.AtMain && JsonUtility.ToJson(view.Game.Capture())==initial,
                    "failed load left previous menu and state intact");
                bool loaded=false;
                view.ShowSoloLoad("loading.map",()=>()=>loaded=true,()=>failed=true);
                yield return AwaitSoloLoad();
                Require(loaded,"fast load did not complete");
            }
            (hud.TestTime,hud.Reduced,hud.Speech)=(clock,reduced,speech);
            Debug.Log($"M11 loading passed {Screen.width}x{Screen.height} DE/EN");
        }
    }
}
#endif
