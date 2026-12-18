using System;
using System.IO;
using System.Linq;
using ShoreProbe;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

public static class ShoreCheck
{
    const string Scene="Assets/Scenes/Uferprobe.unity";
    const string Output="artifacts/948/";

    static void Check(bool ok,string reason)
    {
        if (!ok) throw new InvalidOperationException("ShoreCheck: "+reason);
    }

    [MenuItem("Grimbel/Uferprobe erstellen")]
    public static void Create()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        new GameObject("Testfigur · Uferläufer",typeof(ShorePlayback));
        Check(EditorSceneManager.SaveScene(scene,Scene),"scene");
    }

    public static void Run()
    {
        ShaderUtil.allowAsyncCompilation=false;
        Create();
        EditorSceneManager.OpenScene(Scene);
        var probe=Object.FindFirstObjectByType<ShorePlayback>();
        probe.Open();
        // Keep the original dry-bank and contact regression free of extra drops.
        probe.SelectForCheck(()=>false);
        Directory.CreateDirectory(Output);
        Verify(probe);
        foreach (int width in new[]{1280,1920})
        {
            var target=new RenderTexture(width,width*9/16,24);
            probe.Eye.targetTexture=target;
            try
            {
                probe.Restart();
                probe.Advance(4.66f);
                probe.Eye.Render();
                Capture(probe,"GTD-948-Spiel-"+width);
                if (width==1280)
                {
                    probe.Close=true;
                    probe.Restart();
                    while (probe.Actors[0].Drops==0 && probe.Seconds<4) probe.Advance(.01f);
                    Check(probe.Actors[0].Drops>0,"entry splash");
                    probe.Advance(.1f);
                    Capture(probe,"GTD-948-Einstieg");
                    probe.Advance(5-probe.Seconds);
                    Capture(probe,"GTD-948-Gleiten");
                    probe.Advance(7.08f-probe.Seconds);
                    Capture(probe,"GTD-948-Ausstieg");
                    probe.Close=false;
                }
                Measure(probe,width);
            }
            finally
            {
                probe.Eye.targetTexture=null;
                Object.DestroyImmediate(target);
            }
        }
        Debug.Log("ShoreCheck passed");
    }

    static void Verify(ShorePlayback p)
    {
        var a=p.Actors[0];
        var b=p.Actors[1];
        var cart=p.Actors[2];
        var start=a.Nose;
        var shapes=Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        Check(shapes.Select(f=>f.sharedMesh).Distinct().All(m=>
            m.uv.All(uv=>uv.x==0) && (m.bounds.size-Vector3.one).sqrMagnitude<.00001f),"wind or scale on solid mesh");
        int pool=Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length;
        var last=new Vector3[4];
        var planted=new bool[4];
        int stance=0,brace=0,swim=0,bursts=0;
        float slip=0,level=0,low=1,high=-1,tail=0,phase=0;
        for (int i=0;i<2160;i++)
        {
            p.Advance(.01f);
            Check(cart.Contacts==0 && cart.Waves==0 && cart.Swim==0,"cart");
            Check(a.Drops<=3 && a.Waves<=12 && b.Drops<=3 && b.Waves<=12,"pool");
            if (Abs(a.Hip.x)>5.5f) Check(a.Drops+a.Waves==0,"dry bank");
            if (a.Contacts!=bursts)
            {
                var point=a.LastContact;
                Check(Abs(point.y)<.0001f && Abs(point.x)<4,"contact");
                Debug.Log($"ShoreCheck contact {p.Seconds:F2}s {point:F4}");
                bursts=a.Contacts;
            }
            if (a.Swim==1 && Abs(a.Hip.x)<2)
            {
                low=Min(low,a.Hip.y);
                high=Max(high,a.Hip.y);
                tail=Max(tail,Abs(a.Tip.z-a.Hip.z));
                Check(a.Nose.y>.15f && a.Waves>0 && a.Pads[0].position.y<0,"waterline");
                swim++;
            }
            if (i==150) phase=Abs(DeltaAngle(a.Phase*360,b.Phase*360))/360;
            if (i==490)
            {
                var frozen=(a.Nose,a.Tip,a.Waves,p.Seconds);
                p.Paused=true;
                p.Advance(2);
                Check(frozen==(a.Nose,a.Tip,a.Waves,p.Seconds),"pause");
                p.Paused=false;
            }
            for (int k=0;k<4;k++)
            {
                var pad=a.Pads[k].position;
                bool fixedPad=a.Planted[k] && Abs(a.Hip.x)<8.6f;
                if (fixedPad && planted[k])
                {
                    float floor=Clamp((Abs(pad.x)-4)*.24f,-.6f,.48f);
                    level=Max(level,Abs(pad.y-.04f-floor));
                    slip=Max(slip,Vector3.Distance(last[k],pad));
                    if (k<2) stance++; else brace++;
                }
                planted[k]=fixedPad;
                last[k]=pad;
            }
            if (i==999) Check(a.Hip.x>8,"outbound");
            if (i==2079) Check(a.Hip.x< -8,"return");
        }
        Debug.Log($"ShoreCheck stance {stance} hands {brace} slip {slip:F6} m/10ms floor {level:F6} m "+
            $"swim {swim} hip {low:F4}..{high:F4} m tail {tail:F3} m phase {phase:F3} contacts {bursts} renderers {pool}");
        Check(stance>600 && brace>30 && slip<.002f && level<.001f,"ground");
        Check(phase>.2f && swim>300 && low>.02f && high<.08f && tail>.15f && bursts>=4,"movement");
        p.Ice=true;
        p.Restart();
        for (int i=0;i<660;i++)
        {
            p.Advance(1f/30);
            Check(a.Contacts+b.Contacts+a.Waves+b.Waves==0 && a.Swim+b.Swim==0,"ice");
        }
        p.Ice=false;
        p.Restart();
        p.Advance(5);
        Check(a.Waves>0,"wake");
        p.Restart();
        Check(a.Nose==start && a.Waves+a.Contacts+a.Drops==0 && p.Seconds==0,"reset");
        Check(Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==pool,"pool growth");
    }

    public static void Capture(ShorePlayback p,string name,string output=Output)
    {
        p.Frame();
        var rt=p.Eye.targetTexture;
        var old=RenderTexture.active;
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        try
        {
            p.Eye.Render();
            RenderTexture.active=rt;
            image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);
            var pixels=image.GetPixels32();
            File.WriteAllBytes(output+name+".jpg",image.EncodeToJPG(93));
            int colors=pixels.Distinct().Take(500).Count();
            int pink=pixels.Count(c=>c.r>248 && c.b>248 && c.g<8);
            Check(colors==500 && pink==0,$"{name} colors={colors} pink={pink}");
            if (!p.Close && !p.DefaultZoom)
                Check(pixels.Count(c=>c.b>c.r*1.6f && c.g>c.r*1.5f && c.g>115)>pixels.Length*.12f,"river coverage");
            Debug.Log($"ShoreCheck {name} {rt.width}x{rt.height} t={p.Seconds:F3} size={p.Eye.orthographicSize:F3}");
        }
        finally { RenderTexture.active=old; Object.DestroyImmediate(image); }
    }

    static void Measure(ShorePlayback p,int width)
    {
        // Same crossing twice per setting, ABBA order. One synchronous pixel
        // readback per frame includes the render wait, excludes JPEG encoding.
        var old=RenderTexture.active;
        var pixel=new Texture2D(1,1,TextureFormat.RGB24,false);
        var timer=new System.Diagnostics.Stopwatch();
        try
        {
            foreach (bool enabled in new[]{false,true,true,false})
            {
                p.Effects=enabled;
                p.Restart();
                p.Advance(1.8f);
                var ms=new double[180];
                int active=0;
                for (int frame=-12;frame<ms.Length;frame++)
                {
                    timer.Restart();
                    p.Advance(1f/30);
                    p.Eye.Render();
                    RenderTexture.active=p.Eye.targetTexture;
                    pixel.ReadPixels(new Rect(0,0,1,1),0,0,false);
                    RenderTexture.active=old;
                    timer.Stop();
                    if (frame<0) continue;
                    ms[frame]=timer.Elapsed.TotalMilliseconds;
                    if (p.Actors[0].Waves+p.Actors[0].Drops>0) active++;
                }
                Check(enabled ? active>90 : active==0,"A/B");
                Array.Sort(ms);
                Debug.Log($"ShoreCheck {SystemInfo.graphicsDeviceName} {width} FX={enabled} active={active}/180 "+
                    $"median={(ms[89]+ms[90])*.5:F3} p95={ms[170]:F3} ms");
            }
        }
        finally
        {
            p.Effects=true;
            RenderTexture.active=old;
            Object.DestroyImmediate(pixel);
        }
    }
}
