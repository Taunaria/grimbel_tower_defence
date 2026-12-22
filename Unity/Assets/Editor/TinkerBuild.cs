using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class TinkerBuild
{
    const string Folder = "Assets/TinkerPreview/";
    public const string Scene = Folder + "TinkerGallery.unity";
    const string Library = "Assets/Kit/Models/Buildings/B2/Tinker.fbx";
    const float Unit = 2f/2.4f;

    static Transform Socket(Transform parent, string name, Vector3 position)
    {
        var node = new GameObject(name).transform;
        node.SetParent(parent,false);
        node.localPosition = position;
        return node;
    }

    static GameObject Module(string name, MeshFilter[] meshes, Material paint)
    {
        var root = new GameObject(name);
        try
        {
            MeshFilter Source(string id) => meshes.Single(m => m.name == id);
            TinkerHoist rig = null;
            if (name == "Crane")
            {
                rig = root.AddComponent<TinkerHoist>();
                Transform Pivot(string id) => Socket(root.transform,id,Source(id+"Close").transform.position*Unit);
                rig.wheel = Pivot("Wheel");
                rig.line = Pivot("Line");
                rig.hook = Pivot("Hook");
                rig.Pose(0);
            }
            var group = root.AddComponent<LODGroup>();
            var levels = new LOD[3];
            string[] detail = {"Close","Normal","Distant"};
            for (int i=0; i<3; i++)
            {
                var parts = new System.Collections.Generic.List<Renderer>();
                void Part(string id, Transform parent)
                {
                    var src = Source(id+detail[i]);
                    var node = Socket(parent,src.name,Vector3.zero);
                    node.localRotation = src.transform.rotation;
                    node.localScale = src.transform.lossyScale * Unit;
                    node.gameObject.AddComponent<MeshFilter>().sharedMesh = src.sharedMesh;
                    var renderer = node.gameObject.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = paint;
                    parts.Add(renderer);
                }
                if (rig)
                {
                    Part("Mast",root.transform);
                    if (i==0) Part("Wheel",rig.wheel);
                    Part("Line",rig.line);
                    Part("Hook",rig.hook);
                }
                else Part(name,root.transform);
                levels[i] = new LOD(i==0 ? .2f : i==1 ? .07f : 0,parts.ToArray());
            }
            group.SetLODs(levels);
            // Same projected height for all modules on the orthographic board.
            group.size = 2.3f;
            group.localReferencePoint = Vector3.up;
            return PrefabUtility.SaveAsPrefabAsset(root,Folder+name+".prefab");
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
            locationPathName = "Builds/TinkerCheck.app",
            options = BuildOptions.Development,
            extraScriptingDefines = new[] { "GTD_TINKER_CHECK" }
        }).summary;
        if (result.result != UnityEditor.Build.Reporting.BuildResult.Succeeded || result.totalErrors != 0)
            throw new InvalidOperationException($"Gallery build failed with {result.totalErrors} errors");
        Debug.Log($"Tinker player built, {result.totalWarnings} warnings");
    }

    public static void Run()
    {
        ProjectCheck.Run();
        var library = AssetDatabase.LoadAssetAtPath<GameObject>(Library);
        var paint = AssetDatabase.LoadAssetAtPath<Material>("Assets/Kit/Enamel.mat");
        if (!library || !paint) throw new InvalidDataException(Library);
        var meshes = library.GetComponentsInChildren<MeshFilter>();
        if (!EditorSceneManager.SaveScene(Camera.main.gameObject.scene,Scene,true)) throw new IOException(Scene);
        var scene = EditorSceneManager.OpenScene(Scene);
        var eye = Camera.main;
        eye.GetComponent<GapView>().enabled = false;
        var gallery = eye.gameObject.AddComponent<TinkerGallery>();
        var root = gallery.shop = new GameObject("Tinker");
        root.transform.position = new Vector3(8.5f,1.5f,5);
        GameObject Mount(string name, float x, float z)
        {
            var socket = Socket(root.transform,name+"Socket",new Vector3(x,0,z));
            var prefab = Module(name,meshes,paint);
            return (GameObject)PrefabUtility.InstantiatePrefab(prefab,socket);
        }
        Mount("House",.5f,0);
        Socket(root.transform,"Entrance",new Vector3(.5f,0,1));
        gallery.bank = Mount("Bank",-.735f,.45f);
        gallery.canopy = Mount("Canopy",-.735f,.45f);
        gallery.crane = Mount("Crane",-1,-.55f).GetComponent<TinkerHoist>();
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException(Scene);
        Debug.Log("TinkerBuild saved four modules and gallery");
    }
}
