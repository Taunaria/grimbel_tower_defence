using System.Collections.Generic;
using Grimbel.Simulation;
using UnityEngine;
using VoxelNexus.Unity;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // Odd resolution keeps a sample at every cell centre. The mesher interpolates
    // between adjacent columns. Samples outside the island close its sides.
    internal sealed class GapSurface : IResolvedField
    {
        private const int Samples = 3;
        private readonly LastGap map;
        private readonly bool voxelWalls;
        private readonly float[,] columns = new float[Width * Samples, Depth * Samples];

        public GapSurface(LastGap map, bool voxelWalls = true)
        {
            this.map = map;
            this.voxelWalls = voxelWalls;
            // Interpolate across cell centres, retaining sharp trench cuts. Calculate
            // once per column rather than once for every density/normal query.
            for (int z = 0; z < Depth * Samples; z++)
            for (int x = 0; x < Width * Samples; x++)
            {
                int i = Cell(x / Samples,z / Samples);
                int dx = x % Samples - 1, dz = z % Samples - 1;
                float Neighbor(int a, int b)
                {
                    int n = Cell(x / Samples + a, z / Samples + b);
                    return n < 0 || map.IsTrench(n) != map.IsTrench(i) ? map.Height(i) : map.Height(n);
                }
                columns[x,z] = (4*map.Height(i) + 2*Neighbor(dx,0) + 2*Neighbor(0,dz) + Neighbor(dx,dz))/9f;
            }
        }

        public FieldSample Sample(Vector3Int p)
        {
            if (p.x < 0 || p.z < 0 || p.y < 0) return new FieldSample(-1);
            int i = Cell(p.x / Samples, p.z / Samples);
            if (i < 0) return new FieldSample(-1);
            if (voxelWalls && Wall(i) && p.y >= 6 && p.y <= (p.z % 3 == 1 ? 10 : 9))
                return new FieldSample(1, 0, "wall", true);
            return new FieldSample(columns[p.x,p.z] - p.y - .5f);
        }

        public Mesh Build()
        {
            var part = new HybridMesher(this).BuildRegion(-Vector3Int.one,
                new Vector3Int(Width * Samples + 1, 22, Depth * Samples + 1))[0];
            for (int i = 0; i < part.Vertices.Count; i++)
            {
                var p = part.Vertices[i];
                part.Colors[i] = part.Sources[i/3] == "wall" ? Color.red : Color.black;
                part.Vertices[i] = new Vector3((p.x + .5f) / Samples, (p.y + .5f) / 4, (p.z + .5f) / Samples);
                var n = part.Normals[i];
                part.Normals[i] = new Vector3(n.x * Samples, n.y * 4, n.z * Samples).normalized;
            }
            return part.ToMesh("Die letzte Lücke · " + map.Revision);
        }

        // Combine the small decorative meshes in one draw. No colliders or gameplay.
        public Mesh Landscape(bool mission, bool dynamicGround=false, bool flooded=false)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            var wind = new List<Vector2>();
            Vector2 sway = default;
            var random = new System.Random(755);
            float Roll() => (float)random.NextDouble();
            void Face(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                colors.Add(color); colors.Add(color); colors.Add(color);
                wind.Add(sway); wind.Add(sway); wind.Add(sway);
                triangles.Add(i); triangles.Add(i+1); triangles.Add(i+2);
            }

            void Crown(Vector3 root, float radius, float height, Color tint)
            {
                const int sides = 9;
                var top = root + Vector3.up * height;
                Vector3 Point(int k)
                {
                    float angle = k * 2 * Mathf.PI / sides;
                    return root + radius * new Vector3(Mathf.Cos(angle), .15f * (k % sides % 2), Mathf.Sin(angle));
                }
                for (int k = 0; k < sides; k++)
                    Face(Point(k), top, Point(k+1), tint * (.82f + .3f * Roll()));
            }

            // In the earthworks view reserve two triangles per cell at the start
            // of the mesh. Keep their upward normals even while a slot is dry.
            void Water(int i)
            {
                float margin = Pond(i) ? .16f : 0;
                float span = 1 + 2 * margin;
                Vector3 a = new(i%Width-margin, PondLevelCm*.01f, i/Width-margin);
                Vector3 b = a + Vector3.forward * span;
                Vector3 c = b + Vector3.right * span, d = a + Vector3.right * span;
                Color water = new(.04f, .52f, .64f, 0);
                Face(a,b,c,water);
                Face(a,c,d,water);
            }
            if (dynamicGround && map.Water == null)
                for (int i = 0; i < Count; i++) Water(i);

            for (int i = 0; i < Count; i++)
            {
                int x = i % Width, z = i / Width;
                if (flooded && i == Gap)
                {
                    Vector3 a = new(x, 1.49f, z), b = a + Vector3.forward;
                    Vector3 c = b + Vector3.right, d = a + Vector3.right;
                    Color crossing = new(.04f, .52f, .64f, .05f);
                    Face(a,b,c,crossing);
                    Face(a,c,d,crossing);
                    continue;
                }
                if (map.HasPondWater(i))
                {
                    if (!dynamicGround) Water(i);
                    continue;
                }
#if GTD_V5 || GTD_G7
                if (dynamicGround && GroundSession.Editable(i)) continue;
#endif
                if (Road(i) || Wall(i) || Site(i) != Plot.None) continue;
                // Keep the workshop door and the two starting workers in view.
                if (mission && x >= 18 && z >= 9 && z <= 12) continue;
                var root = new Vector3(x+.5f, map.Height(i)*.25f-.06f, z+.5f);
                bool edge = x <= 1 || x >= Width-2 || z <= 1 || z >= Depth-2;
                // Stable decoration even when a trench removes a neighbouring tree.
                random = new System.Random(755 + 7919 * i);
                float size = .65f + Roll() * .52f;
                bool tree = edge && Roll() < .46f && (z < 5 || z > 9);
                if (map.IsTrench(i)) continue;
                if (tree)
                {
                    Crown(root, .17f, size, new Color(.28f,.105f,.04f));
                    for (int j = 0; j < 3; j++)
                    {
                        // Only the three needle layers move. Keep the trunk and roots anchored.
                        sway = new Vector2(size*(.018f+j*.018f), x*.72f+z*.43f);
                        Crown(root + Vector3.up * size * (.22f + j*.39f), size * (.58f-j*.1f),
                            size, Color.Lerp(new Color(.014f,.12f,.09f), new Color(.12f,.44f,.13f), j*.42f));
                    }
                    sway = default;
                }
                else if (!mission && Roll() < (edge ? .58f : .23f))
                {
                    // Avoid exposed roots on slopes and newly cut edges.
                    if (Mathf.Abs(columns[x*Samples,z*Samples+1]-map.Height(i))>.1f ||
                        Mathf.Abs(columns[x*Samples+2,z*Samples+1]-map.Height(i))>.1f ||
                        Mathf.Abs(columns[x*Samples+1,z*Samples]-map.Height(i))>.1f ||
                        Mathf.Abs(columns[x*Samples+1,z*Samples+2]-map.Height(i))>.1f) continue;
                    for (int j = 0; j < 3; j++)
                        Crown(root + new Vector3((j-1)*.105f,0,(Roll()-.5f)*.16f), .075f,
                            .17f+Roll()*.13f, j == 0 ? new Color(1,.51f,.035f) : new Color(.14f,.37f,.018f));
                }
            }
            var mesh = new Mesh { name = "Ufer und Tannen" };
            if (dynamicGround) mesh.MarkDynamic();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0,wind);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            if (dynamicGround && map.Water == null)
            {
                for (int i = 0; i < Count; i++)
                    if (!map.HasPondWater(i))
                        for (int k = 0; k < 6; k++) triangles[6*i+k] = 6*i;
                mesh.SetTriangles(triangles, 0, false);
            }
            return mesh;
        }
    }
}
