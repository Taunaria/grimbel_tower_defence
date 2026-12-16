Shader "Grimbel/Pilot"
{
    Properties
    {
        _BaseMap("Colour", 2D) = "white" {}
        _Normal("Tangent normal", 2D) = "bump" {}
        _ORM("Occlusion, roughness, metallic", 2D) = "white" {}
        _Blue("Blue hood", Float) = 0
        _Cull("Cull", Float) = 2
    }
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
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Normal);
            TEXTURE2D(_ORM);
            float _Blue;
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                half3 normal : TEXCOORD2;
                half3 tangent : TEXCOORD3;
                half3 bitangent : TEXCOORD4;
            };
            Varyings vert(float3 p : POSITION, float3 n : NORMAL, float4 t : TANGENT, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.world = TransformObjectToWorld(p);
                o.position = TransformWorldToHClip(o.world);
                o.uv = uv;
                VertexNormalInputs v = GetVertexNormalInputs(n,t);
                o.normal = v.normalWS;
                o.tangent = v.tangentWS;
                o.bitangent = v.bitangentWS;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                half3 orm = SAMPLE_TEXTURE2D(_ORM,sampler_BaseMap,i.uv).rgb;
                half3 bump = SAMPLE_TEXTURE2D(_Normal,sampler_BaseMap,i.uv).xyz * 2 - 1;
                half3 n = normalize(mul(bump, half3x3(i.tangent,i.bitangent,i.normal)));
                // Separate the red cloth from skin, brass and leather in linear colour.
                half cloth = smoothstep(2.9,5.5, albedo.r / max(.01,albedo.g));
                albedo = lerp(albedo,half3(.055,.85,1.9)*albedo.r,cloth*_Blue);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 h = normalize(sun.direction + GetWorldSpaceNormalizeViewDir(i.world));
                half diffuse = .18 + .82*saturate(dot(n,sun.direction));
                half spec = pow(saturate(dot(n,h)),lerp(64,6,orm.g))*(1-orm.g);
                half3 sheen = lerp(half3(.04,.04,.04),albedo,orm.b)*spec;
                half3 ambient = (.43 + .19*n.y) * albedo * lerp(.5,1,orm.r);
                return half4(ambient + (albedo*diffuse*.57 + sheen)*sun.color*sun.shadowAttenuation,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
