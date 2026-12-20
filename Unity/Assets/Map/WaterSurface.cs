using System.Collections.Generic;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.SurfaceWater;

namespace Grimbel.Map
{
    // One dynamic mesh for the whole lake and all channels. Coordinates on
    // both sides of a tile boundary come from the same integer sample edge.
    internal sealed class WaterSurface
    {
        readonly List<Vector3> vertices = new();
        readonly List<Color> colors = new();
        readonly List<int> indices = new();

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int n = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            for (int k = 0; k < 4; k++) colors.Add(Color.clear);
            indices.Add(n); indices.Add(n+1); indices.Add(n+2);
            indices.Add(n); indices.Add(n+2); indices.Add(n+3);
        }

        public void Update(Mesh mesh, SurfaceWater water)
        {
            vertices.Clear();
            indices.Clear();
            colors.Clear();
            for (int i = 0; i < Size; i++)
            {
                int level = water.Level(i);
                if (!water.Visible(i)) continue;
                int x = i % Columns, z = i / Columns;
                float y = level * .000001f;
                Vector3 a = new(x/3f,y,z/3f), b = new(x/3f,y,(z+1)/3f);
                Vector3 c = new((x+1)/3f,y,(z+1)/3f), d = new((x+1)/3f,y,z/3f);
                Quad(a,b,c,d);
                // Close a step from its high side only. Never extend the top
                // into a dry column or across the crest of a dam.
                void Edge(int other, Vector3 left, Vector3 right)
                {
                    if (water.Level(other) >= level) return;
                    var drop = Vector3.down * ((level - water.Level(other)) * .000001f);
                    Quad(left,left+drop,right+drop,right);
                }
                if (x > 0) Edge(i-1,a,b);
                if (z+1 < Rows) Edge(i+Columns,b,c);
                if (x+1 < Columns) Edge(i+1,c,d);
                if (z > 0) Edge(i-Columns,d,a);
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
        }
    }
}
