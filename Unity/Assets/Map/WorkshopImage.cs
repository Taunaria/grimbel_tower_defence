using UnityEngine;
using UnityEngine.UI;

namespace Grimbel.Map
{
    // Same pooled canvas, material and hit testing as the other A2 pictures.
    internal sealed class WorkshopImage : Image
    {
        internal enum Layer { Still, Portrait, Lids, Page, Scene, Glow, Crest, Die }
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
            if (layer==Layer.Die) { Die(mesh); return; }
            if (layer==Layer.Scene) { Scene(mesh); return; }
            if (layer==Layer.Crest) { Crest(mesh); return; }
            if (layer==Layer.Glow) { Glow(mesh); return; }
            if (layer==Layer.Page) { Page(mesh); return; }
            if (layer==Layer.Portrait) Portrait(mesh);
            else
            {
                Lid(mesh,183,778,12.5f,10.5f);
                Lid(mesh,223,773,7,8);
            }
        }

        string scene;
        float reaction;

        internal void AnimateScene(string name,float seconds,float pulse)
        {
            scene=name;
            reaction=pulse;
            Pose(Layer.Scene,seconds);
        }

        // A2 team badge, drawn separately from the roster so no player names
        // or team markings need to be taken from the example illustration.
        static readonly Vector2[] shield={
            new(0,.5f),new(.47f,.36f),new(.41f,-.13f),new(.28f,-.33f),
            new(0,-.5f),new(-.28f,-.33f),new(-.41f,-.13f),new(-.47f,.36f)
        };

        void Crest(VertexHelper mesh)
        {
            var size=rectTransform.rect.size;
            var center=new Vector2(size.x,-size.y)*.5f;
            void Shape(float scale,Color tint,bool star=false)
            {
                int start=mesh.currentVertCount, count=star ? 10 : shield.Length;
                mesh.AddVert(center,tint,Vector2.zero);
                for (int i=0;i<count;i++)
                {
                    float angle=i*Mathf.PI/5;
                    var point=star ? new Vector2(Mathf.Sin(angle),Mathf.Cos(angle))*(i%2==0 ? 1f : .45f) : shield[i];
                    mesh.AddVert(center+Vector2.Scale(size,point)*scale,tint,Vector2.zero);
                    mesh.AddTriangle(start,start+1+i,start+1+(i+1)%count);
                }
            }
            Shape(1,new Color32(86,40,12,255));
            Shape(.94f,new Color32(255,195,58,255));
            Shape(.79f,color);
            Color ivory=new Color32(255,245,206,255);
            if (amount==0) Shape(.26f,ivory,true);
            else
            {
                // Lightning for red. Keep the two silhouettes distinct without colour.
                int start=mesh.currentVertCount;
                void Point(float x,float y) => mesh.AddVert(center+Vector2.Scale(size,new Vector2(x,y)),ivory,Vector2.zero);
                Point(-.04f,.23f); Point(.16f,.23f); Point(.02f,.04f);
                Point(.17f,.04f); Point(-.13f,-.27f); Point(-.04f,-.04f); Point(-.17f,-.04f);
                mesh.AddTriangle(start,start+1,start+2);
                mesh.AddTriangle(start,start+2,start+6);
                mesh.AddTriangle(start+6,start+2,start+5);
                mesh.AddTriangle(start+2,start+3,start+5);
                mesh.AddTriangle(start+5,start+3,start+4);
            }
        }

        // Orthographic cube. Draw only the three front faces, with pips in face space.
        void Die(VertexHelper mesh)
        {
            float side=rectTransform.rect.width;
            var center=new Vector2(side,-side)*.5f;
            var spin=Quaternion.Euler(22+amount,32+amount,14+amount*2);
            void Face(Vector3 normal,Vector3 right,int number)
            {
                normal=spin*normal;
                if (normal.z>=0) return;
                right=spin*right;
                var up=Vector3.Cross(right,normal);
                // Keep depth for visibility only. The camera canvas clips vertices in front of its plane.
                Vector2 Point(float x,float y) => center+(Vector2)(normal+x*right+y*up)*(side*.33f);
                void Square(float r,Color tint)
                {
                    int n=mesh.currentVertCount;
                    mesh.AddVert(Point(-r,-r),tint,Vector2.zero);
                    mesh.AddVert(Point(-r,r),tint,Vector2.zero);
                    mesh.AddVert(Point(r,r),tint,Vector2.zero);
                    mesh.AddVert(Point(r,-r),tint,Vector2.zero);
                    mesh.AddTriangle(n,n+1,n+2);
                    mesh.AddTriangle(n,n+2,n+3);
                }
                Square(1,new Color32(143,72,19,255));
                Square(.95f,Color.Lerp(new Color32(241,149,48,255),new Color32(255,251,209,255),
                    Mathf.Clamp01(.64f+.54f*normal.y-.29f*normal.x)));
                void Pip(float x,float y)
                {
                    int n=mesh.currentVertCount;
                    for (int i=0;i<10;i++)
                    {
                        float angle=i*Mathf.PI/5;
                        mesh.AddVert(Point(x+.164f*Mathf.Cos(angle),y+.164f*Mathf.Sin(angle)),
                            new Color32(65,30,17,255),Vector2.zero);
                        if (i>=2) mesh.AddTriangle(n,n+i-1,n+i);
                    }
                }
                if (number%2==1) Pip(0,0);
                if (number>1) { Pip(-.51f,.51f); Pip(.51f,-.51f); }
                if (number>3) { Pip(.51f,.51f); Pip(-.51f,-.51f); }
                if (number==6) { Pip(-.51f,0); Pip(.51f,0); }
            }
            Face(Vector3.back,Vector3.right,5);
            Face(Vector3.forward,Vector3.left,2);
            Face(Vector3.right,Vector3.forward,3);
            Face(Vector3.left,Vector3.back,4);
            Face(Vector3.up,Vector3.right,1);
            Face(Vector3.down,Vector3.right,6);
        }

