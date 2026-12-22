using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class CottageCheck
{
    const string Output = "artifacts/1105/";
    static readonly Vector3 Center = CottageGallery.PlotCenter;

    static void Check(bool value, string reason)
    {
        if (!value) throw new InvalidOperationException("CottageCheck " + reason);
    }

    static void Geometry(CottageGallery gallery)
    {
        Mesh shared = null;
        for (int stage = 1; stage <= 3; stage++)
        {
            gallery.Show(stage, 0, false, false, true, true);
            var house = gallery.houses[stage-1];
            var root = house.transform;
            Check(root.position == Center && root.localScale == Vector3.one, "plot changed");
            Check(!house.GetComponentInChildren<Collider>(true), "unexpected collider");
            Mesh shell = root.Find("Base/ShellClose").GetComponent<MeshFilter>().sharedMesh;
            if (stage == 1) shared = shell;
            Check(shared == shell, "base not shared");
            var levels = house.GetComponent<LODGroup>().GetLODs();
            Check(levels.Length == 3 && levels[1].renderers.Length <= 3, "LOD count");
            for (int i = 0; i < levels.Length; i++)
            {
                int triangles = 0;
                foreach (var r in levels[i].renderers)
                {
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                    triangles += (int)mesh.GetIndexCount(0)/3;
                    Check(mesh.subMeshCount == 1 && mesh.HasVertexAttribute(VertexAttribute.Color)
                        && mesh.HasVertexAttribute(VertexAttribute.Normal) &&
                        r.sharedMaterial.shader.name == "Grimbel/Enamel" &&
                        !ShaderUtil.ShaderHasError(r.sharedMaterial.shader), r.name + " material");
                    var lo = r.bounds.min - Center;
                    var hi = r.bounds.max - Center;
                    bool annex = r.name.StartsWith("Woodstore", StringComparison.Ordinal);
                    Debug.Log($"B1 {r.name} {lo:F4} to {hi:F4}");
                    Check(lo.x >= (annex ? .6f : -1.001f) && hi.x <= (annex ? 2.001f : 1.001f)
                        && lo.z >= -1.001f && hi.z <= 1.001f && lo.y >= -.001f, "bounds " + r.name);
                    if (annex || r.name.StartsWith("Shell", StringComparison.Ordinal))
                        Check(Mathf.Abs(lo.y) < .001f,"floating " + r.name);
                }
                Check(triangles <= new[]{8000,3500,1200}[i], "triangle budget");
                Debug.Log($"B1 {stage} LOD{i} triangles={triangles} renderers={levels[i].renderers.Length}");
            }
            for (int q = 0; q < 4; q++)
            {
                root.rotation = Quaternion.Euler(0,90*q,0);
                Check(root.Find("Entrance").position == Center + root.forward, "door");
                Check(root.Find("Side").position == Center + root.right, "socket");
                if (stage == 1) continue;
                var annex = root.Find("Side/Woodstore");
                Check(annex.position == Center + root.right*1.5f, "side plot");
                gallery.Show(stage,q,false,false,true,false);
                Check(!annex.gameObject.activeInHierarchy && root.Find("Roof").gameObject.activeInHierarchy,
                    "detached roof");
                gallery.Show(stage,q,false,false,true,true);
            }
            root.rotation = Quaternion.identity;
        }
        Physics.SyncTransforms();
        for (int x = 7; x <= 9; x++)
            for (int z = 4; z <= 6; z++)
            {
                var origin = new Vector3(x+.5f,8,z+.5f);
                Check(Physics.Raycast(origin, Vector3.down, out var hit, 10)
                    && Mathf.Abs(hit.point.y-Center.y)<.001f, $"plot height {x},{z}");
            }
    }

    static void Series(CottageGallery gallery, Camera eye, int height, bool focus, bool close)
    {
        string prefix = $"{height}-{(focus ? "Gallery" : close ? "Near" : "Normal")}";
        int size = focus ? 608 : close ? height/4 : height/6;
        var sheet = new Texture2D(4*size,4*size,TextureFormat.RGB24,false);
        var frame = new Texture2D(eye.pixelWidth,height,TextureFormat.RGB24,false);
        try
        {
            for (int q = 0; q < 4; q++)
            {
                gallery.Show(0,q,close,false,focus,true);
                eye.Render();
                var pose = (eye.transform.position, eye.transform.rotation, eye.orthographicSize);
                var center = eye.WorldToScreenPoint(Center+new Vector3(.38f,1.36f,0));
                int x = Mathf.Clamp(Mathf.RoundToInt(center.x)-size/2,0,frame.width-size);
                int y = Mathf.Clamp(Mathf.RoundToInt(center.y)-size/2,0,height-size);
                Debug.Log($"B1 {prefix} Q{q} {pose.Item1:F4} {pose.Item2:F4} {pose.Item3:F5} crop {x},{y},{size}");
                Color32[] last = null;
                for (int stage=0; stage<=3; stage++)
                {
                    gallery.Show(stage,q,close,false,focus,true);
                    Check(pose==(eye.transform.position,eye.transform.rotation,eye.orthographicSize),"camera drift");
                    Canvas.ForceUpdateCanvases();
                    UnityEngine.Random.InitState(758);
                    eye.Render();
                    RenderTexture.active = eye.targetTexture;
                    frame.ReadPixels(new Rect(0,0,frame.width,height),0,0);
                    frame.Apply();
                    File.WriteAllBytes($"{Output}{prefix}-{q}-{stage}.jpg",frame.EncodeToJPG(94));
                    sheet.ReadPixels(new Rect(x,y,size,size),size*stage,size*(3-q));
                    var pixels = frame.GetPixels32();
                    Check(pixels.Distinct().Take(500).Count() == 500, "empty image");
                    Check(!pixels.Any(p => p.r>248 && p.g<8 && p.b>248),"pink pixels");
                    if (last!=null)
                    {
                        int changed = 0;
                        for (int j=y; j<y+size; j++)
                            for (int k=x; k<x+size; k++)
                            {
                                int at = j*frame.width+k;
                                if (Math.Abs(pixels[at].r-last[at].r)>24) changed++;
                            }
                        Debug.Log($"B1 {prefix} Q{q} stage {stage} changed={changed}");
                        Check(changed > 30, "stage invisible");
                    }
                    last = pixels;
                }
            }
            sheet.Apply();
            File.WriteAllBytes(Output+prefix+".jpg",sheet.EncodeToJPG(focus ? 70 : 92));
        }
        finally { Object.DestroyImmediate(frame); Object.DestroyImmediate(sheet); }
    }

    // Synchronous editor render and one-pixel readback. This is a relative
    // diagnostic, not player frame time. Exclude image encoding and scene changes.
    static void Measure(CottageGallery gallery, Camera eye)
    {
        var pixel = new Texture2D(1,1,TextureFormat.RGB24,false);
        try
        {
            foreach (int stage in new[]{0,3,3,0})
            {
                gallery.Show(stage,0,false,false,false,true);
                var samples = new double[30];
                for (int i=-4; i<samples.Length; i++)
                {
                    double start = Time.realtimeSinceStartupAsDouble;
                    eye.Render();
                    RenderTexture.active = eye.targetTexture;
                    pixel.ReadPixels(new Rect(0,0,1,1),0,0,false);
                    if (i>=0) samples[i]=(Time.realtimeSinceStartupAsDouble-start)*1000;
                }
                Debug.Log($"B1 samples {eye.pixelHeight} {stage} "+string.Join(",",samples.Select(v=>v.ToString("F3",System.Globalization.CultureInfo.InvariantCulture))));
                Array.Sort(samples);
                Debug.Log($"B1 ms {eye.pixelHeight} stage {stage} median={(samples[14]+samples[15])*.5:F3} p95={samples[28]:F3}");
            }
        }
        finally { Object.DestroyImmediate(pixel); }
    }

    public static void Run()
    {
        Directory.CreateDirectory(Output);
        EditorSceneManager.OpenScene(CottageBuild.Scene);
        ShaderUtil.allowAsyncCompilation = false;
        var eye = Camera.main;
        var gallery = eye.GetComponent<CottageGallery>();
        var land = eye.GetComponent<GapView>();
        var old = RenderTexture.active;
        var random = UnityEngine.Random.state;
        try
        {
            foreach (int height in new[]{720,1080})
            {
                var target = new RenderTexture(height*16/9,height,24);
                eye.targetTexture = target;
                try
                {
                    gallery.Open();
                    string before = JsonUtility.ToJson(land.Mission.Game.Capture());
                    Geometry(gallery);
                    foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                        skin.forceMatrixRecalculationPerRender = true;
                    if (height==720) Series(gallery,eye,height,true,true);
                    Series(gallery,eye,height,false,false);
                    Series(gallery,eye,height,false,true);
                    Measure(gallery,eye);
                    Check(land.Mission.Game.Step==0 && before==JsonUtility.ToJson(land.Mission.Game.Capture()),"state changed");
                }
                finally
                {
                    RenderTexture.active = old;
                    eye.targetTexture = null;
                    Object.DestroyImmediate(target);
                }
            }
            Debug.Log("CottageCheck passed");
        }
        finally { UnityEngine.Random.state = random; }
    }
}
