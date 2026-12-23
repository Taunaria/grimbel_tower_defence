using UnityEditor;
using UnityEngine;

// Bake the menu grade at import. Keep the original sRGB painting and the
// gameplay camera's volume, exposure and tonemapping independent.
sealed class MiefburgImport : AssetPostprocessor
{
    public override uint GetVersion() => 4;

    void OnPostprocessTexture(Texture2D texture)
    {
        bool backdrop=assetPath=="Assets/Resources/A2/Miefburg.png";
        if (!backdrop && assetPath!="Assets/Resources/A2/MiefburgSigns.png") return;
        var pixels=texture.GetPixels32();
        for (int i=0;i<pixels.Length;i++)
        {
            Color c=pixels[i];
            int row=texture.height-1-i/texture.width;
            int column=i%texture.width;
            if (!backdrop)
            {
                // Match the seven sprite rows and leave the carved icons and wood alone.
                int sign=row/112, y=row%112;
                int height=sign switch { 0=>103, 5=>72, 6=>80, _=>70 };
                int width=sign==0 ? 488 : 470;
                if (sign<7 && y<height && column<width && c.a>0)
                {
                    int inset=Mathf.Min(Mathf.Min(y,height-1-y),Mathf.Min(column,width-1-column));
                    pixels[i]=GoldHighlight(c,1-Ramp(5,17,inset));
                }
                continue;
            }
            float light=.25f*c.r+.6f*c.g+.15f*c.b;
            // Cool the hazy sky and water, leaving warm highlights intact.
            float blue=Mathf.Clamp01((c.b-c.r)*3f);
            float sky=blue*Mathf.SmoothStep(0,1,(light-.55f)*5);
            float leaf=Mathf.Clamp01((c.g-c.b)*3f)*Mathf.Clamp01((c.g-c.r+.18f)*4f);
            float contrast=1.28f-.2f*Mathf.Abs(2*light-1)-.12f*blue;
            float x=(column+.5f)/texture.width, yFromTop=(row+.5f)/texture.height;
            // Select blue pixels above the ridge, especially to the right of the flag.
            // The color mask protects the warm cloud edges and red fabric.
            float clearSky=Ramp(.59f,.65f,x)*(1-Ramp(.058f,.12f,yFromTop))*
                Ramp(.025f,.24f,c.b-c.r)*Ramp(.28f,.62f,c.b);
            // Feather along the falls and connecting river. Neutral foam and warm
            // reflections retain the original grade, as do the rocks in deep shade.
            float river=Mathf.Max(Region(x,yFromTop,.350f,.604f,.063f,.12f),
                Mathf.Max(Region(x,yFromTop,.506f,.872f,.095f,.13f),
                    Region(x,yFromTop,.666f,.704f,.074f,.13f)));
            float falls=Mathf.Max(Region(x,yFromTop,.388f,.245f,.029f,.059f),
                Region(x,yFromTop,.940f,.447f,.047f,.083f));
            float water=Mathf.Max(river,falls)*Ramp(.06f,.34f,c.b-c.r)*
                Ramp(.02f,.25f,c.g-c.r)*Ramp(.20f,.62f,c.b);
            float Grade(float v,float lift)
            {
                // Taper the correction near black and white to retain detail.
                float adjustment=(v-light)*(contrast-1)+v*(1-v)*lift;
                float room=adjustment>0 ? 1-v : v;
                return v+adjustment*Mathf.Clamp01(room/(Mathf.Abs(adjustment)+.025f));
            }
            var graded=new Color(Grade(c.r,.13f-.14f*blue-1.13f*sky-2.0f*clearSky-.16f*water),
                Grade(c.g,.22f+.4f*leaf-.34f*sky-.55f*clearSky+.82f*water),
                Grade(c.b,.1f-.23f*blue+.56f*sky+.85f*clearSky+.36f*water),c.a);
            float ornaments=Mathf.Max(Region(x,yFromTop,.028f,.154f,.020f,.066f),
                Region(x,yFromTop,.913f,.581f,.071f,.050f));
            pixels[i]=GoldHighlight(graded,ornaments);
        }
        texture.SetPixels32(pixels);
    }

    static float Ramp(float min,float max,float value) =>
        Mathf.SmoothStep(0,1,Mathf.InverseLerp(min,max,value));

    static float Region(float x,float y,float centerX,float centerY,float radiusX,float radiusY)
    {
        float dx=(x-centerX)/radiusX, dy=(y-centerY)/radiusY;
        return 1-Ramp(.15f,1,dx*dx+dy*dy);
    }

    static Color GoldHighlight(Color c,float region)
    {
        float gold=region*Ramp(.55f,.89f,c.r)*Ramp(.34f,.72f,c.g)*
            Ramp(.08f,.30f,c.g-c.b)*Ramp(.025f,.20f,c.r-c.g);
        // Spread the highlight below the existing tip without flattening the brightest texels.
        return new Color(c.r+(1-c.r)*.30f*gold,c.g+(1-c.g)*.43f*gold,
            c.b+(1-c.b)*.22f*gold,c.a);
    }
}
