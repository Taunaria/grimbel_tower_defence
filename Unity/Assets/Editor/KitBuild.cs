using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Motion = Grimbel.Map.GrimbelActor.Action;

public static class KitBuild
{
    private const string Kit = "Assets/Kit/";
    private const string Pilot = "Assets/Resources/Pilot/";
    private const string Output = "Assets/Resources/Grimbel/";
    private const string MotionPath = Kit+"Models/Motion.fbx";
    private const float Unit = 2f/2.4f;

    private static Material Paint(string name, bool blue = false)
    {
        var path = Kit+name+(blue ? "Blue" : "")+".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(Shader.Find(name == "Enamel" ? "Grimbel/Enamel" : "Grimbel/Pilot"));
            AssetDatabase.CreateAsset(mat,path);
        }
        if (name != "Enamel")
        {
            mat.SetFloat("_Blue", blue ? 1 : 0);
            mat.SetTexture("_BaseMap", Resources.Load<Texture2D>("Pilot/"+name+"Color"));
            mat.SetTexture("_Normal", Resources.Load<Texture2D>("Pilot/"+name+"NormalGL"));
            mat.SetTexture("_ORM", Resources.Load<Texture2D>("Pilot/"+name+"ORM"));
            EditorUtility.SetDirty(mat);
        }
        return mat;
    }

    private static GameObject Model(string name, Transform parent, bool pilot = false, bool blue = false)
    {
        var path = (pilot ? Pilot : Kit+"Models/")+name+".fbx";
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        model.name = name;
        model.transform.SetParent(parent,false);
        foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            renderer.sharedMaterial = Paint(pilot ? name : "Enamel",blue);
        return model;
    }

    private static AnimationClip[] LoadClips(string path) =>
        AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__")).ToArray();

    private static void Character(GameObject root)
    {
        bool worker = root.name=="Worker";
        var actor = root.AddComponent<GrimbelActor>();
        actor.rig = Model("Worker",root.transform,true,!worker);
        if (actor.rig.TryGetComponent<Animator>(out var animator)) animator.enabled = false;
        var skin = actor.rig.GetComponentInChildren<SkinnedMeshRenderer>();
        skin.localBounds = new Bounds(Vector3.zero,Vector3.one*2.8f/skin.rootBone.lossyScale.x);
        var motions = LoadClips(MotionPath);
        actor.clips = new AnimationClip[Enum.GetNames(typeof(Motion)).Length];
        var actions = worker ? new[]{Motion.Idle,Motion.Walk,Motion.Run,Motion.Hammer,Motion.Dig}
            : new[]{Motion.Idle,Motion.Walk,Motion.Hurt,Motion.Fall};
        if (root.name=="Climber") actions=actions.Append(Motion.Climb).ToArray();
        foreach (var action in actions)
            actor.clips[(int)action] = action==Motion.Walk ? LoadClips(Pilot+"Worker.fbx").Single()
                : motions.Single(c=>c.name==action.ToString());
        actor.Sample(Motion.Idle,0);

        // Orient in pilot space before parenting. FBX bones have a 100x scale.
        Transform Socket(string bone, string label, Vector3 offset)
        {
            var anchor = skin.bones.Single(b=>b.name=="mixamorig:"+bone);
            var socket = new GameObject(label).transform;
            socket.position = anchor.position+offset;
            socket.SetParent(anchor,true);
            return socket;
        }

        if (worker)
        {
            var palm = Socket("RightHand","Grip",Vector3.zero);
            palm.rotation=Quaternion.Euler(0,0,180);
            GameObject Tool(string name, float offset)
            {
                var tool=(GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(Output+name+".prefab"));
                tool.transform.SetParent(palm,false);
                tool.transform.localScale=Vector3.one;
                tool.transform.localPosition=Vector3.down*offset;
                tool.SetActive(false);
                return tool;
            }
            actor.hammer=Tool("Hammer",0);
            actor.shovel=Tool("Shovel",.23f);
        }
        else if (root.name=="Walker")
            Model("GuardCap",Socket("Head","Crest",Vector3.up*.053f));
        else
        {
            Model("Goggles",Socket("Head","Visor",Vector3.up*.018f));
            Model("Pack",Socket("Spine2","Harness",Vector3.zero));
        }
    }

    [MenuItem("Grimbel/Rebuild model prefabs")]
    public static void Run()
    {
        Directory.CreateDirectory(Output);
        AssetDatabase.Refresh();
        foreach (string name in new[]{"Hammer","Shovel","Stake","Barrow","Logs","Scaffold","Cauldron",
                     "Workshop","Tree","Boulder","Ballista","Wall","Watchtower","Worker","Walker","Climber"})
        {
            var root=new GameObject(name);
            try
            {
                if (name=="Worker" || name=="Walker" || name=="Climber") Character(root);
                else Model(name,root.transform,name=="Wall" || name=="Watchtower");
                if (name=="Watchtower")
                {
                    var socket=new GameObject("Upgrade").transform;
                    socket.SetParent(root.transform,false);
                    socket.localPosition=Vector3.up*4;
                }
                root.transform.localScale=Vector3.one*Unit;
                if (!PrefabUtility.SaveAsPrefabAsset(root,Output+name+".prefab"))
                    throw new InvalidOperationException(name);
            }
            finally { Object.DestroyImmediate(root); }
        }
        var stage = new GameObject("Showcase");
        try
        {
            Model("Plinth",stage.transform);
            PrefabUtility.SaveAsPrefabAsset(stage,"Assets/Resources/Showcase.prefab");
        }
        finally { Object.DestroyImmediate(stage); }
        AssetDatabase.SaveAssets();
        Debug.Log("KitBuild saved 16 prefabs");
    }
}
