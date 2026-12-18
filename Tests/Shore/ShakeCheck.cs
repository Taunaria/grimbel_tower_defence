using System;
using System.IO;
using ShoreProbe;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

// Editor only, in the disposable #948 copy. Never install a trigger in the game.
public static class ShakeCheck
{
    const string Output="artifacts/960/";
    static void Check(bool ok,string reason)
    {
        if (!ok) throw new InvalidOperationException("ShakeCheck: "+reason);
    }

    public static void Run()
    {
        ShaderUtil.allowAsyncCompilation=false;
        ShoreCheck.Create();
        var p=Object.FindFirstObjectByType<ShorePlayback>();
        p.Open();
        p.DefaultZoom=true;
        Directory.CreateDirectory(Output);
        Verify(p);
        foreach (int width in new[]{1280,1920})
        {
            var target=new RenderTexture(width,width*9/16,24);
            p.Eye.targetTexture=target;
            try
            {
                // Initialise the render pipeline before the first readback, as in ShoreCheck.
                p.Frame();
                p.Eye.Render();
                p.SelectForCheck(()=>true);
                void Sequence(string name,params float[] times)
                {
                    p.Restart();
                    foreach (float t in times)
                    {
                        p.Advance(t-p.Seconds);
                        ShoreCheck.Capture(p,$"{width}-{name}-{Mathf.RoundToInt(t*100)}",Output);
                    }
                }
                Sequence("Landgang",7.31f,7.61f,7.76f,8.06f,8.35f,8.54f,8.76f,9.03f);
                p.ReverseAt=7.65f;
                Sequence("Umkehr",7.61f,7.70f,8.76f);
                p.ReverseAt=float.PositiveInfinity;
                if (width==1280) Natural(p,target);
            }
            finally
            {
                p.Eye.targetTexture=null;
                Object.DestroyImmediate(target);
            }
        }
        Debug.Log("ShakeCheck passed");
    }

    static void Verify(ShorePlayback p)
    {
        var a=p.Actors[0];
        var b=p.Actors[1];
        var cart=p.Actors[2];
        int offers=0;
        p.SelectForCheck(()=>{ offers++; return true; });
        p.Reduced=true;
        p.Restart();
        p.Advance(7.2f);
        var hips=new Vector3[200];
        var feet=new Vector3[200,4];
        var noses=new Vector3[200];
        var tips=new Vector3[200];
        for (int i=0;i<200;i++)
        {
            p.Advance(.01f);
            hips[i]=a.Hip;
            noses[i]=a.Nose;
            tips[i]=a.Tip;
            for (int k=0;k<4;k++) feet[i,k]=a.Pads[k].position;
            Check(p.Shaking==null && !a.LateDrop,"reduced");
        }
        p.Reduced=false;
        p.Advance(1);
        Check(offers==0,"deferred selection");
        p.Restart();
        p.Advance(7.2f);
        int head=-1,tail=-1,drop=-1,bursts=0;
        bool late=false;
        for (int i=0;i<200;i++)
        {
            p.Advance(.01f);
            Check(a.Hip==hips[i] && !cart.LateDrop && !b.LateDrop,"route or concurrent drop");
            for (int k=0;k<4;k++) Check(a.Pads[k].position==feet[i,k],"pad");
            if (a.Swim>0) Check(p.Shaking==null,"early");
            if (head<0 && Vector3.Distance(noses[i],a.Nose)>.1f) head=i;
            if (tail<0 && Vector3.Distance(tips[i],a.Tip)>.15f) tail=i;
            if (a.LateDrop)
            {
                Check(a.Drops==1 && p.Shaking==a,"single drop");
                if (!late)
                {
                    bursts++;
                    drop=i;
                    Check(Vector3.Distance(a.Tip,a.DropPosition)<.12f,"release");
                }
            }
            late=a.LateDrop;
            if (i==39 || i==90 || i==143)
            {
                var before=(p.Seconds,p.Shaking,a.Nose,a.Tip,a.LateDrop,a.DropPosition);
                p.Paused=true;
                p.Advance(5);
                Check(before==(p.Seconds,p.Shaking,a.Nose,a.Tip,a.LateDrop,a.DropPosition),"pause");
                p.Paused=false;
            }
        }
        Check(offers==1 && head>0 && tail>head && drop>tail && bursts==1 && !late && p.Shaking==null,"timing");
        Debug.Log($"ShakeCheck +10ms samples from 7.2s head={head} tail={tail} drop={drop} bursts={bursts}");
        p.Advance(55);
        Check(offers==1,"shared cooldown");
        p.Advance(9);
        Check(offers==2,"cooldown never ended");
        p.Ice=true;
        p.Restart();
        p.Advance(22);
        Check(offers==2 && !a.LateDrop && !b.LateDrop,"ice");
        p.Ice=false;
        p.SelectForCheck(()=>++offers==4);
        p.Restart();
        p.Advance(8.15f);
        Check(offers==4 && p.Shaking==b,"second courier");
        p.SelectForCheck(()=>true);
        p.ReverseAt=7.65f;
        p.Restart();
        p.Advance(7.61f);
        Check(p.Shaking==a,"before reversal");
        for (int i=0;i<160;i++)
        {
            p.Advance(.01f);
            if (p.Seconds>7.66f) Check(p.Shaking==null && !a.LateDrop,"reversal");
        }
        p.ReverseAt=float.PositiveInfinity;
        p.Restart();
        p.Advance(8.6f);
        Check(a.LateDrop,"before interrupt");
        p.Reduced=true;
        p.Advance(.01f);
        Check(!a.LateDrop && p.Shaking==null,"interrupt");
        p.Reduced=false;
        offers=0;
        p.SelectForCheck(()=>{ offers++; return false; });
        p.Restart();
        p.Advance(22);
        Check(offers==4,"one offer per exit, none at dry turns or bridge");
        Debug.Log("ShakeCheck route, pads, pause, ice, bridge, two couriers, cooldown, reversal and interrupt passed");
    }

    // One uninterrupted run, no forced choice, no retry for a better draw.
    static void Natural(ShorePlayback p,RenderTexture target)
    {
        p.SelectForCheck(null);
        p.Restart();
        var old=RenderTexture.active;
        var frame=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
        Directory.CreateDirectory(Output+"normal");
        float last=-100;
        int starts=0,drops=0;
        bool active=false,late=false;
        try
        {
            for (int i=1;i<=1200;i++)
            {
                p.Advance(.1f);
                if (!active && p.Shaking!=null)
                {
                    Check(p.Seconds-last>=59.9f && p.Shaking!=p.Actors[2],"spacing or bridge");
                    last=p.Seconds;
                    starts++;
                    Debug.Log($"ShakeCheck normal {last:F2}s actor={Array.IndexOf(p.Actors,p.Shaking)}");
                }
                active=p.Shaking!=null;
                if (!late && p.Shaking?.LateDrop==true) drops++;
                late=p.Shaking?.LateDrop==true;
                p.Eye.Render();
                RenderTexture.active=target;
                frame.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                File.WriteAllBytes($"{Output}normal/{i:D4}.jpg",frame.EncodeToJPG(86));
                RenderTexture.active=old;
            }
            Debug.Log($"ShakeCheck normal 1200 frames 120s starts={starts} drops={drops}");
            Check(starts==drops,"natural drop count");
        }
        finally { RenderTexture.active=old; Object.DestroyImmediate(frame); }
    }
}
