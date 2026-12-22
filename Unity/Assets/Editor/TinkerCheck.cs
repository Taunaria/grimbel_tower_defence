using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class TinkerCheck
{
    const string Output = "artifacts/1104/";

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("TinkerCheck: "+detail);
    }

    static void Geometry(TinkerGallery g)
    {
        var root = g.shop.transform;
        var rig = g.crane;
        Physics.SyncTransforms();
        for (int x=7; x<=9; x++)
            for (int z=4; z<=5; z++)
                Check(Physics.Raycast(new Vector3(x+.5f,8,z+.5f),Vector3.down,out var hit,10)
                    && Mathf.Abs(hit.point.y-root.position.y)<.001f,"plot "+x+","+z);
        Check(!root.GetComponentInChildren<Collider>(true),"collider");
        var groups = root.GetComponentsInChildren<LODGroup>();
        Check(groups.Length==4,"modules");
        for (int i=0; i<3; i++)
        {
            var parts = groups.SelectMany(group=>group.GetLODs()[i].renderers).ToArray();
            int triangles = 0;
            foreach (var part in parts)
            {
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                triangles += (int)mesh.GetIndexCount(0)/3;
                Check(mesh.subMeshCount==1 && mesh.HasVertexAttribute(VertexAttribute.Color)
                    && mesh.HasVertexAttribute(VertexAttribute.Normal)
                    && part.sharedMaterial.shader.name=="Grimbel/Enamel","paint "+part);
                var lo = part.bounds.min-root.position;
                var hi = part.bounds.max-root.position;
                Debug.Log($"B2 {part.name} {lo:F4} {hi:F4}");
                Check(lo.x>=-1.501f && hi.x<=1.501f && lo.y>=-.001f &&
                    lo.z>=-1.001f && hi.z<=1.001f,"bounds "+part);
                if (part.transform.parent.GetComponent<LODGroup>() || part.name.StartsWith("Mast"))
                    Check(Mathf.Abs(lo.y)<.001f,"floating "+part);
            }
            Debug.Log($"B2 LOD{i} triangles={triangles} renderers={parts.Length}");
            Check(triangles<=new[]{10000,4500,1500}[i] && parts.Length<=(i==0?7:6),"budget");
        }
        var ropes = rig.line.GetComponentsInChildren<Renderer>();
        var loads = rig.hook.GetComponentsInChildren<Renderer>();
        var side = Mathf.Min(g.bank.GetComponentsInChildren<Renderer>().Min(r=>r.bounds.min.x),
            g.canopy.GetComponentsInChildren<Renderer>().Min(r=>r.bounds.min.x));
        Check((rig.line.position-rig.wheel.position-Vector3.forward*TinkerHoist.Radius).magnitude<.001f,"exit");
        for (int j=0; j<=180; j++)
        {
            g.Sample(j/30f);
            float rise = rig.hook.localPosition.y-TinkerHoist.Rest;
            if (j==0 || j==180) Check(Mathf.Abs(rise)<.001f,"return");
            if (j==90) Check(Mathf.Abs(rise-TinkerHoist.Stroke)<.001f,"top");
            foreach (var line in ropes)
                Check(Math.Abs(line.bounds.min.y-rig.hook.position.y)<.001f &&
                    Math.Abs(line.bounds.max.y-rig.line.position.y)<.001f,"line length");
            foreach (var load in loads)
                Check(Math.Abs(load.bounds.min.y-root.position.y-rise)<.001f &&
                    load.bounds.max.x<side && load.bounds.max.y<rig.wheel.position.y-.108f,"clearance");
        }
        foreach (var obj in new[]{g.bank,rig.gameObject,g.canopy})
        {
            Check(PrefabUtility.IsPartOfPrefabInstance(obj),"not reusable");
            var socket = obj.transform.parent;
            var pose = obj.transform.position;
            obj.transform.SetParent(null,true);
            obj.transform.SetParent(socket,false);
            obj.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            Check((obj.transform.position-pose).magnitude<.001f,"socket "+obj.name);
        }
        for (int q=0; q<4; q++)
        {
            root.rotation=Quaternion.Euler(0,90*q,0);
            Check((root.Find("Entrance").position-root.TransformPoint(.5f,0,1)).magnitude<.001f
                && (rig.transform.position-root.TransformPoint(-1,0,-.55f)).magnitude<.001f,"turn");
        }
        root.rotation=Quaternion.identity;
    }

    static void Capture(TinkerGallery g, Camera eye, int h)
    {
        var target = new RenderTexture(h*16/9,h,24);
        var frame = new Texture2D(target.width,h,TextureFormat.RGB24,false);
        var old = RenderTexture.active;
        try
        {
            eye.targetTexture = target;
            Color32[] Shot(string name)
            {
                Canvas.ForceUpdateCanvases();
                UnityEngine.Random.InitState(758);
                eye.Render();
                RenderTexture.active=target;
                frame.ReadPixels(new Rect(0,0,target.width,h),0,0);
                frame.Apply();
                var pixels = frame.GetPixels32();
                Check(pixels.Distinct().Take(500).Count()==500 && !pixels.Any(p=>p.r>248 && p.g<8 && p.b>248),"image "+name);
                File.WriteAllBytes($"{Output}{h}-{name}.jpg",frame.EncodeToJPG(90));
                Debug.Log($"B2 {h} {name} pos={eye.transform.position:F4} degrees={eye.transform.eulerAngles:F3} zoom={eye.orthographicSize:F4}");
                return pixels;
            }
            Color32[] raised = null;
            for (int i=0; i<4; i++)
            {
                g.Frame(i,false);
                g.Sample(3);
                var image = Shot("Turn"+i);
                if (i==0) raised = image;
            }
            g.Frame(0,false);
            g.Sample(0);
            var rest = Shot("Rest");
            Check(raised.Where((p,i)=>Math.Abs(p.r-rest[i].r)>24).Take(100).Count()==100,"invisible lift");
            g.bank.SetActive(false);
            g.crane.gameObject.SetActive(false);
            g.canopy.SetActive(false);
            Shot("Bare");
            g.bank.SetActive(true);
            g.crane.gameObject.SetActive(true);
            g.canopy.SetActive(true);
            g.Frame(0,true);
            g.shop.SetActive(false);
            var before = Shot("Before");
            var pose = (eye.transform.position,eye.transform.rotation,eye.orthographicSize);
            g.shop.SetActive(true);
            g.Sample(3);
            var after = Shot("Mission");
            Check(pose==(eye.transform.position,eye.transform.rotation,eye.orthographicSize),"camera drift");
            Check(before.Where((p,i)=>Math.Abs(p.r-after[i].r)>24).Take(100).Count()==100,"invisible shop");
            g.Sample(0);
        }
        finally
        {
            RenderTexture.active=old;
            eye.targetTexture=null;
            Object.DestroyImmediate(frame);
            Object.DestroyImmediate(target);
        }
    }

    public static void RebuildAndRun()
    {
        TinkerBuild.Run();
        Run();
    }


    public static void Run()
    {
        Directory.CreateDirectory(Output);
        EditorSceneManager.OpenScene(TinkerBuild.Scene);
        ShaderUtil.allowAsyncCompilation=false;
        var eye = Camera.main;
        var gallery = eye.GetComponent<TinkerGallery>();
        gallery.Open();
        var game = eye.GetComponent<GapView>().Mission.Game;
        string state = JsonUtility.ToJson(game.Capture());
        Geometry(gallery);
        foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            skin.forceMatrixRecalculationPerRender=true;
        foreach (int h in new[]{720,1080}) Capture(gallery,eye,h);
        Check(game.Step==0 && state==JsonUtility.ToJson(game.Capture()),"state changed");
        Debug.Log("TinkerCheck passed");
    }
}
