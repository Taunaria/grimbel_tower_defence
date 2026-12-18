Shader "Grimbel/Contours"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Equal
        Pass
        {
            HLSLPROGRAM
            #pragma vertex model
            #pragma fragment tag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Map/ModelPosition.hlsl"
            float _ModelId;
            float4 model(float3 p : POSITION) : SV_POSITION
            {
                float3 world = _EarBend.w != 0 ? PilotWorld(p) : KitWorld(p);
                return TransformWorldToHClip(world);
            }
            float tag() : SV_Target { return _ModelId; }
            ENDHLSL
        }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex plants
            #pragma fragment vegetation
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _VillageTime;
            struct Plant { float4 position : SV_POSITION; float alpha : TEXCOORD0; };
            Plant plants(float3 p : POSITION, float2 wind : TEXCOORD0, float4 tint : COLOR)
            {
                if (wind.x > 0) p.x += wind.x * sin(1.65*_VillageTime + wind.y);
                Plant o;
                o.position = TransformObjectToHClip(p);
                o.alpha = tint.a;
                return o;
            }
            float vegetation(Plant i) : SV_Target
            {
                clip(i.alpha-.1); // Water shares this mesh.
                return 1;
            }
            ENDHLSL
        }
        Pass
        {
            ZTest Always Cull Off
            Blend DstColor Zero
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment contour
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float _SecondRing;
            float different(int2 p, float id)
            {
                p = clamp(p,int2(0,0),int2(_ScaledScreenParams.xy)-1);
                return LOAD_TEXTURE2D_X(_BlitTexture,p).r != id ? 1 : 0;
            }
            float edge(int2 p, int r, float id)
            {
                float axes = different(p+int2(r,0),id) + different(p-int2(r,0),id)
                           + different(p+int2(0,r),id) + different(p-int2(0,r),id);
                float corners = different(p+int2(r,r),id) + different(p-int2(r,r),id)
                              + different(p+int2(r,-r),id) + different(p-int2(r,-r),id);
                return saturate(.55*axes + .225*corners);
            }
            half4 contour(Varyings i) : SV_Target
            {
                int2 p = int2(i.positionCS.xy);
                float id = LOAD_TEXTURE2D_X(_BlitTexture,p).r;
                if (id == 0) discard;
                float coverage = edge(p,1,id);
                if (_SecondRing > 0) coverage = max(coverage,_SecondRing*edge(p,2,id));
                return half4((1-.38*coverage).xxx,1);
            }
            ENDHLSL
        }
    }
}
