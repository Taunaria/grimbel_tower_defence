using System;
using UnityEngine;

namespace Grimbel.Map
{
    // Visual mesh copies only. The terrain collider and pathing stay unchanged.
    public static class FortificationTerrain
    {
        public static Mesh[] Fit(GameObject module, MeshCollider terrain, float baseline)
        {
            if (!terrain) throw new ArgumentNullException(nameof(terrain));
            var copies = new System.Collections.Generic.List<Mesh>();
            var originals = new System.Collections.Generic.List<(MeshFilter filter, Mesh mesh)>();
            try
            {
            foreach (var filter in module.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh || !filter.sharedMesh.isReadable)
                    throw new InvalidOperationException("Fortification mesh is not readable: " + filter.name);
                originals.Add((filter, filter.sharedMesh));
                var mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
                copies.Add(mesh);
                filter.sharedMesh = mesh;
                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var point = filter.transform.TransformPoint(vertices[i]);
                    if (!terrain.Raycast(new Ray(point + Vector3.up * 10, Vector3.down), out var hit, 20))
                        throw new InvalidOperationException("Fortification lies outside the terrain");
                    point.y += hit.point.y - baseline - .035f;
                    vertices[i] = filter.transform.InverseTransformPoint(point);
                }
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
            }
            return copies.ToArray();
            }
            catch
            {
                foreach (var original in originals) original.filter.sharedMesh = original.mesh;
                foreach (var mesh in copies)
                    if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
                    else UnityEngine.Object.DestroyImmediate(mesh);
                throw;
            }
        }
    }
}
