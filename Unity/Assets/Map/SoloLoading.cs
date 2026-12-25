using System;
using System.Collections;
using UnityEngine;
using static Grimbel.Map.Words;

namespace Grimbel.Map
{
    public sealed partial class MissionView
    {
        internal void ShowSoloLoad(string status, Func<Action> prepare, Action failed)
        {
            if (hud.ShowingLoad) return;
            hud.BeginSoloLoad(status);
            land.StartCoroutine(PresentSoloLoad(prepare,failed));
        }

        IEnumerator PresentSoloLoad(Func<Action> prepare, Action failed)
        {
            // Let Unity present the loading view before entering the legacy
            // synchronous terrain and save code. No timer gates completion.
            Frame();
            yield return new WaitForEndOfFrame();
            yield return null;
            Action apply=null;
            double frameStart=Time.realtimeSinceStartupAsDouble;
            try { apply=prepare(); }
            catch (Exception ex) when (SoloArchive.FileError(ex) || ex is UnityException)
            {
                failed();
            }
            // Give an over-budget preparation a chance to repaint the loading
            // scene before terrain presentation. Fast paths apply this frame.
            if (apply!=null && Time.realtimeSinceStartupAsDouble-frameStart>1d/60)
            {
                Frame();
                yield return new WaitForEndOfFrame();
                yield return null;
            }
            hud.EndSoloLoad();
            apply?.Invoke();
            Frame();
        }
    }

    internal sealed partial class MissionHud
    {
        static readonly string[] wisdomKeys={"loading.wisdom.gate","loading.wisdom.goat","loading.wisdom.level"};
        string loadStatus, loadWisdom;
        int wisdomIndex;
        double loadStarted;
        Sprite loadGoat, loadBeam, loadBarrow, loadLid;
        internal bool ShowingLoad => loadStatus!=null;

        internal void BeginSoloLoad(string status)
        {
            loadStatus=status;
            loadWisdom=wisdomKeys[wisdomIndex];
            wisdomIndex=(wisdomIndex+1)%wisdomKeys.Length;
            loadStarted=Now;
        }

        internal void EndSoloLoad() => loadStatus=null;

        internal void DrawLoad()
        {
            Layout();
            BeginFrame();
            if (signCount>0)
            {
                SignShadows(0);
                signCount=0;
            }
            if (!miefburg) miefburg=Illustration("Miefburg");
            var backdrop=miefburg.rect.size;
            backdrop*=Mathf.Max(width/backdrop.x,height/backdrop.y);
            Box((width-backdrop.x)*.5f,(height-backdrop.y)*.5f,backdrop.x,backdrop.y,Color.white).sprite=miefburg;
            Box(0,0,width,height,new Color(.064f,.028f,.013f,.57f));

            float s=Mathf.Min(width/1220f,height/740f);
            float x=width*.5f, y=height*.5f;
            var frameColor=new Color32(87,42,19,255);
            var border=new Color32(222,160,79,255);
            Box(x-400*s,y-224*s,800*s,496*s,border);
            Box(x-395*s,y-219*s,790*s,486*s,frameColor);
            Box(x-384*s,y-208*s,768*s,464*s,new Color32(53,26,16,255));
            MenuText(new Rect(x-365*s,y-207*s,730*s,52*s),T("workshopBar.the.last.gap"),30,Paper,true);

            float time=Reduced ? 0 : (float)(Now-loadStarted);
            float sway=Reduced ? 0 : Mathf.Sin(time*1.6f)*2.1f;
            if (!loadGoat) loadGoat=Illustration("LoadGoat");
            if (!loadBeam) loadBeam=Illustration("LoadBeam");
            if (!loadBarrow) loadBarrow=Illustration("LoadBarrow");
            var beam=Box(x-230*s,y-16*s,460*s,52*s,Color.white);
            beam.sprite=loadBeam;
            beam.rectTransform.localRotation=Quaternion.Euler(0,0,sway);
            var goat=Box(x-61*s,y-155*s-sway*3.1f*s,150*s,147*s,Color.white);
            goat.sprite=loadGoat;
            goat.rectTransform.localRotation=Quaternion.Euler(0,0,-sway*.65f);

            if (Speech)
            {
                Paint(Art.Pergament,x-360*s,y+47*s,720*s,105*s);
                MenuText(new Rect(x-348*s,y+50*s,696*s,38*s),T("loading.wisdom"),21,Ink,true);
                MenuText(new Rect(x-348*s,y+89*s,696*s,59*s),T(loadWisdom),22,Ink);
            }
            Box(x-45*s,y+157*s,90*s,58*s,Color.white).sprite=loadBarrow;
            MenuText(new Rect(x-350*s,y+216*s,700*s,40*s),T(loadStatus),23,Paper,true);
            Trim();
        }

        void DrawMainBuilderBlink(float x,float y,Vector2 size)
        {
            if (Reduced) return;
            double time=(Now-startedAt)%8.7-5.8;
            if (time<=0 || time>=.16) return;
            float close=1-Mathf.Abs((float)time-.08f)/.08f;
            if (!loadLid) loadLid=Illustration("LoadLid");
            void Lid(float left,float top,float w,float h)
            {
                Box(x+left*size.x,y+(top+h*(1-close)*.5f)*size.y,w*size.x,h*close*size.y,Color.white).sprite=loadLid;
            }
            Lid(695f/900,302f/506,9f/900,11f/506);
            Lid(707f/900,296f/506,8f/900,11f/506);
        }

        void ReleaseLoadArt()
        {
            if (loadGoat) GapView.Release(loadGoat);
            if (loadBeam) GapView.Release(loadBeam);
            if (loadBarrow) GapView.Release(loadBarrow);
            if (loadLid) GapView.Release(loadLid);
        }
    }
}
