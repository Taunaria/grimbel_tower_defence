using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class CottageBuild
{
    public const string Folder = "Assets/CottagePreview/";
    public const string Scene = Folder + "CottageGallery.unity";
    const string Library = "Assets/Kit/Models/Buildings/B1/Cottage.fbx";

    static Transform Anchor(Transform parent, string name, Vector3 position)
    {
        var node = new GameObject(name).transform;
        node.SetParent(parent, false);
        node.localPosition = position;
        return node;
    }

    static GameObject Build(int stage, GameObject source, Material paint)
    {
        var root = new GameObject("Cottage" + new string('I', stage));
        try
        {
            float rise = stage == 3 ? 1.828f : 1.26f;
            var shell = Anchor(root.transform, "Base", Vector3.zero);
            Anchor(root.transform, "Entrance", Vector3.forward);
            var side = Anchor(root.transform, "Side", Vector3.right);
            var shed = stage > 1 ? Anchor(side, "Woodstore", Vector3.right * .5f) : null;
            var cap = Anchor(root.transform, "Roof", Vector3.up * rise);
            var group = root.AddComponent<LODGroup>();
            var levels = new LOD[3];
            string[] names = { "Close", "Normal", "Distant" };
            for (int i = 0; i < levels.Length; i++)
            {
                var parts = new System.Collections.Generic.List<Renderer>();
                void Part(string part, Transform parent)
                {
                    string name = part + names[i];
                    var src = source.GetComponentsInChildren<MeshFilter>().Single(m => m.name == name);
                    var node = Anchor(parent, name, Vector3.zero);
                    node.localRotation = src.transform.localRotation;
                    node.localScale = src.transform.localScale * (2f / 2.4f);
                    node.gameObject.AddComponent<MeshFilter>().sharedMesh = src.sharedMesh;
                    var renderer = node.gameObject.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = paint;
                    parts.Add(renderer);
                }
                Part("Shell", shell);
                if (shed) Part("Woodstore", shed);
                Part(i == 0 || stage == 1 ? "Cap" : stage == 2 ? "Braced" : "High", cap);
                if (i == 0 && stage > 1) Part("Frame", shell);
                if (i == 0 && stage == 3) Part("Loft", shell);
                levels[i] = new LOD(i == 0 ? .2f : i == 1 ? .07f : 0, parts.ToArray());
            }
            group.SetLODs(levels);
            group.RecalculateBounds();
            return PrefabUtility.SaveAsPrefabAsset(root, Folder + root.name + ".prefab");
        }
        finally { Object.DestroyImmediate(root); }
    }

    // Standalone test player. No change to the published scene list.
    public static void MacCheck()
    {
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { Scene },
            target = BuildTarget.StandaloneOSX,
            locationPathName = "Builds/CottageCheck.app",
            options = BuildOptions.Development,
            extraScriptingDefines = new[] { "GTD_COTTAGE_CHECK" }
        }).summary;
        if (result.result != UnityEditor.Build.Reporting.BuildResult.Succeeded || result.totalErrors != 0)
            throw new InvalidOperationException($"Gallery build failed with {result.totalErrors} errors");
        Debug.Log($"Cottage player built, {result.totalWarnings} warnings");
    }

    // Batch entry point, isolated from the kit rebuild and player scene list.
    public static void Run()
    {
        ProjectCheck.Run();
        var library = AssetDatabase.LoadAssetAtPath<GameObject>(Library);
        var paint = AssetDatabase.LoadAssetAtPath<Material>("Assets/Kit/Enamel.mat");
        if (!library || !paint) throw new InvalidDataException(Library);
        var scene = Camera.main.gameObject.scene;
        if (!EditorSceneManager.SaveScene(scene, Scene, true)) throw new IOException(Scene);
        scene = EditorSceneManager.OpenScene(Scene);
        var camera = Camera.main;
        camera.GetComponent<GapView>().enabled = false;
        var gallery = camera.gameObject.AddComponent<CottageGallery>();
        gallery.houses = new GameObject[3];
        for (int i = 0; i < gallery.houses.Length; i++)
        {
            var prefab = Build(i + 1, library, paint);
            var house = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            house.transform.position = CottageGallery.PlotCenter;
            house.SetActive(i == 0);
            PrefabUtility.RecordPrefabInstancePropertyModifications(house.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(house);
            gallery.houses[i] = house;
        }
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException(Scene);
        Debug.Log("CottageBuild saved three prefabs and gallery");
    }
}
