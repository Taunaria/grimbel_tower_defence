using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Grimbel.Map;
using System.Linq;

public static class FortificationCheck
{
    public static void CheckGallery()
    {
        Directory.CreateDirectory("artifacts/1107/gallery");
        EditorSceneManager.OpenScene("Assets/FortificationPreview/FortificationGallery.unity");
        var camera = Camera.main;
        var gallery = camera.GetComponent<FortificationGallery>();
        gallery.Open();
        var board = camera.GetComponent<GapView>();
        var before = JsonUtility.ToJson(board.Mission.Game.Capture());
        var crew = gallery.kit.transform.Find("PreviewCrew").GetComponentsInChildren<Renderer>(true);
        foreach (var skin in crew.OfType<SkinnedMeshRenderer>()) skin.forceMatrixRecalculationPerRender = true;
        var hiddenViews = new System.Collections.Generic.List<string>();
        ShaderUtil.allowAsyncCompilation = false;
        foreach (int height in new[] { 720, 1080 })
        {
            var target = new RenderTexture(height * 16 / 9, height, 24);
            camera.targetTexture = target;
            try
            {
                camera.Render();
                camera.Render();
                for (int q = 0; q < 4; q++)
                {
                    foreach (bool show in new[] { false, true })
                    {
                        gallery.Show(show, q);
                        Canvas.ForceUpdateCanvases();
                        camera.Render();
                        RenderTexture.active = target;
                        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                        image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                        image.Apply();
                        var pixels = image.GetPixels32();
                        if (pixels.Distinct().Take(500).Count() < 500 ||
                            pixels.Any(p => p.r > 248 && p.g < 8 && p.b > 248))
                            throw new InvalidOperationException("Gallery image empty or pink");
                        File.WriteAllBytes($"artifacts/1107/gallery/{height}-{q}-{(show ? "after" : "before")}.jpg", image.EncodeToJPG(90));
                        if (show)
                        {
                            foreach (var renderer in crew) renderer.enabled = false;
                            camera.Render();
                            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                            image.Apply();
                            var without = image.GetPixels32();
                            int changed = 0;
                            for (int i = 0; i < pixels.Length; i++)
                                if (Math.Abs(pixels[i].r - without[i].r) + Math.Abs(pixels[i].g - without[i].g) +
                                    Math.Abs(pixels[i].b - without[i].b) > 40) changed++;
                            foreach (var renderer in crew) renderer.enabled = true;
                            Debug.Log($"B3 crew visible {height} {q} pixels {changed}");
                            if (changed < 10) hiddenViews.Add($"{height}/{q}");
                            gallery.SetRoof(true);
                            camera.Render();
                            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                            image.Apply();
                            File.WriteAllBytes($"artifacts/1107/gallery/{height}-{q}-roof.jpg", image.EncodeToJPG(90));
                            gallery.SetRoof(false);
                        }
                        UnityEngine.Object.DestroyImmediate(image);
                    }
                }
                if (height == 1080)
                {
                    gallery.SetFocus(true);
                    gallery.SetRoof(true);
                    for (int q = 0; q < 4; q++)
                    {
                        gallery.Show(true, q);
                        camera.Render();
                        RenderTexture.active = target;
                        var detail = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                        detail.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                        detail.Apply();
                        File.WriteAllBytes($"artifacts/1107/gallery/1080-{q}-detail.jpg", detail.EncodeToJPG(90));
                        UnityEngine.Object.DestroyImmediate(detail);
                    }
                    gallery.SetRoof(false);
                    gallery.SetFocus(false);
                }
                // Synchronous editor render and readback are a relative
                // diagnostic, not player CPU or GPU frame times.
                var pixel = new Texture2D(1, 1, TextureFormat.RGB24, false);
                try
                {
                    foreach (bool show in new[] { false, true, true, false })
                    {
                        gallery.Show(show, 0);
                        var samples = new double[30];
                        for (int i = -4; i < samples.Length; i++)
                        {
                            double start = Time.realtimeSinceStartupAsDouble;
                            camera.Render();
                            RenderTexture.active = target;
                            pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                            if (i >= 0) samples[i] = (Time.realtimeSinceStartupAsDouble - start) * 1000;
                        }
                        Debug.Log($"B3 editor samples {height} {show} " +
                            string.Join(",", samples.Select(v => v.ToString("F3", System.Globalization.CultureInfo.InvariantCulture))));
                        Array.Sort(samples);
                        Debug.Log($"B3 editor ms {height} {show} median={(samples[14] + samples[15]) * .5:F3} p95={samples[28]:F3}");
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(pixel); }
            }
            finally
            {
                RenderTexture.active = null;
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
        if (before != JsonUtility.ToJson(board.Mission.Game.Capture()))
            throw new InvalidOperationException("Gallery changed mission state");
        if (hiddenViews.Count != 0)
            throw new InvalidOperationException("Crew obscured in views " + string.Join(", ", hiddenViews));
        Debug.Log("Fortification gallery passed, state unchanged");
    }

    public static void Regression()
    {
        GapCheck.Run();
        KitCheck.Run();
        MissionCheck.Run();
        Debug.Log("Fortification regression passed");
    }

    public static void Run()
    {
        string[] names = { "Straight", "Repaired", "Post", "Corner", "Gate", "Tower" };
        foreach (var name in names)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Fortification/" + name + ".prefab");
            if (!prefab) throw new InvalidOperationException("Missing prefab " + name);
            var renderers = prefab.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) throw new InvalidOperationException("Missing renderer " + name);
            foreach (var renderer in renderers)
            {
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                if (!mesh || mesh.vertexCount == 0 || !renderer.sharedMaterial)
                    throw new InvalidOperationException("Missing mesh or material " + name);
            }
            var groups = prefab.GetComponentsInChildren<LODGroup>();
            if (groups.Length == 0 || groups.Any(g => g.GetLODs().Length != 3))
                throw new InvalidOperationException("Missing detail levels " + name);
            int[] limit = name == "Tower" ? new[] { 7000, 3500, 1200 } :
                name == "Gate" ? new[] { 4000, 1800, 600 } : new[] { 1600, 700, 240 };
            for (int level = 0; level < 3; level++)
            {
                int triangles = groups.Sum(g => g.GetLODs()[level].renderers.Sum(r =>
                    (int)r.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3));
                Debug.Log($"B3 {name} LOD{level} triangles {triangles}");
                if (triangles > limit[level]) throw new InvalidOperationException("Triangle budget " + name);
            }
        }
        var gate = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Fortification/Gate.prefab");
        if (!gate.transform.Find("B3GateLeft") || !gate.transform.Find("B3GateRight"))
            throw new InvalidOperationException("Gate leaves are not separate");
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(gate);
        try
        {
            var a = instance.transform.Find("B3GateLeft").GetComponentInChildren<Renderer>().bounds;
            var b = instance.transform.Find("B3GateRight").GetComponentInChildren<Renderer>().bounds;
            Debug.Log($"Gate bounds A {a.min.x:F5} {a.max.x:F5} B {b.min.x:F5} {b.max.x:F5}");
            if (Mathf.Abs(a.center.x) > .6f || Mathf.Abs(b.center.x) > .6f ||
                Mathf.Abs(a.min.x - b.max.x) > .002f)
                throw new InvalidOperationException("Gate leaves do not meet at the centre");
        }
        finally { UnityEngine.Object.DestroyImmediate(instance); }
        Debug.Log("FortificationCheck passed");
    }

    public static void RenderPreview()
    {
        Run();
        ProjectCheck.Run();
        var camera = Camera.main;
        var view = camera.GetComponent<GapView>();
        view.Open();
        view.TogglePilot();
        var pilot = view.Pilot;
        foreach (var wall in pilot.Walls) wall.SetActive(false);
        pilot.Tower.SetActive(false);
        var root = new GameObject("B3 comparison");
        GameObject Place(string name, Vector3 position, float angle)
        {
            var source = Resources.Load<GameObject>("Fortification/" + name);
            if (!source) throw new InvalidOperationException("Missing resource " + name);
            var item = UnityEngine.Object.Instantiate(source, root.transform);
            item.transform.SetPositionAndRotation(position, Quaternion.Euler(0, angle, 0));
            return item;
        }
        for (int i = 0; i < 3; i++)
            Place("Straight", new Vector3(11.5f, 1.48f, 5.5f + i), 90);
        for (int i = 0; i < 4; i++)
            Place("Post", new Vector3(11.5f, 1.48f, 5f + i), 0);
        var corner = Place("Corner", new Vector3(11.5f, 1.48f, 8), 0);
        var gatePreview = Place("Gate", new Vector3(12.93f, 1.48f, 8), 0);
        foreach (var renderer in corner.GetComponentsInChildren<Renderer>())
        {
            Debug.Log($"Corner part {renderer.name} bounds {renderer.bounds}");
            if (renderer.bounds.size.y < .8f)
                throw new InvalidOperationException("Corner part is flattened");
        }
        foreach (var renderer in gatePreview.GetComponentsInChildren<Renderer>())
            Debug.Log($"Gate part {renderer.name} bounds {renderer.bounds}");
        var tower = Place("Tower", new Vector3(10.55f, 1.5f, 12.15f), 198);
        FitTower(tower, UnityEngine.Object.FindFirstObjectByType<MeshCollider>());
        foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            if (renderer.transform.parent && renderer.transform.parent.name.Contains("Tower"))
                Debug.Log($"Preview {renderer.name} bounds {renderer.bounds}");
        Directory.CreateDirectory("artifacts/1107");
        var target = new RenderTexture(1920, 1080, 24);
        camera.targetTexture = target;
        ShaderUtil.allowAsyncCompilation = false;
        camera.Render();
        camera.Render();
        for (int angle = 0; angle < 360; angle += 90)
        {
            pilot.Frame(camera, angle, 6);
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            File.WriteAllBytes("artifacts/1107/preview-" + angle + ".png", image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            RenderTexture.active = previous;
        }
        foreach (int level in new[] { 0, 1, 2 })
        {
            foreach (var group in root.GetComponentsInChildren<LODGroup>()) group.ForceLOD(level);
            pilot.Frame(camera, 37, 5);
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            File.WriteAllBytes("artifacts/1107/detail-" + level + ".png", image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            RenderTexture.active = previous;
        }
        CheckSlope(camera, target, root);
        camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(target);
        UnityEngine.Object.DestroyImmediate(root);
        Debug.Log("FortificationCheck rendered four preview views");
    }

    private static void CheckSlope(Camera camera, RenderTexture target, GameObject existing)
    {
        existing.SetActive(false);
        var terrain = UnityEngine.Object.FindFirstObjectByType<MeshCollider>();
        var center = new Vector3(5.5f, 1.5f, 9.5f);
        for (int q = 0; q < 4; q++)
        {
            var stage = new GameObject("B3 slope");
            var copies = new System.Collections.Generic.List<Mesh>();
            try
            {
                var rotation = Quaternion.Euler(0, 90 * q, 0);
                void Place(string name, float offset)
                {
                    var source = Resources.Load<GameObject>("Fortification/" + name);
                    var item = UnityEngine.Object.Instantiate(source, stage.transform);
                    item.transform.SetPositionAndRotation(center + rotation * new Vector3(offset, 0, 0), rotation);
                    copies.AddRange(FortificationTerrain.Fit(item, terrain, center.y));
                    foreach (var filter in item.GetComponentsInChildren<MeshFilter>(true))
                    {
                        float clearance = 10;
                        foreach (var vertex in filter.sharedMesh.vertices)
                        {
                            var p = filter.transform.TransformPoint(vertex);
                            if (!terrain.Raycast(new Ray(p + Vector3.up * 10, Vector3.down), out var hit, 20))
                                throw new InvalidOperationException("Slope sample outside terrain");
                            clearance = Mathf.Min(clearance, p.y - hit.point.y);
                        }
                        float maximum = filter.name == "B3Repair" ? 1f : .05f;
                        if (clearance < -.05f || clearance > maximum)
                            throw new InvalidOperationException("Slope support gap " + name + " " + clearance);
                    }
                }
                for (int i = 0; i < 3; i++) Place(i == 1 ? "Repaired" : "Straight", i - 1);
                for (int i = 0; i < 4; i++) Place("Post", i - 1.5f);
                if (!terrain.Raycast(new Ray(center + rotation * Vector3.left * 1.5f + Vector3.up * 10, Vector3.down), out var left, 20) ||
                    !terrain.Raycast(new Ray(center + rotation * Vector3.right * 1.5f + Vector3.up * 10, Vector3.down), out var right, 20) ||
                    Mathf.Abs(left.point.y - right.point.y) < .2f)
                    throw new InvalidOperationException("Slope comparison is too flat");
                camera.transform.rotation = Quaternion.Euler(40, 37 + q * 90, 0);
                camera.transform.position = center + Vector3.up - camera.transform.forward * 30;
                camera.orthographicSize = 4;
                camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                if (q == 0)
                {
                    var withRepair = image.GetPixels32();
                    var repair = stage.GetComponentsInChildren<Renderer>(true).Single(r => r.name == "B3Repair");
                    repair.enabled = false;
                    camera.Render();
                    image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    image.Apply();
                    var withoutRepair = image.GetPixels32();
                    int changed = 0;
                    for (int i = 0; i < withRepair.Length; i++)
                        if (Math.Abs(withRepair[i].r - withoutRepair[i].r) +
                            Math.Abs(withRepair[i].g - withoutRepair[i].g) +
                            Math.Abs(withRepair[i].b - withoutRepair[i].b) > 40) changed++;
                    Debug.Log("B3 repair visible pixels " + changed);
                    if (changed < 10) throw new InvalidOperationException("Repair board is not visible");
                    repair.enabled = true;
                    camera.Render();
                    image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    image.Apply();
                }
                File.WriteAllBytes("artifacts/1107/slope-" + q + ".png", image.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(image);
                Debug.Log($"B3 slope {q} endpoint rise {Mathf.Abs(left.point.y - right.point.y):F4}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(stage);
                foreach (var mesh in copies) UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
        existing.SetActive(true);
        Debug.Log("Fortification slope passed");
    }

    // The existing pilot comparison adjusts a copied mesh against the actual
    // terrain collider. Preserve the same approach in this isolated preview.
    private static void FitTower(GameObject tower, MeshCollider terrain)
    {
        var filters = new[] {
            tower.transform.Find("B3TowerBody0").GetComponentInChildren<MeshFilter>(),
            tower.transform.Find("B3TowerBody1").GetComponentInChildren<MeshFilter>(),
            tower.transform.Find("B3TowerBody2").GetComponentInChildren<MeshFilter>()
        };
        var meshes = filters.Select(f => UnityEngine.Object.Instantiate(f.sharedMesh)).ToArray();
        var vertices = meshes.Select(m => m.vertices).ToArray();
        var heights = vertices.Select(v => new float[v.Length]).ToArray();
        var origin = tower.transform.position;
        float top = origin.y;
        for (int level = 0; level < filters.Length; level++)
        {
            filters[level].sharedMesh = meshes[level];
            for (int i = 0; i < vertices[level].Length; i++)
            {
                var p = filters[level].transform.TransformPoint(vertices[level][i]);
                if (p.y - origin.y > .45f) continue;
                if (!terrain.Raycast(new Ray(p + Vector3.up * 6, Vector3.down), out var hit, 10))
                    throw new InvalidOperationException("Tower outside terrain");
                heights[level][i] = hit.point.y;
                top = Mathf.Max(top, heights[level][i]);
            }
        }
        tower.transform.position += Vector3.up * (top - origin.y);
        for (int level = 0; level < filters.Length; level++)
        {
            var filter = filters[level];
            for (int i = 0; i < vertices[level].Length; i++)
            {
                if (heights[level][i] == 0) continue;
                var p = filter.transform.TransformPoint(vertices[level][i]);
                float weight = 1 - Mathf.SmoothStep(0, 1, (p.y - top) / .45f);
                p.y -= weight * (top - heights[level][i] + .035f);
                p.y = Mathf.Max(p.y, heights[level][i] - .04f);
                vertices[level][i] = filter.transform.InverseTransformPoint(p);
            }
            meshes[level].vertices = vertices[level];
            meshes[level].RecalculateBounds();
            meshes[level].RecalculateNormals();
            meshes[level].RecalculateTangents();
            float[] clearance = { 10, 10, 10, 10 };
            var right = tower.transform.right;
            var forward = Vector3.Cross(right, Vector3.up);
            foreach (var vertex in vertices[level])
            {
                var p = filter.transform.TransformPoint(vertex);
                if (p.y > tower.transform.position.y + .45f) continue;
                if (!terrain.Raycast(new Ray(p + Vector3.up * 6, Vector3.down), out var hit, 10)) continue;
                var offset = p - tower.transform.position;
                int quadrant = (Vector3.Dot(offset, right) < 0 ? 1 : 0) +
                               (Vector3.Dot(offset, forward) < 0 ? 2 : 0);
                clearance[quadrant] = Mathf.Min(clearance[quadrant], p.y - hit.point.y);
            }
            Debug.Log("B3 tower support LOD" + level + " " + string.Join(", ", clearance));
            foreach (float value in clearance)
                if (value < -.045f || value >= .008f)
                    throw new InvalidOperationException("Tower support gap");
        }
    }
}
