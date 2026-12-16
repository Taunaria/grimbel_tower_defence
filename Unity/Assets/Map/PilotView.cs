using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Grimbel.Map
{
    // A separate visual comparison. Sampling a clip or closing the gap here never advances a job.
    public sealed class PilotView : IDisposable
    {
        private const float Unit = 2f / 2.4f; // three modules span six cells
        private const string Path = "Pilot/";
        private readonly GameObject root = new("Modellvergleich");
        private readonly List<Material> materials = new();
        private readonly AnimationClip walk;
        private Mesh foundation;
        public GameObject[] Walls { get; } = new GameObject[3];
        public GameObject[] Workers { get; } = new GameObject[2];
        public GameObject Tower { get; }

        public PilotView()
        {
            try
            {
                walk = Resources.LoadAll<AnimationClip>(Path + "Worker").Single(c => !c.name.StartsWith("__"));
                for (int i = 0; i < Workers.Length; i++)
                {
                    Workers[i] = Place("Worker", Vector3.zero, 0, i == 1);
                    if (Workers[i].TryGetComponent<Animator>(out var animator)) animator.enabled = false;
                }
                for (int i = 0; i < Walls.Length; i++)
                    Walls[i] = Place("Wall",new Vector3(11.5f,1.48f,5.5f+2*i),90);
                Tower = Place("Watchtower",new Vector3(10.55f,1.5f,12.15f),198);
                Sample(0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private GameObject Place(string kind, Vector3 position, float angle, bool blue = false)
        {
            var model = Object.Instantiate(Resources.Load<GameObject>(Path+kind), root.transform);
            model.name = kind;
            model.transform.localScale *= Unit;
            model.transform.position = position;
            model.transform.rotation = Quaternion.Euler(0,angle,0) * model.transform.rotation;
            var material = new Material(Resources.Load<Shader>(Path+"Grimbel")) { name = kind };
            materials.Add(material);
            material.SetTexture("_BaseMap", Resources.Load<Texture2D>(Path+kind+"Color"));
            material.SetTexture("_Normal", Resources.Load<Texture2D>(Path+kind+"NormalGL"));
            material.SetTexture("_ORM", Resources.Load<Texture2D>(Path+kind+"ORM"));
            material.SetFloat("_Blue", blue ? 1 : 0);
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
                renderer.sharedMaterial = material;
            return model;
        }

        // Extend the stone footings down to the actual meshed hillside. The deck stays level.
        public void FitTower(MeshCollider terrain)
        {
            var filter = Tower.GetComponentInChildren<MeshFilter>();
            foundation = Object.Instantiate(filter.sharedMesh);
            filter.sharedMesh = foundation;
            var vertices = foundation.vertices;
            var origin = Tower.transform.position;
            float top = origin.y;
            var heights = new float[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = filter.transform.TransformPoint(vertices[i]);
                if (p.y-origin.y > .45f) continue;
                if (!terrain.Raycast(new Ray(p+Vector3.up*6,Vector3.down),out var hit,10))
                    throw new InvalidOperationException("Tower outside the map");
                heights[i] = hit.point.y;
                top = Mathf.Max(top, heights[i]);
            }
            Tower.transform.position += Vector3.up*(top-origin.y);
            for (int i = 0; i < vertices.Length; i++)
            {
                if (heights[i] == 0) continue;
                var p = filter.transform.TransformPoint(vertices[i]);
                float weight = 1-Mathf.SmoothStep(0,1,(p.y-top)/.45f);
                p.y -= weight*(top-heights[i]+.035f);
                vertices[i] = filter.transform.InverseTransformPoint(p);
            }
            foundation.vertices = vertices;
            foundation.RecalculateBounds();
            foundation.RecalculateNormals();
            foundation.RecalculateTangents();
        }

        public void ToggleGap() => Walls[1].SetActive(!Walls[1].activeSelf);

        public void Sample(float seconds)
        {
            for (int i = 0; i < Workers.Length; i++)
            {
                var model = Workers[i];
                float phase = seconds / walk.length + .42f*i;
                walk.SampleAnimation(model, Mathf.Repeat(phase,1)*walk.length);
                float distance = Mathf.Repeat(seconds*.344f*Unit/walk.length+.22f+i*1.35f, 4.8f);
                float x = 7.9f + Mathf.PingPong(distance,2.4f);
                model.transform.position = new Vector3(x,1.5f,7.08f+.84f*i);
                // Ease into each turn while staying on the same strip of road.
                float corner = Mathf.Round(distance/2.4f);
                float turn = Mathf.InverseLerp(-.065f,.065f,distance-2.4f*corner);
                float yaw = 180*(corner+Mathf.SmoothStep(0,1,turn));
                model.transform.rotation = Quaternion.Euler(0,yaw,0);
            }
        }

        public void Frame(Camera camera, float angle, float size = 5.2f)
        {
            camera.orthographicSize = Mathf.Max(size, 5f/camera.aspect);
            camera.transform.rotation = Quaternion.Euler(40,angle,0);
            camera.transform.position = new Vector3(10,2.7f,9)-camera.transform.forward*30;
        }

        public void Dispose()
        {
            root.SetActive(false);
            void Release(Object item)
            {
                if (Application.isPlaying) Object.Destroy(item);
                else Object.DestroyImmediate(item);
            }
            Release(root);
            if (foundation) Release(foundation);
            foreach (var material in materials) Release(material);
        }
    }
}
