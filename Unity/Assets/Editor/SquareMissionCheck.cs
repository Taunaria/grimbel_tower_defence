using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Grimbel.Map;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class SquareMissionCheck
{
    public static void Run()
    {
        ProjectCheck.Run();
        Directory.CreateDirectory("artifacts/1109");
        var camera = Camera.main;
        var land = camera.GetComponent<GapView>();
        land.Open();
        land.StartMission();
        var view = land.Mission;
        var foundation = GameObject.Find("Kesselsteine");
        if (!foundation || foundation.GetComponentsInChildren<Collider>().Length != 0)
            throw new InvalidOperationException("Foundation missing or collidable");
        foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            skin.forceMatrixRecalculationPerRender = true;
        foreach (int height in new[] { 720, 1080 })
        {
            int width = height * 16 / 9;
            var target = new RenderTexture(width,height,24);
            camera.targetTexture = target;
            foreach (bool visible in new[] { false, true })
            {
                foundation.SetActive(visible);
                view.Frame();
                for (int i=0; i<60; i++) camera.Render();
                var elapsed = new double[300];
                for (int i=0; i<elapsed.Length; i++)
                {
                    var watch=Stopwatch.StartNew();
                    camera.Render();
                    elapsed[i]=watch.Elapsed.TotalMilliseconds;
                }
                Array.Sort(elapsed);
                var old=RenderTexture.active;
                var image=new Texture2D(width,height,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=target;
                    image.ReadPixels(new Rect(0,0,width,height),0,0);
                    image.Apply();
                    if (image.GetPixels32().Distinct().Take(250).Count()<250)
                        throw new InvalidOperationException("Empty mission image");
                    File.WriteAllBytes("artifacts/1109/Mission-"+height+(visible ? "-after" : "-before")+".png",image.EncodeToPNG());
                }
                finally { RenderTexture.active=old; Object.DestroyImmediate(image); }
                UnityEngine.Debug.Log($"SquareMissionCheck {width}x{height} foundation={visible} tick={view.Game.Step} CPU camera.Render median={elapsed[150]:F3}ms p95={elapsed[284]:F3}ms (300 samples)");
            }
            camera.targetTexture=null;
            Object.DestroyImmediate(target);
        }
        foundation.SetActive(true);
        UnityEngine.Debug.Log("SquareMissionCheck passed");
    }
}
