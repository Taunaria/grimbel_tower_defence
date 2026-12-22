using System;
using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class SquareCheck
{
    public static void BuildAndRun()
    {
        SquareBuild.Run();
        Run();
    }

    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene(SquareBuild.Scene);
        if (!scene.isLoaded) throw new InvalidOperationException("Gallery scene missing");
        var camera = Camera.main;
        var gallery = camera.GetComponent<SquareGallery>();
        if (!gallery || !gallery.square || !gallery.worker || !gallery.carrier || !gallery.hand || !gallery.stirrer)
            throw new InvalidOperationException("Gallery references");
        if (gallery.square.GetComponentsInChildren<Collider>().Length != 0)
            throw new InvalidOperationException("Decor must not add collisions");
        var groups = gallery.square.GetComponentsInChildren<LODGroup>();
        if (groups.Length != 3 || groups.Any(g => g.GetLODs().Length != 3))
            throw new InvalidOperationException("Expected stage, kettle and basket with three levels");
        var spoonMesh = gallery.stirrer.GetComponentInChildren<MeshFilter>().sharedMesh;
        int[] limits = { 7000, 3000, 1000 };
        for (int i=0; i<3; i++)
        {
            long triangles = (long)spoonMesh.GetIndexCount(0) / 3;
            int renderers = 1;
            foreach (var group in groups)
                foreach (var renderer in group.GetLODs()[i].renderers)
                {
                    triangles += (long)renderer.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3;
                    renderers++;
                }
            if (triangles > limits[i] || renderers > 4)
                throw new InvalidOperationException($"Gallery LOD {i}: {triangles} triangles, {renderers} renderers");
            Debug.Log($"SquareCheck LOD {i}: {triangles} triangles, {renderers} renderers excluding characters");
        }
        if (gallery.square.Find("CauldronPlain") == null) throw new InvalidOperationException("Missing objective");
        var pot = gallery.square.Find("CauldronPlain").GetComponentInChildren<Renderer>();
        if (!pot || !pot.enabled || !pot.sharedMaterial) throw new InvalidOperationException("Pot renderer missing");
        if (pot.bounds.size.x < .5f || pot.bounds.size.y < .5f) throw new InvalidOperationException("Pot imported at wrong scale");
        Debug.Log($"SquareCheck pot bounds={pot.bounds} active={pot.gameObject.activeInHierarchy} material={pot.sharedMaterial.name}");
        for (int step=0; step<16; step++)
        {
            gallery.Pose(step/16f);
            var end=gallery.stirrer.position + gallery.stirrer.up * (gallery.stirrer.localScale.y * 2f / 2.4f);
            if ((end-gallery.hand.position).magnitude > .01f)
                throw new InvalidOperationException("Stirrer loses hand contact at phase " + step);
        }
        gallery.Pose(.5f);
        Debug.Log($"SquareCheck hand={gallery.hand.position} soup={gallery.stirrer.position}");
        var stirMesh = gallery.stirrer.GetComponentInChildren<MeshFilter>();
        Debug.Log($"SquareCheck stirrer localBounds={stirMesh.sharedMesh.bounds} worldBounds={stirMesh.GetComponent<Renderer>().bounds} transform={stirMesh.transform.localToWorldMatrix}");
        if ((gallery.stirrer.position + gallery.stirrer.up * (gallery.stirrer.localScale.y * 2f / 2.4f) - gallery.hand.position).magnitude > .01f)
            throw new InvalidOperationException("Stirrer does not reach hand");
        gallery.Frame(camera);
        Directory.CreateDirectory("artifacts/1109");
        foreach (int height in new[] { 720, 1080 })
        {
            int width = height * 16 / 9;
            var target = new RenderTexture(width, height, 24);
            var old = RenderTexture.active;
            var previous = camera.targetTexture;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0,0,width,height),0,0);
                image.Apply();
                var pixels = image.GetPixels32();
                if (pixels.Distinct().Take(250).Count() < 250 ||
                    pixels.Any(p => p.r > 248 && p.g < 8 && p.b > 248))
                    throw new InvalidOperationException("Empty or magenta gallery image");
                File.WriteAllBytes("artifacts/1109/Gallery-" + height + ".png",image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = old;
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(target);
            }
        }
        var light = Object.FindFirstObjectByType<Light>();
        if (!light) throw new InvalidOperationException("Gallery light missing");
        var color = light.color;
        var intensity = light.intensity;
        var originalSize = camera.orthographicSize;
        var buffer = new RenderTexture(1280,720,24);
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        var snapshot = new Texture2D(1280,720,TextureFormat.RGB24,false);
        try
        {
            camera.targetTexture=buffer;
            void Save(string name)
            {
                camera.Render();
                RenderTexture.active=buffer;
                snapshot.ReadPixels(new Rect(0,0,1280,720),0,0);
                snapshot.Apply();
                if (snapshot.GetPixels32().Distinct().Take(250).Count()<250)
                    throw new InvalidOperationException(name+" empty");
                File.WriteAllBytes("artifacts/1109/"+name+".png",snapshot.EncodeToPNG());
            }
            camera.orthographicSize=1.5f;
            Save("Gallery-Close");
            camera.orthographicSize=originalSize;
            light.color=new Color(.32f,.42f,.75f);
            light.intensity=.35f;
            Save("Gallery-Night");
            light.color=color;
            light.intensity=intensity;
            for (int level=0; level<3; level++)
            {
                foreach (var group in groups) group.ForceLOD(level);
                Save("Gallery-LOD"+level);
            }
        }
        finally
        {
            foreach (var group in groups) group.ForceLOD(-1);
            light.color=color;
            light.intensity=intensity;
            camera.orthographicSize=originalSize;
            camera.targetTexture=previousTarget;
            RenderTexture.active=previousActive;
            Object.DestroyImmediate(snapshot);
            Object.DestroyImmediate(buffer);
        }
        Debug.Log("SquareCheck passed: combined stage and basket, three LODs, 720p and 1080p");
    }
}
