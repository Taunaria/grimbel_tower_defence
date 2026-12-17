using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Motion = Grimbel.Map.GrimbelActor.Action;

public static class KitCheck
{
    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    private static byte[] Frame(Camera camera, string name)
    {
        var old = RenderTexture.active;
        var rt = camera.targetTexture;
        var tex = new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        try
        {
            camera.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            tex.Apply();
            var pixels=tex.GetPixels32();
            Require(pixels.Distinct().Take(250).Count()==250 && !pixels.Any(p=>p.r>248 && p.b>248 && p.g<8),name);
            var bytes=tex.EncodeToJPG(90);
            File.WriteAllBytes("artifacts/759/"+name+".jpg",bytes);
            return bytes;
        }
        finally { RenderTexture.active=old; Object.DestroyImmediate(tex); }
    }

    private static void Character(GrimbelActor actor)
    {
        var skin=actor.GetComponentInChildren<SkinnedMeshRenderer>();
        Require(skin.bones.Length>15 && skin.bones.All(t=>t),actor.name+" bones");
        var expected=actor.name switch {
            "Worker"=>new[]{Motion.Idle,Motion.Walk,Motion.Run,Motion.Hammer,Motion.Dig},
            "Climber"=>new[]{Motion.Idle,Motion.Walk,Motion.Hurt,Motion.Fall,Motion.Climb},
            _=>new[]{Motion.Idle,Motion.Walk,Motion.Hurt,Motion.Fall}
        };
        foreach (var m in expected)
        {
            var clip=actor.clips[(int)m];
            Require(clip && clip.length>.9f && clip.events.Length==0,actor.name+" "+m);
            actor.Sample(m,0);
            var before=skin.bones.Select(t=>t.localRotation).ToArray();
            float delta=0;
            for (int j=1;j<=8;j++)
            {
                actor.Sample(m,j/8f);
                delta=Mathf.Max(delta,skin.bones.Select((t,k)=>Quaternion.Angle(t.localRotation,before[k])).Max());
                if (actor.name=="Worker")
                {
                    Require(actor.hammer.activeSelf==(m==Motion.Hammer) && actor.shovel.activeSelf==(m==Motion.Dig),"Tool swap");
                    if (m==Motion.Dig || m==Motion.Hammer)
                    {
                        var tool=(m==Motion.Dig ? actor.shovel : actor.hammer).transform;
                        var hand=skin.bones.Single(b=>b.name.EndsWith("RightHand"));
                        var grip=tool.TransformPoint(Vector3.up*(m==Motion.Dig ? .23f : 0));
                        Require(Vector3.Distance(grip,hand.position)<.001f,"Hand detached");
                        if (j==4)
                        {
                            float y=tool.TransformPoint(Vector3.up*(m==Motion.Dig ? .64f : .36f)).y;
                            Debug.Log($"KitCheck {m} contact {y}");
                            Require(m==Motion.Dig ? y<0 && y>-.2f : y>.08f && y<.19f,"Tool contact");
                        }
                    }
                }
            }
            Debug.Log($"KitCheck {actor.name} {m} {delta:F2} degrees");
            Require(delta>1,actor.name+" static "+m);
        }
    }

    public static void Run()
    {
        ProjectCheck.Run();
        Directory.CreateDirectory("artifacts/759");
        var all=Resources.LoadAll<GameObject>("Grimbel");
        Require(all.Length==16,"Expected 16 prefabs");
        foreach (var prefab in all)
        {
            var renderers=prefab.GetComponentsInChildren<Renderer>(true);
            Require(renderers.Length>0 && Mathf.Abs(prefab.transform.localScale.x-2f/2.4f)<1e-5,prefab.name);
            foreach (var r in renderers)
            {
                var mat=r.sharedMaterial;
                Require(mat && mat.shader.isSupported && !ShaderUtil.ShaderHasError(mat.shader),prefab.name+" shader");
                var mesh=r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.GetComponent<MeshFilter>().sharedMesh;
                Require(mesh && mesh.vertexCount>0,prefab.name+" mesh");
                if (mat.shader.name=="Grimbel/Pilot")
                    foreach (var slot in new[]{"_BaseMap","_Normal","_ORM"})
                        Require(mat.GetTexture(slot)?.width==2048,prefab.name+" "+slot);
                else Require(mat.shader.name=="Grimbel/Enamel" &&
                    mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color),prefab.name+" paint");
            }
        }
        var camera=Camera.main;
        camera.GetComponent<GapView>().Open();
        var target=new RenderTexture(1440,900,24);
        camera.targetTexture=target;
        try
        {
            using var kit=new KitView();
            // Batch rendering samples several animation times without advancing the player loop.
            foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
                skin.forceMatrixRecalculationPerRender = true;
            ShaderUtil.allowAsyncCompilation=false;
            kit.Frame(camera);
            camera.Render();
            kit.Sample(.18f);
            Frame(camera,"Village");
            kit.Focus=1;
            kit.Frame(camera);
            kit.Sample(.15f);
            var hit=Frame(camera,"Hammer");
            kit.Digging=true;
            kit.Sample(.5f);
            Require(!Frame(camera,"Dig").SequenceEqual(hit),"No tool change");
            kit.Focus=2;
            kit.Frame(camera);
            Frame(camera,"Raiders");
            kit.Mode=6;
            kit.Angle=62;
            kit.Sample(.5f);
            kit.Frame(camera);
            Frame(camera,"Climb");
            kit.Angle=0;
            kit.Focus=3;
            kit.Frame(camera);
            var tower=kit.Upgrade.transform.parent.parent.GetComponentInChildren<Renderer>();
            var upgrade=kit.Upgrade.GetComponentInChildren<Renderer>();
            Debug.Log($"KitCheck tower {tower.bounds} upgrade {upgrade.bounds}");
            Require(upgrade.bounds.min.y<tower.bounds.max.y && upgrade.bounds.max.y>tower.bounds.max.y &&
                Mathf.Abs(tower.bounds.max.y-kit.Upgrade.transform.position.y)<.001f,"Upgrade socket");
            var built=Frame(camera,"Ballista");
            kit.Upgrade.SetActive(false);
            Require(!built.SequenceEqual(Frame(camera,"Tower")),"No visible upgrade");
            kit.Focus=0;
            kit.Frame(camera);
            var actors=Object.FindObjectsByType<GrimbelActor>(FindObjectsSortMode.None);
            Require(actors.Length==3,"Missing characters");
            foreach (var actor in actors) Character(actor);
            Debug.Log("KitCheck passed: 16 prefabs, 14 clip assignments, two tools, tower upgrade");
        }
        finally { camera.targetTexture=null; Object.DestroyImmediate(target); }
    }
}
