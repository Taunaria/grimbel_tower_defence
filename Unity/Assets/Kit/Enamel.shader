Shader "Grimbel/Enamel"
{
    Properties { _Cull("Cull", Float) = 2 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct View
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float3 local : TEXCOORD2;
                half3 paint : COLOR;
            };
            View vert(float3 p : POSITION, float3 n : NORMAL, half4 paint : COLOR)
            {
                View o;
                o.world = TransformObjectToWorld(p);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(n);
                o.local = p;
                o.paint = SRGBToLinear(paint.rgb);
                return o;
            }
            half4 frag(View i) : SV_Target
            {
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 normal = normalize(i.normal);
                half3 view = GetWorldSpaceNormalizeViewDir(i.world);
                half3 light = half3(.28,.29,.35) + .17 * normal.y +
                    .59 * sun.color * saturate(dot(normal,sun.direction)) * sun.shadowAttenuation;
                float3 p = i.local;
                float grain = sin(155*p.z + 8*sin(9*p.x+3*p.y) + 1.7*sin(35*p.y));
                half rim = pow(1-saturate(dot(view,normal)),3);
                return half4(i.paint * light * (1+.045*grain) + .018*rim, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
