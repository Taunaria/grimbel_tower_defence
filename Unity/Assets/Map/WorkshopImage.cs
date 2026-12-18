using UnityEngine;
using UnityEngine.UI;

namespace Grimbel.Map
{
    // Same pooled canvas, material and hit testing as the other A2 pictures.
    internal sealed class WorkshopImage : Image
    {
        internal enum Layer { Still, Portrait, Lids, Page }
        Layer layer;
        float amount;

        internal void Pose(Layer next,float value=0)
        {
            if (layer==next && amount==value) return;
            layer=next;
            amount=value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if (layer==Layer.Still) { base.OnPopulateMesh(mesh); return; }
            mesh.Clear();
            if (layer==Layer.Page) { Page(mesh); return; }
            if (layer==Layer.Portrait) Portrait(mesh);
            else
            {
                Lid(mesh,183,778,12.5f,10.5f);
                Lid(mesh,223,773,7,8);
            }
        }

        static void Strip(VertexHelper mesh)
        {
            int i=mesh.currentVertCount-4;
            mesh.AddTriangle(i,i+2,i+1);
            mesh.AddTriangle(i+1,i+2,i+3);
        }

        // Coordinates in the original 1586 x 992 illustration. The cut runs
        // below the ears and chin, above the spanner, shoulders and hands.
        static readonly Vector2[] seam={
            new(42,798), new(95,798), new(109,815), new(145,820),
            new(162,822), new(183,832), new(209,836), new(223,831),
            new(237,818), new(276,818)
        };

        // Match the top-left anchored, aspect-preserving 234 x 204 still.
        Vector3 Local(float x,float y) =>
            new Vector3(x-42,700-y)*(rectTransform.rect.width/234f);

        void Portrait(VertexHelper mesh)
        {
            // The rigid head overlaps the collar. The torso stays in place.
            float angle=amount*.033f, sin=Mathf.Sin(angle), cos=Mathf.Cos(angle);
            for (int part=0;part<2;part++)
            {
                bool head=part==1;
                void Point(float x,float y)
                {
                    float dx=x-155,dy=y-821;
                    var point=head ? Local(155+dx*cos-dy*sin,821+dy*cos+dx*sin+4*amount) : Local(x,y);
                    mesh.AddVert(point,color,new Vector2(x/mainTexture.width,1-y/mainTexture.height));
                }
                for (int i=0;i<seam.Length;i++)
                {
                    var p=seam[i];
                    Point(p.x,head ? 700 : p.y);
                    Point(p.x,head ? p.y : 904);
                    if (i>0) Strip(mesh);
                }
            }
        }

        void Lid(VertexHelper mesh,float x,float y,float rx,float ry)
        {
            Color32 leaf=new(179,193,35,255),shade=new(103,125,13,255);
            Color32 cheek=new(192,202,43,255),line=new(62,43,12,255);
            for (int band=0;band<3;band++)
            for (int i=0;i<=16;i++)
            {
                float u=i/8f-1, arch=Mathf.Sqrt(1-u*u);
                float top=y-ry*arch, bottom=y+ry*arch;
                float crease=y+ry*.35f*arch;
                float edge=Mathf.Lerp(top,crease,amount);
                float px=x+rx*u, rim=edge-2*amount*arch;
                if (band==0)
                {
                    mesh.AddVert(Local(px,Mathf.Lerp(bottom,crease,amount)),leaf,Vector2.zero);
                    mesh.AddVert(Local(px,bottom),cheek,Vector2.zero);
                }
                else
                {
                    mesh.AddVert(Local(px,band==1 ? top : rim),band==1 ? shade : line,Vector2.zero);
                    mesh.AddVert(Local(px,band==1 ? rim : edge),band==1 ? leaf : line,Vector2.zero);
                }
                if (i>0) Strip(mesh);
            }
        }

        // A paper leaf curled around the binding, with a shaded fold and gilt edge.
        void Page(VertexHelper mesh)
        {
            float angle=amount*Mathf.PI, lift=Mathf.Sin(angle);
            float alpha=Mathf.Clamp01(lift*3);
            float w=rectTransform.rect.width,h=rectTransform.rect.height;
            for (int i=0;i<=20;i++)
            {
                float t=i/20f, bend=Mathf.Sin(t*Mathf.PI);
                float x=w*(.5f+.5f*t*Mathf.Cos(angle)+.09f*lift*bend);
                float y=9*t+lift*(12*t+6*bend);
                float light=.76f+.24f*bend+.1f*lift;
                var paper=i==20 ? new Color(.69f,.37f,.09f,alpha) : new Color(light,.88f*light,.61f*light,alpha);
                mesh.AddVert(new Vector3(x,y),paper,Vector2.zero);
                mesh.AddVert(new Vector3(x+13,-h+y),paper,Vector2.zero);
                if (i>0) Strip(mesh);
            }
        }
    }
}
