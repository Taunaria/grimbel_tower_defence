using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using Grimbel.Simulation;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class PilotCheck
{
    private const string Output = "artifacts/757/";
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static byte[] Frame(Camera camera, string label, bool grey = false)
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
            var pixels = tex.GetPixels32();
            Require(pixels.Distinct().Take(250).Count()==250, "Empty image " + label);
            Require(!pixels.Any(p => p.r>248 && p.b>248 && p.g<8), "Magenta " + label);
            if (label != "probe") File.WriteAllBytes(Output+label+".jpg",tex.EncodeToJPG(88));
            if (grey)
            {
                for (int i=0; i<pixels.Length; i++)
                {
                    var c = pixels[i];
                    byte y = (byte)((54*c.r+183*c.g+19*c.b)>>8);
                    pixels[i] = new Color32(y,y,y,255);
                }
                tex.SetPixels32(pixels);
                tex.Apply();
                File.WriteAllBytes(Output+label+"-grey.jpg",tex.EncodeToJPG(88));
            }
            return tex.GetRawTextureData();
        }
        finally
        {
            RenderTexture.active = old;
            Object.DestroyImmediate(tex);
        }
    }

    private static void CheckModel(GameObject model)
    {
        var renderer = model.GetComponentsInChildren<Renderer>().Single();
        var material = renderer.sharedMaterial;
        Require(material.shader.isSupported && !ShaderUtil.ShaderHasError(material.shader),model.name+" shader");
        foreach (var slot in new[] {"_BaseMap","_Normal","_ORM"})
        {
            var map = material.GetTexture(slot);
            Require(map && map.width==2048 && map.height==2048,model.name+" "+slot);
        }
        var mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : model.GetComponentInChildren<MeshFilter>().sharedMesh;
        Debug.Log($"PilotCheck {model.name} triangles {mesh.GetIndexCount(0)/3}, bounds {renderer.bounds}");
        Require(mesh.GetIndexCount(0)>0 && mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0), model.name+" geometry");
    }

    public static void Run()
    {
        ProjectCheck.Run();
        Directory.CreateDirectory(Output);
        var camera = Camera.main;
        var view = camera.GetComponent<GapView>();
        var target = new RenderTexture(1920,1080,24);
        camera.targetTexture = target;
        try
        {
            view.Open();
            Require(view.Map.Plan(LastGap.Cell(8,11), Earthwork.Cut),"Prepare pending work");
            var snapshot = view.Map.Save();
            view.TogglePilot();
            var pilot = view.Pilot;
            foreach (var model in pilot.Workers.Concat(pilot.Walls).Append(pilot.Tower)) CheckModel(model);
            var skins = pilot.Workers.Select(w=>w.GetComponentInChildren<SkinnedMeshRenderer>()).ToArray();
            Require(skins[0].sharedMesh == skins[1].sharedMesh && skins[0].bones.All(b=>b) &&
                skins[0].bones.Length>10 && skins[0].sharedMaterial.GetFloat("_Blue")!=skins[1].sharedMaterial.GetFloat("_Blue"),"Worker instances");
            var points = skins[0].bones.Select(b=>b.localRotation).ToArray();
            pilot.Sample(.27f);
            Require(skins[0].bones.Where((b,i)=>Quaternion.Angle(points[i],b.localRotation)>3).Count()>=6,"No gait");
            var walls = pilot.Walls.Select(w=>w.GetComponentInChildren<Renderer>().bounds).ToArray();
            for(int i=1;i<3;i++) Require(Mathf.Abs(walls[i-1].max.z-walls[i].min.z)<.001f, "Wall seam");
            pilot.Sample(0);
            // Compile the initial shader variants before collecting any evidence.
            ShaderUtil.allowAsyncCompilation = false;
            camera.Render();
            var closed = Frame(camera,"day-closed");
            pilot.ToggleGap();
            Require(!pilot.Walls[1].activeSelf && !closed.SequenceEqual(Frame(camera,"day-open")),"Gap unchanged");
            pilot.ToggleGap();
            foreach (var model in pilot.Workers.Concat(pilot.Walls).Append(pilot.Tower))
            {
                var renderer = model.GetComponentInChildren<Renderer>();
                renderer.enabled = false;
                var without = Frame(camera,"probe");
                renderer.enabled = true;
                int changed = 0;
                for (int i=0;i<closed.Length;i+=3)
                    if (Math.Abs(closed[i]-without[i])+Math.Abs(closed[i+1]-without[i+1])+Math.Abs(closed[i+2]-without[i+2])>40) changed++;
                Debug.Log($"PilotCheck {model.name} visible pixels {changed}");
                Require(changed>400, "Not visible: "+model.name);
            }
            Frame(camera,"day-closed",true);
            pilot.ToggleGap();
            Frame(camera,"day-open",true);
            var sun = Object.FindFirstObjectByType<Light>();
            sun.color = new Color(1,.58f,.33f);
            sun.intensity = .75f;
            Frame(camera,"dusk-open",true);
            pilot.ToggleGap();
            Frame(camera,"dusk-closed",true);
            sun.color = Color.white;
            sun.intensity = 2;
            var foot = skins[0].bones.Single(b=>b.name.EndsWith("LeftFoot"));
            var toe = skins[0].bones.Single(b=>b.name.EndsWith("LeftToeBase"));
            foreach (float t in new[] { 1f, 10f })
            {
                pilot.Sample(t);
                float from = foot.position.x;
                float facing = toe.position.x-from;
                pilot.Sample(t+1.066667f);
                float travel = foot.position.x-from;
                Debug.Log($"PilotCheck facing {facing:F4}, travel {travel:F4}");
                Require(facing*travel>.004f && Mathf.Abs(travel)>.24f, "Walking backwards");
            }
            var terrain = Object.FindFirstObjectByType<MeshCollider>();
            var filter = pilot.Tower.GetComponentInChildren<MeshFilter>();
            float[] clearances = { 10,10,10,10 };
            // FBX keeps Blender's Z-up rotation on the root. Measure quadrants on the map.
            var right = pilot.Tower.transform.right;
            var forward = Vector3.Cross(right,Vector3.up);
            foreach (var vertex in filter.sharedMesh.vertices)
            {
                Vector3 p = filter.transform.TransformPoint(vertex);
                if (p.y>pilot.Tower.transform.position.y+.45f) continue;
                if (!terrain.Raycast(new Ray(p+Vector3.up*6,Vector3.down),out var hit,10)) continue;
                var offset = p-pilot.Tower.transform.position;
                int quadrant = (Vector3.Dot(offset,right)<0 ? 1 : 0)+(Vector3.Dot(offset,forward)<0 ? 2 : 0);
                clearances[quadrant] = Mathf.Min(clearances[quadrant],p.y-hit.point.y);
            }
            Debug.Log("PilotCheck supports "+string.Join(", ",clearances));
            Require(clearances.All(c=>c>=-.045f && c<.008f),"Tower support gap");
            for (int i=0;i<4;i++)
            {
                pilot.Frame(camera,37+90*i);
                pilot.Sample(.267f*i);
                Frame(camera,"angle-"+i);
            }
            foreach (var px in new[]{64,40,24})
            {
                pilot.Frame(camera,37,1080*.8333333f*Mathf.Cos(40*Mathf.Deg2Rad)/(2*px));
                Frame(camera,"scale-"+px);
            }
            view.TogglePilot();
            Require(view.Map.Save().SequenceEqual(snapshot),"Pilot changed map");
            Debug.Log("PilotCheck passed: six instances, skin, gait, materials, wall joins, gap, saved state");
        }
        finally
        {
            camera.targetTexture = null;
            Object.DestroyImmediate(target);
        }
    }
}
