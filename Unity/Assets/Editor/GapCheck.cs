using System;
using System.IO;
using System.Linq;
using Grimbel.Map;
using Grimbel.Simulation;
using UnityEditor;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

public static class GapCheck
{
    private static void Require(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }

    private static byte[] Frame(Camera camera, string name)
    {
        var rt = camera.targetTexture;
        var previous = RenderTexture.active;
        var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        try
        {
            camera.Render();
            RenderTexture.active = rt;
            image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            image.Apply();
            var pixels = image.GetPixels32();
            byte[] png = image.EncodeToPNG();
            File.WriteAllBytes("artifacts/755/" + name + ".png",png);
            Require(pixels.Distinct().Take(100).Count() == 100, "Empty frame");
            return png;
        }
        finally
        {
            RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(image);
        }
    }

    public static void Run()
    {
        ProjectCheck.Run();
        Require(!ShaderUtil.ShaderHasError(Shader.Find("Grimbel/Highland")), "Highland shader");
        Directory.CreateDirectory("artifacts/755");
        var camera = Camera.main;
        var view = camera.GetComponent<GapView>();
        var target = new RenderTexture(1120,760,24);
        camera.targetTexture = target;
        bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
        try
        {
            // Warm the render passes before reading pixels, as in MissionCheck.
            ShaderUtil.allowAsyncCompilation = false;
            view.Open();
            camera.Render();
            var map = view.Map;
            var before = Frame(camera,"before");
            int slope = Cell(8,11);
            Require(map.Plan(slope, Earthwork.Cut), "Slope");
            view.UpdateOverlay();
            Require(map.Height(slope) == 14 && map.TravelCost(slope,slope+1) < 0, "Preview changed slope");
            view.ShowGrid(true);
            foreach (int angle in new[] { -23, 0, 60, 145 })
            {
                view.SetAngle(angle);
                var center = new Vector3(8.5f,map.Height(slope)*.25f,11.5f);
                var ray = camera.ViewportPointToRay(camera.WorldToViewportPoint(center));
                int hit = view.Pick(ray);
                Require(hit == slope, $"Expected {slope} at {angle}, got {hit}");
                Debug.Log($"GapCheck pick {angle}: {slope}");
            }
            view.SetAngle(-23);
            Frame(camera,"plan");
            view.ShowGrid(false);
            for (int z = 4; z <= 9; z++) Require(map.Plan(Cell(9,z),Earthwork.Trench),"Trench");
            Require(map.Plan(Cell(8,9),Earthwork.Fill), "Fill");
            Require(map.Plan(Cell(7,9),Earthwork.Fill), "Unfinished");
            for (int n = 0; n < 8; n++) view.FinishSection();
            Require(map.TravelCost(slope,slope+1) > 0, "Cut did not open transition");
            Require(map.Revision == 8 && map.Remaining == 1 && map.IsTrench(Cell(9,7)), "Work queue");
            var after = Frame(camera,"after");
            Require(!before.SequenceEqual(after), "No terrain change");
            string path = "artifacts/755/check.map";
            File.WriteAllBytes(path,map.Save());
            view.Display(LastGap.Load(File.ReadAllBytes(path)));
            Require(map.Save().SequenceEqual(view.Map.Save()), "Map mismatch");
            for (int i = 0; i < Count; i++)
            {
                Require(view.Map.Height(i) == map.Height(i), "Height " + i);
                foreach (int offset in new[] { -1, 1, -Width, Width })
                    Require(view.Map.TravelCost(i,i+offset) == map.TravelCost(i,i+offset), "Edge " + i);
            }
            Require(after.SequenceEqual(Frame(camera,"reloaded")), "Reload frame differs");
            Debug.Log("GapCheck passed: 352 heights, 1408 directed costs, 4 rotations, identical reload frame");
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncCompilation;
            camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
