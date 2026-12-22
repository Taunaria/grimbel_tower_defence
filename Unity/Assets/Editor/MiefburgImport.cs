using UnityEditor;
using UnityEngine;

// Bake the menu grade at import. Keep the original sRGB painting and the
// gameplay camera's volume, exposure and tonemapping independent.
sealed class MiefburgImport : AssetPostprocessor
{
    public override uint GetVersion() => 2;

    void OnPostprocessTexture(Texture2D texture)
    {
        if (assetPath!="Assets/Resources/A2/Miefburg.png") return;
        var pixels=texture.GetPixels32();
        for (int i=0;i<pixels.Length;i++)
        {
            Color c=pixels[i];
            float light=.25f*c.r+.6f*c.g+.15f*c.b;
            // Cool the hazy sky and water, leaving warm highlights intact.
            float blue=Mathf.Clamp01((c.b-c.r)*3f);
            float sky=blue*Mathf.SmoothStep(0,1,(light-.55f)*5);
            float leaf=Mathf.Clamp01((c.g-c.b)*3f)*Mathf.Clamp01((c.g-c.r+.18f)*4f);
            float contrast=1.28f-.2f*Mathf.Abs(2*light-1)-.12f*blue;
            float Grade(float v,float lift)
            {
                // Taper the correction near black and white to retain detail.
                float adjustment=(v-light)*(contrast-1)+v*(1-v)*lift;
                float room=adjustment>0 ? 1-v : v;
                return v+adjustment*Mathf.Clamp01(room/(Mathf.Abs(adjustment)+.025f));
            }
            pixels[i]=new Color(Grade(c.r,.13f-.14f*blue-1.13f*sky),
                Grade(c.g,.22f+.4f*leaf-.34f*sky),Grade(c.b,.1f-.23f*blue+.56f*sky),c.a);
        }
        texture.SetPixels32(pixels);
    }
}
