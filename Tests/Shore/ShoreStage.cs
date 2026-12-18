using System.Collections.Generic;
using UnityEngine;

namespace ShoreProbe
{
    // One shared mesh per shape and colour. The actual Highland shader supplies
    // the village water, ripple clock and load-bearing ice from #911.
    sealed class ShoreStage
    {
        readonly Dictionary<(string,Color),Mesh> shapes = new();
        readonly Material paint = new(Shader.Find("Grimbel/Highland"));
        readonly Texture2D cells = new(1,1,TextureFormat.RGBA32,false,true);
        readonly Transform river, sheet;
        public readonly Transform Root;
        public const float Bank = 4, Deck = .48f;
        public static float Ground(float x) => Mathf.Clamp((Mathf.Abs(x)-Bank)*.24f,-.6f,.48f);

        public Transform Part(Transform parent, string name, Color color, Vector3 position,
                              Vector3 size, string shape="Sphere")
        {
            if (!shapes.TryGetValue((shape,color),out var mesh))
            {
                mesh=Object.Instantiate(Resources.GetBuiltinResource<Mesh>(shape+".fbx"));
                // The built-in meshes do not all use the same diameter.
                // Keep child offsets and contact radii relative to unit bounds.
                var extent=mesh.bounds.size;
                var vertices=mesh.vertices;
                var scale=new Vector3(1/extent.x,1/extent.y,1/extent.z);
                for (int i=0;i<vertices.Length;i++)
                    vertices[i]=Vector3.Scale(vertices[i],scale);
                mesh.vertices=vertices;
                mesh.RecalculateBounds();
                var colors=new Color[mesh.vertexCount];
                System.Array.Fill(colors,color);
                mesh.colors=colors;
                // Highland interprets UV0 as foliage bend and phase, even on cubes.
                mesh.uv=new Vector2[mesh.vertexCount];
                shapes.Add((shape,color),mesh);
            }
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh=mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial=paint;
            var t=go.transform;
            t.SetParent(parent,false);
            t.localPosition=position;
            t.localScale=size;
            return t;
        }

        public ShoreStage(Transform root)
        {
            Root=root;
            paint.SetFloat("_Scenery",1);
            paint.SetFloat("_Pilot",1);
            cells.SetPixel(0,0,new Color(0,.25f,0));
            cells.Apply();
            paint.SetTexture("_Cells",cells);
            Transform Box(string name,Color c,Vector3 p,Vector3 size) => Part(root,name,c,p,size,"Cube");
            river=Box("Fluss",Color.clear,new(0,-.05f,0),new(8,.1f,36));
            sheet=Box("Eis",new Color(0,0,0,.05f),river.position,river.localScale);
            var wood=new Color(.37f,.14f,.044f);
            var grass=new Color(.23f,.46f,.085f);
            var sand=new Color(.72f,.49f,.23f);
            var stone=new Color(.31f,.33f,.29f);
            var rng=new System.Random(948);
            float Roll() => (float)rng.NextDouble();
            foreach (int side in new[]{-1,1})
            {
                Box("Wiese",grass,new(side*14,-.032f,0),new(16,1,36));
                // The sloped top face follows the same equation as the feet.
                float angle=side*Mathf.Atan(.24f);
                var rotation=Quaternion.Euler(0,0,angle*Mathf.Rad2Deg);
                var slope=Box("Sand",sand,new Vector3(side*5,.24f,0)-rotation*Vector3.up*.25f,
                    new(2/Mathf.Cos(angle),.5f,36));
                slope.localRotation=rotation;
                Box("Treidelpfad",sand,new(side*10,.47f,-1),new(8,.02f,4.6f));
                Box("Brückenweg",sand,new(side*10,.47f,4),new(8,.02f,2));
                for (int n=0;n<62;n++)
                {
                    float z=Roll()*30-15;
                    if (z>-5.25f && z<1.6f || z>2.65f && z<5.35f) continue;
                    float x=side*(4.15f+Roll()*1.8f);
                    var p=new Vector3(x,Ground(x),z);
                    Part(root,"Kiesel",stone*Mathf.Lerp(.6f,1.3f,Roll()),p, new(.57f,.37f,.46f));
                    for (int j=-1;j<=1;j++)
                        Part(root,"Schilf",grass*.68f,p+new Vector3(j*.11f,.24f,.2f),
                            new(.13f,.61f+Roll()*.48f,.1f)).localRotation=Quaternion.Euler(0,0,-18*j);
                }
                for (int n=0;n<30;n++)
                {
                    var p=new Vector3(side*(7+Roll()*11),.48f,Roll()*26-13);
                    if (p.z>-5.5f && p.z<6) continue;
                    Part(root,"Busch",grass*Mathf.Lerp(.54f,1.2f,Roll()),p,new(2,1.4f,1.9f));
                    Part(root,"Krone",grass*.82f,p+Vector3.up*.62f,new(1.42f,1.16f,1.45f));
                }
                for (int k=-5;k<=5;k+=2)
                    Box("Pfosten",wood*.62f,new(k,.26f,4+side*.97f),new(.17f,1.53f,.17f));
                Box("Geländer",wood,new(0,.93f,4+side*.97f),new(10.3f,.11f,.12f));
            }
            for (int i=0;i<30;i++)
                Box("Bohle",wood*(.9f+.25f*Roll()),new((i-14.5f)*.4f,Deck-.08f,4),new(.39f,.16f,2));
        }

        public void Surface(float time,bool ice)
        {
            paint.SetFloat("_VillageTime",time);
            paint.SetFloat("_Frozen",ice ? 1 : 0);
            river.gameObject.SetActive(!ice);
            sheet.gameObject.SetActive(ice);
        }

        public void Dispose()
        {
            foreach (var mesh in shapes.Values) Object.DestroyImmediate(mesh);
            Object.DestroyImmediate(cells);
            Object.DestroyImmediate(paint);
        }
    }
}
