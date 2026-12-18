using UnityEngine;
using UnityEngine.UI;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        // Source pixels from GTD-A2-Atlas, measured from the top left.
        enum Art { Schild, Tafel, Start, Aktion, Pergament, Werkbank, Graben, Mauer, Balliste, Erdwall, Rampe, Planieren, Glaetten, Tausch, Bauplatz, Stein, Holz, Kessel, Sanduhr, Erde, Fuellung, Optionen, Sonne, Frost, Tauwetter, Normal, Auswahl, Gesperrt, Baumeister, Feldbuch, Pilze }
        readonly Sprite[] sprites = new Sprite[(int)Art.Pilze+1];

        void LoadArt()
        {
            var atlas=Resources.Load<Texture2D>("A2/Atlas");
            void Add(Art art,int x,int y,int w,int h,Vector4 border=default)
            {
                sprites[(int)art]=Sprite.Create(atlas,new Rect(x,atlas.height-y-h,w,h),
                    Vector2.one*.5f,100,0,SpriteMeshType.FullRect,border);
            }
            Add(Art.Schild,0,0,704,201,new Vector4(90,70,90,70));
            Add(Art.Tafel,708,0,698,200,new Vector4(80,68,80,68));
            Add(Art.Start,0,205,710,222,new Vector4(90,78,90,78));
            Add(Art.Aktion,714,205,710,221,new Vector4(90,78,90,78));
            Add(Art.Pergament,0,431,709,220,new Vector4(80,65,80,65));
            Add(Art.Werkbank,713,431,708,218,new Vector4(88,80,88,80));
            Add(Art.Graben,1425,431,284,283);
            Add(Art.Mauer,1713,431,287,277);
            Add(Art.Balliste,0,718,281,250);
            Add(Art.Erdwall,285,718,293,244);
            Add(Art.Rampe,582,718,289,247);
            Add(Art.Planieren,875,718,259,282);
            Add(Art.Glaetten,1138,718,244,265);
            Add(Art.Tausch,1386,718,247,262);
            Add(Art.Bauplatz,1637,718,294,252);
            Add(Art.Stein,0,1004,297,231);
            Add(Art.Holz,301,1004,291,235);
            Add(Art.Kessel,596,1004,253,271);
            Add(Art.Sanduhr,853,1004,195,265);
            Add(Art.Erde,1052,1004,300,186);
            Add(Art.Fuellung,1356,1004,276,238);
            Add(Art.Optionen,1636,1004,264,262);
            Add(Art.Sonne,0,1279,312,310);
            Add(Art.Frost,316,1279,282,314);
            Add(Art.Tauwetter,602,1279,309,277);
            Add(Art.Normal,915,1279,325,325);
            Add(Art.Auswahl,1244,1279,363,363);
            Add(Art.Gesperrt,1611,1279,325,324);
            Add(Art.Feldbuch,368,1646,394,298);
            Add(Art.Pilze,766,1646,319,239);

            // Keep the original A2 character. The replacement has different eyes and pose.
            var original=Resources.Load<Texture2D>("Workshop");
            sprites[(int)Art.Baumeister]=Sprite.Create(original,new Rect(42,original.height-904,234,204),
                Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        }

        WorkshopImage Paint(Art art,float x,float y,float w,float h,Color? tint=null)
        {
            var image=Box(x,y,w,h,tint ?? Color.white);
            image.sprite=sprites[(int)art];
            if (image.sprite.border!=Vector4.zero)
            {
                image.type=Image.Type.Sliced;
                image.pixelsPerUnitMultiplier=Mathf.Max(4,180/h);
            }
            else image.preserveAspect=true;
            return image;
        }
    }
}