        void Glow(VertexHelper mesh)
        {
            float r=rectTransform.rect.width/2;
            var center=new Vector3(r,-r);
            mesh.AddVert(center,color,Vector2.zero);
            Color edge=color;
            edge.a=0;
            for (int i=0;i<=16;i++)
            {
                float a=i*Mathf.PI/8;
                mesh.AddVert(center+new Vector3(Mathf.Cos(a),Mathf.Sin(a))*r,edge,Vector2.zero);
                if (i>0) mesh.AddTriangle(0,i+1,i);
            }
        }

        // A fixed picture plane, with local joints for the optics and portraits. Only
        // the free edge of the cloth ripples. Controls live outside this mesh.
        static bool Printed(string sheet,int x,int y)
        {
            if (sheet=="Menu")
                return y>24 && y<90 && x>288 && x<678 ||
                    y>342 && y<378 && (x>120 && x<444 || x>510 && x<840) ||
                    y>390 && y<444 && (x>150 && x<420 || x>540 && x<810) ||
                    y>486 && y<522 && x>30 && x<156;
            if (sheet=="Search")
                return y>36 && y<108 && x>276 && x<648 ||
                    y>162 && y<198 && x>192 && x<540 ||
                    y>198 && y<426 && x>132 && x<834 ||
                    y>444 && y<486 && (x>150 && x<306 || x>618 && x<822);
            return y>24 && y<84 && x>258 && x<702 ||
                y>114 && y<162 && x>612 && x<834 ||
                (y>174 && y<228 || y>264 && y<324) && x>684 && x<852 ||
                y>306 && y<378 && x>270 && x<540 ||
                y>354 && y<384 && x>624 && x<828 ||
                y>414 && y<468 && (x>138 && x<336 || x>600 && x<840);
        }

        void Scene(VertexHelper mesh)
        {
            var size=rectTransform.rect.size;
            float t=amount;
            const int columns=160,rows=90;
            for (int j=0;j<=rows;j++)
            for (int i=0;i<=columns;i++)
            {
                float u=(float)i/columns,v=(float)j/rows;
                float x=960*u,y=540*v,dx=0,dy=0;
                void Pivot(float ax,float ay,float radius,float angle)
                {
                    float a=x-ax,b=y-ay;
                    float weight=Mathf.Clamp01((radius-Mathf.Sqrt(a*a+b*b))/30);
                    float theta=angle*weight;
                    dx+=a*(Mathf.Cos(theta)-1)-b*Mathf.Sin(theta);
                    dy+=a*Mathf.Sin(theta)+b*(Mathf.Cos(theta)-1);
                }
                if (scene=="Menu")
                {
                    if (x>320 && x<450)
                    {
                        float free=Mathf.Clamp01((x-320)/95)*Mathf.Clamp01((449-x)/25);
                        free*=Mathf.Clamp01((43-Mathf.Abs(y-155))/17);
                        float wave=t*4.6f-(x-320)*.083f;
                        dy+=free*4*Mathf.Sin(wave);
                        dx+=free*2*Mathf.Cos(wave+y*.02f);
                    }
                    if (x>650) Pivot(659,203,149,.055f*Mathf.Sin(t*1.35f));
                }
                else if (scene=="Search" && x>665 && y<138)
                {
                    Pivot(756,73,100,.07f*Mathf.Sin(t*1.55f)-.15f*reaction);
                    dy+=reaction*4*Mathf.Clamp01((120-y)/28)*Mathf.Clamp01((y-10)/30);
                }
                else if (scene=="Lobby" && x>575 && x<678 && y>159 && y<342)
                {
                    float cy=y<250 ? 205 : 296;
                    float r=Mathf.Sqrt((x-630)*(x-630)+(y-cy)*(y-cy));
                    dy+=5*reaction*Mathf.Clamp01((42-r)/15);
                }
                if (y<75 && (x<180 || x>885))
                    dy+=2.5f*Mathf.Sin(t*1.6f+x*.06f)*Mathf.Sin(y*Mathf.PI/75);
                if (i==0 || i==columns || j==0 || j==rows) dx=dy=0;
                mesh.AddVert(new Vector3((x+dx)*size.x/960,-(y+dy)*size.y/540),color,new Vector2(u,1-v));
                if (i==0 || j==0) continue;
                // Each quad covers 6 x 6 source units. Never sample the printed UI
                // on the reference sheets, even when local motion is disabled.
                if (Printed(scene,i*6-3,j*6-3)) continue;
                int k=mesh.currentVertCount-1;
                mesh.AddTriangle(k-columns-2,k-columns-1,k);
                mesh.AddTriangle(k-columns-2,k,k-1);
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
