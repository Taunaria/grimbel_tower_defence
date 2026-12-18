Shader "Grimbel/Pilot"
{
    Properties
    {
        _BaseMap("Colour", 2D) = "white" {}
        _Normal("Tangent normal", 2D) = "bump" {}
        _ORM("Occlusion, roughness, metallic", 2D) = "white" {}
        _Blue("Blue hood", Float) = 0
        _Timber("Timber and roof accents", Float) = 0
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
            #include_with_pragmas "Assets/Map/BoardLight.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Normal);
            TEXTURE2D(_ORM);
            float _Blue, _Timber;
            float4 _EarPivot, _EarBend, _Smudge;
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
                // The pilot has rigid ears with no separate bones. Only the two
                // outer tips above the neck follow the nod with a short delay.
                if (_EarBend.w != 0)
                {
                    float3 offset = o.world - _EarPivot.xyz;
                    float tip = smoothstep(.19,.32,abs(dot(offset,_EarBend.xyz)));
                    o.world.y -= _EarBend.w * tip * smoothstep(.03,.13,offset.y);
                }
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
                half wood = _Timber * smoothstep(.035,.18,albedo.r-albedo.g) * (1-cloth) * (1-orm.b);
                half edge = pow(1-saturate(dot(n,GetWorldSpaceNormalizeViewDir(i.world))),2);
                albedo += wood * (.16+.42*edge) * half3(1,.52,.13);
                albedo *= lerp(half3(1,1,1),half3(1.48,.8,.68),cloth*_Timber);
                albedo = lerp(albedo,half3(.055,.85,1.9)*albedo.r,cloth*_Blue);
                if (_Smudge.w > 0)
                    albedo = lerp(albedo,half3(.085,.028,.008),
                        _Smudge.w*(1-smoothstep(.062,.105,distance(i.world,_Smudge.xyz))));
                BoardLight sun = GetBoardLight(i.world,i.position,n);
                half3 h = normalize(sun.direction + GetWorldSpaceNormalizeViewDir(i.world));
                half diffuse = .18 + .82*saturate(dot(n,sun.direction));
                half spec = pow(saturate(dot(n,h)),lerp(64,6,orm.g))*(1-orm.g);
                half3 sheen = lerp(half3(.04,.04,.04),albedo,orm.b)*spec;
                half3 ambient = sun.sky * albedo * lerp(.5,1,orm.r);
                return half4(ambient + (albedo*diffuse*.57 + sheen)*sun.direct,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
