using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class SquareBuild
{
    const string Folder = "Assets/SquarePreview/";
    public const string Scene = Folder + "SquareGallery.unity";
    const float Unit = 2f / 2.4f;

    public static void BuildPerformancePlayer()
    {
        var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes=new[] { "Assets/Scenes/SampleScene.unity" },
            target=BuildTarget.StandaloneOSX,
            locationPathName="Builds/SquarePerformance.app",
            options=BuildOptions.Development,
            extraScriptingDefines=new[] { "GTD_SQUARE_PERF" }
        }).summary;
        if (result.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded || result.totalErrors!=0)
            throw new InvalidOperationException("Square performance player build failed");
        Debug.Log("Square performance player built");
    }

    static GameObject Module(string name, MeshFilter[] meshes, Material paint)
    {
        var root = new GameObject(name);
        try
        {
            var group = root.AddComponent<LODGroup>();
            var levels = new LOD[3];
            string[] details = { "Close", "Normal", "Distant" };
            for (int i = 0; i < 3; i++)
            {
                var src = meshes.Single(m => m.name == name + details[i]);
                var part = new GameObject(src.name);
                part.transform.SetParent(root.transform, false);
                part.transform.localRotation = src.transform.localRotation;
                part.transform.localScale = src.transform.localScale * Unit;
                part.AddComponent<MeshFilter>().sharedMesh = src.sharedMesh;
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = paint;
                levels[i] = new LOD(i == 0 ? .2f : i == 1 ? .07f : 0, new Renderer[] { renderer });
            }
            group.SetLODs(levels);
            group.RecalculateBounds();
            string path = name == "Stone" ? "Assets/Resources/Square/Stone.prefab" : Folder + name + ".prefab";
            return PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { Object.DestroyImmediate(root); }
    }

    public static void Run()
    {
        ProjectCheck.Run();
        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory("Assets/Resources/Square");
        AssetDatabase.Refresh();
        var library = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Kit/Models/Buildings/B5/Square.fbx");
        var paint = AssetDatabase.LoadAssetAtPath<Material>("Assets/Kit/Enamel.mat");
        if (!library || !paint) throw new InvalidDataException("B5 library or paint missing");
        var meshes = library.GetComponentsInChildren<MeshFilter>();
        var scene = Camera.main.gameObject.scene;
        if (!EditorSceneManager.SaveScene(scene, Scene, true)) throw new IOException(Scene);
        scene = EditorSceneManager.OpenScene(Scene);
        var camera = Camera.main;
        camera.GetComponent<GapView>().enabled = false;
        var gallery = camera.gameObject.AddComponent<SquareGallery>();
        var root = new GameObject("Kesselplatz");
        root.transform.position = new Vector3(8.5f, 1.5f, 5);
        gallery.square = root.transform;
        foreach (var name in new[] { "Stone", "Platform", "Banner", "Bench", "Barrel", "Crate" })
            Module(name, meshes, paint);
        var stage = (GameObject)PrefabUtility.InstantiatePrefab(Module("Stage", meshes, paint), scene);
        stage.transform.SetParent(root.transform, false);
        var spoon = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Kit/Models/Buildings/B5/Stirrer.fbx");
        if (!spoon) throw new InvalidDataException("B5 stirrer missing");
        var kettle = new GameObject("CauldronPlain");
        kettle.transform.SetParent(root.transform, false);
        var kettleLods = new LOD[3];
        string[] levels = { "Close", "Normal", "Distant" };
        for (int i=0; i<levels.Length; i++)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Kit/Models/Buildings/B5/CauldronPlain"+levels[i]+".fbx");
            if (!source) throw new InvalidDataException("B5 kettle LOD missing");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
            model.transform.SetParent(kettle.transform, false);
            model.transform.localScale *= Unit;
            var renderers = model.GetComponentsInChildren<Renderer>();
            foreach (var renderer in renderers) renderer.sharedMaterial = paint;
            kettleLods[i] = new LOD(i==0 ? .2f : i==1 ? .07f : 0, renderers);
        }
        var kettleGroup=kettle.AddComponent<LODGroup>();
        kettleGroup.SetLODs(kettleLods);
        kettleGroup.RecalculateBounds();
        var worker = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Grimbel/Worker"), scene);
        worker.transform.SetParent(root.transform, false);
        worker.transform.localPosition = new Vector3(-.82f,.71f,-.63f);
        worker.transform.localRotation = Quaternion.Euler(0,225,0);
        gallery.worker = worker.GetComponent<GrimbelActor>();
        gallery.worker.Sample(GrimbelActor.Action.Idle, .5f);
        gallery.hand = worker.GetComponentsInChildren<Transform>().Single(t => t.name == "Grip");
        var stirrerRoot = new GameObject("StirrerPivot");
        stirrerRoot.transform.SetParent(root.transform, false);
        gallery.stirrer = stirrerRoot.transform;
        var stirrer = (GameObject)PrefabUtility.InstantiatePrefab(spoon, scene);
        stirrer.transform.SetParent(stirrerRoot.transform, false);
        stirrer.transform.localScale *= Unit;
        foreach (var renderer in stirrer.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = paint;
        var carrier = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Grimbel/Worker"), scene);
        carrier.transform.SetParent(root.transform, false);
        carrier.transform.localPosition = new Vector3(1.0f,0,-.8f);
        carrier.transform.localRotation = Quaternion.Euler(0,-40,0);
        gallery.carrier = carrier.GetComponent<GrimbelActor>();
        gallery.carrier.Sample(GrimbelActor.Action.Walk, .3f);
        gallery.Pose(.5f);
        var hand = carrier.GetComponentsInChildren<Transform>().Single(t => t.name == "Grip");
        var basket = (GameObject)PrefabUtility.InstantiatePrefab(Module("Basket", meshes, paint), scene);
        basket.transform.SetPositionAndRotation(hand.position + root.transform.TransformDirection(new Vector3(0,-.15f,.12f)), root.transform.rotation);
        basket.transform.SetParent(hand, true);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException(Scene);
        Debug.Log("SquareBuild saved six modules and gallery");
    }
}
