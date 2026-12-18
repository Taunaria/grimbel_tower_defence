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
            #include_with_pragmas "Assets/Map/BoardLight.hlsl"
            float _Bend, _Release;
            struct View
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half3 paint : COLOR;
            };
            View vert(float3 p : POSITION, float3 n : NORMAL, half4 paint : COLOR)
            {
                View o;
                // Ballista FBX: +Y points back along the stock. The ivory
                // string runs from the brass tips to the centre of the rail.
                if (_Release > 0)
                {
                    // Undo the FBX child's scale to use the kit coordinates
                    // from Tools/GrimbelSet/models.py (nock at 0, .64, .59).
                    float3 kit = p * 100;
                    float tip = smoothstep(.27, 1.21, abs(kit.x));
                    bool nock = all(abs(kit - float3(0,.64,.59)) < .023);
                    p.y -= .01 * _Release * (.24 * tip + (nock ? .72 : 0));
                    p.x *= 1 + .09 * tip * _Release;
                }
                o.world = TransformObjectToWorld(p);
                // Only the two village trees set _Bend. Roots and low branches stay fixed.
                float height = o.world.y - TransformObjectToWorld(float3(0,0,0)).y;
                o.world.x += _Bend * smoothstep(.8,2.9,height);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(n);
                o.paint = SRGBToLinear(paint.rgb);
                return o;
            }
            half4 frag(View i) : SV_Target
            {
                half3 normal = normalize(i.normal);
                half3 view = GetWorldSpaceNormalizeViewDir(i.world);
                half3 light = BoardDiffuse(GetBoardLight(i.world,i.clip,normal),normal);
                half vermilion = smoothstep(.18,.48,i.paint.r-i.paint.g);
                half3 paint = i.paint * lerp(half3(1,1,1),half3(1.48,.78,.62),vermilion);
                half rim = pow(1-saturate(dot(view,normal)),3);
                return half4(paint * light + .018*rim, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
