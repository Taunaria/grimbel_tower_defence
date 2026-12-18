Shader "Grimbel/Highland"
{
    Properties
    {
        [HideInInspector] _Cull ("Cull", Float) = 2
        _Cells ("Cells", 2D) = "black" {}
        _Grid ("Grid", Float) = 0
        _Scenery ("Scenery", Float) = 0
        _Frozen ("Frozen crossing", Float) = 0
        _Pilot ("Pilot lighting", Float) = 0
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

            TEXTURE2D(_Cells);
            SAMPLER(sampler_Cells);
            float4 _Cells_TexelSize;
            float _Grid, _Scenery, _Pilot, _Frozen;
            float2 _Hover;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 tint : COLOR;
            };
            Varyings vert(float3 position : POSITION, float3 normal : NORMAL, float4 tint : COLOR)
            {
                Varyings o;
                o.position = TransformObjectToHClip(position);
                o.world = TransformObjectToWorld(position);
                o.normal = TransformObjectToWorldNormal(normal);
                o.tint = tint;
                return o;
            }

            float noise(float2 p)
            {
                p = frac(p * float2(.1031,.11369));
                p += dot(p,p.yx + 19.19);
                return frac((p.x+p.y)*p.x);
            }

            // Continuous world coordinates keep patches and strata aligned across rebuilt tiles.
            float field(float2 p)
            {
                float2 cell = floor(p);
                float2 t = smoothstep(0,1,frac(p));
                return lerp(lerp(noise(cell),noise(cell+float2(1,0)),t.x),
                            lerp(noise(cell+float2(0,1)),noise(cell+1),t.x),t.y);
            }

            float3 groundColor(Varyings i, half3 light)
            {
                float2 p = i.world.xz;
                float y = i.world.y;
                float3 normal = normalize(i.normal);
                float2 cell = floor(p);
                float2 local = frac(p) - .5;
                float4 data = SAMPLE_TEXTURE2D(_Cells,sampler_Cells,(cell+.5)*_Cells_TexelSize.xy);
                float meadow = field(p*.47);
                float detail = field(p*2.7);
                float meadowMix = smoothstep(.16,.88,.79*meadow+.21*detail);
                float3 color = lerp(float3(.085,.245,.016),float3(.39,.57,.038),meadowMix);
                float depth = y + .09*(meadow-.5) + .025*(detail-.5);
                float3 soil = lerp(float3(.13,.045,.024),float3(.46,.17,.052),saturate(depth*.74));
                soil *= .74 + .26*smoothstep(-.4,.4,sin(depth*13));
                color = lerp(soil,color,smoothstep(.46,.74,normal.y)*smoothstep(1.13,1.43,y));
                if (data.r > .5)
                {
                    float2 offset = step(0,local)*2-1;
                    float east = SAMPLE_TEXTURE2D(_Cells,sampler_Cells,(cell+.5+float2(offset.x,0))*_Cells_TexelSize.xy).r;
                    float north = SAMPLE_TEXTURE2D(_Cells,sampler_Cells,(cell+.5+float2(0,offset.y))*_Cells_TexelSize.xy).r;
                    float width = length(local*(1-float2(east,north)))+.08*(detail-.5);
                    float3 path = lerp(float3(.86,.39,.135),float3(.58,.235,.064),smoothstep(.27,.44,width));
                    color = lerp(color,path,(1-smoothstep(.37,.46,width))*smoothstep(.42,.72,normal.y));
                }
                if (data.g > .5) color = soil*.82;
                if (i.tint.b > .5 && i.tint.r < .1) color = lerp(color,float3(.82,.61,.32),.78);
                if (i.tint.g > .5 && i.tint.r < .1) color = lerp(color,float3(.33,.47,.54),.78);
                if (i.tint.r > .5)
                {
                    float course = y*4;
                    float2 tile = frac(float2((p.x+p.y)*1.8+.5*floor(course),course));
                    float mortar = step(.075,min(tile.x,tile.y));
                    if (abs(normal.y) > .6) mortar = .85;
                    color = lerp(float3(.09,.065,.09),float3(.38,.34,.32),mortar);
                }
                else if (data.b > .1 && data.b < .9)
                {
                    float radius = length(local);
                    color = lerp(color,float3(.08,.115,.105),1-smoothstep(.42,.46,radius));
                    if (abs(radius-.37)<.029 || abs(local.x)+abs(local.y)<.13)
                        color = float3(1,.7,.18);
                }
                color *= light * (.95+.10*detail);
                float edge = max(abs(local.x),abs(local.y));
                float gridLine = smoothstep(.5-max(.017,fwidth(edge)),.5,edge);
                color = lerp(color,float3(.94,.89,.54),gridLine*_Grid*.62*smoothstep(.15,.55,normal.y));
                if (data.a > .1 || all(cell == _Hover))
                {
                    float3 ink = data.a < .1 ? float3(1,.98,.69) : data.a < .4 ?
                        float3(1,.28,.06) : data.a < .7 ? float3(.35,.99,.33) : float3(.04,.91,1);
                    color = lerp(color,ink,edge > .44 ? 1 : data.a < .1 ? .23 :
                        .38 + .29*step(.5,frac(5*(p.x+p.y))));
                }
                return color;
            }

            float3 waterColor(float2 p, float grain, float frozen)
            {
                float wave = sin(30*p.y + .7*sin(4*p.x) + sin(p.x*7+p.y));
                float3 water = lerp(float3(.007,.16,.28),float3(.065,.65,.79),
                    .21+.12*wave+.48*step(.97,wave)*step(.1,sin(p.x*6+p.y*4)));
                float seam = abs(frac(p.x*2.7 + p.y*1.6 + .09*sin(p.y*14)) - .5);
                float3 ice = lerp(float3(.41,.78,1),float3(.97,1,1),
                    .3*grain + .7*(1-smoothstep(.01,.08,seam)));
                return lerp(water, ice, frozen);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 normal = normalize(i.normal);
                half3 light = .62 + .55 * saturate(dot(normal,normalize(float3(-.5,.9,.28))));
                if (_Pilot > .5)
                    light = BoardDiffuse(GetBoardLight(i.world,i.position,normal),normal);
                if (_Scenery <= .5)
                    return half4(groundColor(i,light),1);
                if (i.tint.a < .1)
                    return half4(waterColor(i.world.xz,field(i.world.xz*2.7),_Frozen * step(.02,i.tint.a)) * light,1);
                return half4(i.tint.rgb * light,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
