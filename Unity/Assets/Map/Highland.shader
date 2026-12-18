Shader "Grimbel/Highland"
{
    Properties
    {
        [HideInInspector] _Cull ("Cull", Float) = 2
        _Cells ("Cells", 2D) = "black" {}
        _Grid ("Grid", Float) = 0
        _Scenery ("Scenery", Float) = 0
        [HideInInspector] _VillageTime ("Village seconds", Float) = 0
        _Frozen ("Crossing (0 water, 1 ice, 2 thaw warning)", Float) = 0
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
            float _Grid, _Scenery, _Pilot, _Frozen, _VillageTime;
            float2 _Hover;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 tint : COLOR;
            };
            Varyings vert(float3 position : POSITION, float3 normal : NORMAL, float4 tint : COLOR, float2 wind : TEXCOORD0)
            {
                Varyings o;
                if (_Scenery > .5 && wind.x > 0)
                    position.x += wind.x * sin(1.65*_VillageTime + wind.y);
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

            // The green channel encodes meadow (0), pond (.25) and trench (1).
            float bank(float2 cell)
            {
                float g = SAMPLE_TEXTURE2D(_Cells,sampler_Cells,(cell+.5)*_Cells_TexelSize.xy).g;
                return step(.12,abs(g-.25));
            }

            float3 waterColor(float2 p, bool crossing)
            {
                float2 local = frac(p)-.5;
                float2 side = step(0,local)*2-1;
                float2 edge = abs(local);
                if (!crossing)
                {
                    edge *= float2(bank(floor(p)+float2(side.x,0)),bank(floor(p)+float2(0,side.y)));
                    edge = max(edge,bank(floor(p))*.5);
                }
                float rim = max(edge.x,edge.y);
                float2 q = p - _VillageTime*float2(.18,.045);
                float row = q.y*3.4 + .12*sin(q.x*4+q.y*2);
                float lane = floor(row);
                float along = q.x*.83 + lane*.37;
                float lengthMix = noise(float2(floor(along),lane));
                float lineDistance = abs(frac(row)-.5);
                float aa = max(.01,fwidth(row)*.55);
                float shine = (1-smoothstep(.08-aa,.08+aa,lineDistance)) *
                    (1-smoothstep(.09+.26*lengthMix,.16+.26*lengthMix,abs(frac(along)-.5)));
                float3 base = lerp(float3(.005,.20,.32),float3(.018,.40,.53),field(p*1.35));
                float3 water = lerp(base,float3(.21,.76,.88),shine*.77*(1-smoothstep(.27,.44,rim)));
                return lerp(water,float3(.065,.48,.56),smoothstep(.41,.5,rim));
            }

            float segment(float2 p, float2 a, float2 b)
            {
                float2 d = b-a;
                return length(p-a-d*saturate(dot(p-a,d)/dot(d,d)));
            }

            float3 iceColor(float2 p)
            {
                float2 tile = p*float2(2,3) + float2(p.y*.8,p.x*.23);
                float facet = noise(floor(tile)+step(frac(tile).x,frac(tile).y)*.41);
                float3 ice = lerp(float3(.24,.63,.94),float3(.96,1,1),facet);
                float edge = max(abs(p.x-.5),abs(p.y-.5));
                ice = lerp(ice,float3(.85,1,1),smoothstep(.42,.48,edge));
                if (_Frozen < 1.5) return ice;

                float2 a = float2(.31,.28), b = float2(.6,.52), c = float2(.77,.74);
                float crack = min(segment(p,float2(.1,0),a),segment(p,a,float2(0,.39)));
                crack = min(crack,segment(p,a,float2(.52,.35)));
                crack = min(crack,segment(p,float2(.52,.35),b));
                crack = min(crack,segment(p,b,float2(.95,.31)));
                crack = min(crack,segment(p,b,c));
                crack = min(crack,segment(p,c,float2(1,.79)));
                crack = min(crack,segment(p,c,float2(.64,1)));
                float aa = max(.004,fwidth(p.x)*.55);
                ice = lerp(ice,float3(1,.51,.19),smoothstep(.41,.47,edge));
                return lerp(float3(.012,.065,.13),ice,smoothstep(.016-aa,.016+aa,crack));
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
                {
                    bool crossing = i.tint.a > .02;
                    if (crossing && _Frozen > .5) return half4(iceColor(frac(i.world.xz))*light,1);
                    return half4(waterColor(i.world.xz,crossing)*light,1);
                }
                return half4(i.tint.rgb * light,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
