Shader "Grimbel/Diorama"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            // GapSurface assigns wind exclusively to needle triangles.
            ZWrite Off ZTest Equal
            HLSLPROGRAM
            #pragma vertex canopy
            #pragma fragment coverage
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _VillageTime;
            float4 _Axis;
            struct MaskVertex
            {
                float4 position : SV_POSITION;
                float2 depthAndWind : TEXCOORD0;
            };
            MaskVertex canopy(float3 position : POSITION, float2 wind : TEXCOORD0)
            {
                if (wind.x > 0)
                    position.x += wind.x * sin(1.65*_VillageTime + wind.y);
                MaskVertex o;
                o.position = TransformObjectToHClip(position);
                float2 delta = TransformObjectToWorld(position).xz - _Axis.zw;
                o.depthAndWind = float2(dot(delta,_Axis.xy),wind.x);
                return o;
            }
            float coverage(MaskVertex i) : SV_Target
            {
                clip(i.depthAndWind.y-.001);
                return smoothstep(.32,.93,abs(i.depthAndWind.x)/dot(abs(_Axis.xy),_Axis.zw));
            }
            ENDHLSL
        }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment focus
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            TEXTURE2D(_GtdNeedles);
            float _Sigma, _Mix, _ShowMask;
            half4 focus(Varyings i) : SV_Target
            {
                int2 p = int2(i.positionCS.xy);
                float mask = LOAD_TEXTURE2D(_GtdNeedles,p).r;
                if (_ShowMask > .5) return half4(mask.xxx,1);
                half4 scene = LOAD_TEXTURE2D_X(_BlitTexture,p);
                if (mask == 0) return scene;

                // Only fetch colours from visible foliage. Never interpolate across
                // the boundary with a bilinear colour lookup.
                float3 sum = 0;
                float weights = 0;
                int radius = (int)ceil(2*_Sigma);
                [loop] for (int y=-radius;y<=radius;y++)
                [loop] for (int x=-radius;x<=radius;x++)
                {
                    int2 q = clamp(p+int2(x,y),int2(0,0),int2(_ScaledScreenParams.xy)-1);
                    float d2 = float(x*x+y*y)/(_Sigma*_Sigma);
                    float w = max(0,exp(-.5*d2)-.13533528)*LOAD_TEXTURE2D(_GtdNeedles,q).r;
                    sum += LOAD_TEXTURE2D_X(_BlitTexture,q).rgb*w;
                    weights += w;
                }
                return half4(lerp(scene.rgb,sum/max(weights,1e-5),mask*_Mix),scene.a);
            }
            ENDHLSL
        }
    }
}
