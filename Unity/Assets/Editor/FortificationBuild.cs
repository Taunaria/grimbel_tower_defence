using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Grimbel.Map;

// The B3 kit is kept separate from existing game prefabs and their IDs.
public static class FortificationBuild
{
    private const string Input = "Assets/Kit/Fortification/";
    private const string Output = "Assets/Resources/Fortification/";
    private const float Unit = 2f / 2.4f;

    private static GameObject Model(string name, Transform parent, Material material)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Input + name + ".fbx");
        if (!source) throw new InvalidOperationException("Missing model " + name);
        var item = (GameObject)PrefabUtility.InstantiatePrefab(source);
        item.name = name;
        item.transform.SetParent(parent, false);
        if (!material) throw new InvalidOperationException("Missing material for " + name);
        foreach (var renderer in item.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = material;
        return item;
    }

    private static GameObject Part(string name, Transform parent, Vector3 position)
    {
        var anchor = new GameObject(name);
        anchor.transform.SetParent(parent, false);
        anchor.transform.localPosition = position;
        var paint = AssetDatabase.LoadAssetAtPath<Material>("Assets/Kit/Enamel.mat");
        var levels = new System.Collections.Generic.List<LOD>();
        for (int i = 0; i < 3; i++)
        {
            var path = name + (i == 0 ? "" : "LOD" + i);
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(Input + path + ".fbx"))
            {
                if (i == 0) throw new InvalidOperationException("Missing model " + name);
                break;
            }
            var part = Model(path, anchor.transform, paint);
            levels.Add(new LOD(i == 0 ? .2f : i == 1 ? .07f : 0, part.GetComponentsInChildren<Renderer>()));
        }
        if (levels.Count == 3)
        {
            var group = anchor.AddComponent<LODGroup>();
            group.SetLODs(levels.ToArray());
            group.RecalculateBounds();
        }
        return anchor;
    }

    private static void Save(string name, Action<Transform> build)
    {
        var root = new GameObject(name);
        try
        {
            build(root.transform);
            root.transform.localScale = Vector3.one * Unit;
            if (!PrefabUtility.SaveAsPrefabAsset(root, Output + name + ".prefab"))
                throw new InvalidOperationException("Could not save " + name);
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static Mesh CornerMesh(int level, Material material)
    {
        string suffix = level == 0 ? "" : "LOD" + level;
        var stage = new GameObject("Corner assembly");
        try
        {
            Model("B3Post" + suffix, stage.transform, material);
            var first = Model("B3Straight" + suffix, stage.transform, material);
            first.transform.localPosition = new Vector3(.3f, 0, 0);
            first.transform.localScale = Vector3.Scale(first.transform.localScale, new Vector3(.5f, 1, 1));
            var second = Model("B3Straight" + suffix, stage.transform, material);
            second.transform.localPosition = new Vector3(0, 0, .3f);
            second.transform.localScale = Vector3.Scale(second.transform.localScale, new Vector3(.5f, 1, 1));
            second.transform.localRotation = Quaternion.Euler(0, 90, 0) * second.transform.localRotation;
            var parts = stage.GetComponentsInChildren<MeshFilter>().Select(f => new CombineInstance
            {
                mesh = f.sharedMesh,
                transform = stage.transform.worldToLocalMatrix * f.transform.localToWorldMatrix
            }).ToArray();
            var mesh = new Mesh { name = "B3CornerLOD" + level };
            mesh.CombineMeshes(parts, true, true);
            string path = Input + "B3CornerLOD" + level + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(mesh, existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        finally { UnityEngine.Object.DestroyImmediate(stage); }
    }

    [MenuItem("Grimbel/Build fortification preview")]
    public static void Run()
    {
        System.IO.Directory.CreateDirectory(Output);
        AssetDatabase.Refresh();
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Input.TrimEnd('/') }))
            AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
        Save("Straight", root => Part("B3Straight", root, Vector3.zero));
        Save("Repaired", root =>
        {
            Part("B3Straight", root, Vector3.zero);
            var repair = Part("B3Repair", root, Vector3.zero);
            var renderers = repair.GetComponentsInChildren<Renderer>();
            var group = repair.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(.2f, renderers), new LOD(.07f, renderers), new LOD(0, renderers) });
            group.RecalculateBounds();
        });
        Save("Post", root => Part("B3Post", root, Vector3.zero));
        Save("Corner", root =>
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Kit/Enamel.mat");
            var levels = new LOD[3];
            for (int i = 0; i < levels.Length; i++)
            {
                var part = new GameObject("CornerLOD" + i);
                part.transform.SetParent(root, false);
                part.AddComponent<MeshFilter>().sharedMesh = CornerMesh(i, material);
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                levels[i] = new LOD(i == 0 ? .2f : i == 1 ? .07f : 0, new[] { renderer });
            }
            var group = root.gameObject.AddComponent<LODGroup>();
            group.SetLODs(levels);
            group.RecalculateBounds();
        });
        Save("Gate", root =>
        {
            Part("B3GateFrame", root, Vector3.zero);
            Part("B3GateLeft", root, new Vector3(.965f, 0, 0));
            Part("B3GateRight", root, new Vector3(-.965f, 0, 0));
        });
        Save("Tower", root =>
        {
            var pennant = Part("B3TowerPennant", root, new Vector3(0, 2.45f, 1.35f));
            var upgrade = new GameObject("Upgrade").transform;
            upgrade.SetParent(root, false);
            upgrade.localPosition = Vector3.up * 4;
            var levels = new LOD[3];
            for (int i = 0; i < levels.Length; i++)
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(i == 2 ? "Assets/Kit/Enamel.mat" : "Assets/Kit/Watchtower.mat");
                var body = Model("B3TowerBody" + i, root, material);
                var roof = Model("B3TowerRoof" + i, root, material);
                var parts = body.GetComponentsInChildren<Renderer>().Concat(roof.GetComponentsInChildren<Renderer>());
                if (i < 2) parts = parts.Concat(pennant.GetComponentsInChildren<Renderer>());
                levels[i] = new LOD(i == 0 ? .2f : i == 1 ? .07f : 0, parts.ToArray());
            }
            var group = root.gameObject.AddComponent<LODGroup>();
            group.SetLODs(levels);
            group.RecalculateBounds();
        });
        AssetDatabase.SaveAssets();
        Debug.Log("FortificationBuild saved preview prefabs");
    }

    public static void BuildGallery()
    {
        Run();
        ProjectCheck.Run();
        const string scenePath = "Assets/FortificationPreview/FortificationGallery.unity";
        var scene = Camera.main.gameObject.scene;
        if (!EditorSceneManager.SaveScene(scene, scenePath, true))
            throw new InvalidOperationException("Could not create gallery scene");
        scene = EditorSceneManager.OpenScene(scenePath);
        var camera = Camera.main;
        camera.GetComponent<GapView>().enabled = false;
        var gallery = camera.gameObject.AddComponent<FortificationGallery>();
        var root = new GameObject("B3 Fortification");
        gallery.kit = root;
        void Place(string name, Vector3 position, float angle = 0)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Output + name + ".prefab");
            if (!source) throw new InvalidOperationException("Missing prefab " + name);
            var item = (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
            item.transform.SetParent(root.transform, false);
            item.transform.SetPositionAndRotation(position, Quaternion.Euler(0, angle, 0));
            PrefabUtility.RecordPrefabInstancePropertyModifications(item.transform);
        }
        for (int i = 0; i < 3; i++) Place(i == 1 ? "Repaired" : "Straight", new Vector3(3 + i, 1.5f, 4));
        for (int i = 0; i < 3; i++) Place("Post", new Vector3(2.5f + i, 1.5f, 4));
        Place("Corner", new Vector3(5.5f, 1.5f, 4));
        Place("Gate", new Vector3(6.93f, 1.5f, 4));
        Place("Tower", new Vector3(9.2f, 1.5f, 5.3f), 198);
        var worker = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Grimbel/Worker.prefab");
        if (!worker) throw new InvalidOperationException("Missing crew comparison prefab");
        var crew = (GameObject)PrefabUtility.InstantiatePrefab(worker, scene);
        crew.name = "PreviewCrew";
        crew.transform.SetParent(root.transform, false);
        crew.transform.position = new Vector3(9.2f, 3.3f, 5.3f);
        PrefabUtility.RecordPrefabInstancePropertyModifications(crew.transform);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save gallery scene");
        Debug.Log("FortificationBuild saved standalone gallery");
    }

    public static void BuildPlayer()
    {
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/FortificationPreview/FortificationGallery.unity" },
            target = BuildTarget.StandaloneOSX,
            locationPathName = "Builds/FortificationCheck.app",
            options = BuildOptions.Development,
            extraScriptingDefines = new[] { "GTD_FORTIFICATION_CHECK" }
        }).summary;
        if (result.result != UnityEditor.Build.Reporting.BuildResult.Succeeded || result.totalErrors != 0)
            throw new InvalidOperationException($"Gallery player build failed with {result.totalErrors} errors");
        Debug.Log($"Fortification player built, {result.totalWarnings} warnings");
    }
}
