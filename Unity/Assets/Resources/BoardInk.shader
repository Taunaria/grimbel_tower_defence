Shader "Grimbel/BoardInk"
{
    Properties { _Cells ("Cells", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Cells);
            SAMPLER(sampler_Cells);
            float4 _Cells_TexelSize;
            float _Grid;
            float2 _Hover;
            #include "Assets/Map/BoardInk.hlsl"
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 p : TEXCOORD0;
                float3 normal : TEXCOORD1;
            };
            Varyings vert(float3 position : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                o.position = TransformObjectToHClip(position);
                o.p = TransformObjectToWorld(position).xz;
                o.normal = TransformObjectToWorldNormal(normal);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float planned = SAMPLE_TEXTURE2D(_Cells,sampler_Cells,(floor(i.p)+.5)*_Cells_TexelSize.xy).a;
                return boardInk(i.p,normalize(i.normal).y,planned);
            }
            ENDHLSL
        }
    }
}
