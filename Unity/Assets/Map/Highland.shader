Shader "Grimbel/Highland"
{
    Properties
    {
        [HideInInspector] _Cull ("Cull", Float) = 2
        _Cells ("Cells", 2D) = "black" {}
        _Grid ("Grid", Float) = 0
        [HideInInspector] _PondLevel ("Pond level", Float) = 1.04
        [HideInInspector] _TerrainZoom ("Terrain zoom", Float) = 1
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
            #pragma multi_compile_local_fragment _ GTD_TERRAIN_LITE
            #pragma multi_compile_local_fragment _ GTD_WATER_LITE
            #include_with_pragmas "Assets/Map/BoardLight.hlsl"

            TEXTURE2D(_Cells);
            SAMPLER(sampler_Cells);
            float4 _Cells_TexelSize;
            float _Grid, _Scenery, _Pilot, _Frozen, _VillageTime;
            float _TerrainZoom, _PondLevel;
            float2 _Hover;
            float _SeparateInk;
            #include "Assets/Map/BoardInk.hlsl"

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

            // Project onto the sides as well as the top. Squared weights sum to
            // one for unit normals, including on the lips of rebuilt cuts.
            float stoneField(float3 p, float3 n)
            {
                float3 w = n*n;
                return dot(w,float3(field(p.zy),field(p.xz),field(p.xy)));
            }

            half3 surfaceLight(Varyings i, half3 n, half roughness)
            {
                if (_Pilot <= .5)
                    return .62 + .55 * saturate(dot(n,normalize(float3(-.5,.9,.28))));

                BoardLight sun = GetBoardLight(i.world,i.position,n);
                half3 light = BoardDiffuse(sun,n);
                #if !defined(GTD_TERRAIN_LITE)
                // A broad, muted highlight only on the less matte mineral faces.
                half3 h = SafeNormalize(sun.direction + GetWorldSpaceNormalizeViewDir(i.world));
                half sheen = saturate(dot(h,n));
                sheen *= sheen;
                sheen *= sheen;
                light += sun.direct * saturate(dot(n,sun.direction)) * (.16 * (1-roughness) * sheen * sheen);
                #endif
                return light;
            }

            #if !defined(GTD_TERRAIN_LITE)
            // Shape the light across the rim without moving the surface or
            // changing the slope used by paths, material masks and board ink.
            void shadeCut(float3 world, float up, float rock, float stone, float edge,
                          float exposure, inout float3 color, inout float3 n)
            {
                float shoulder = smoothstep(.20,.70,up) * (1-smoothstep(.70,.98,up));
                float recess = smoothstep(.02,.23,up) * (1-smoothstep(.23,.52,up));
                float roll = shoulder - .65*recess;

                // Two oblique sets of fractures, anchored in world space so
                // neighbouring tiles agree even when rebuilt independently.
                float2 planes = float2(dot(world,float3(.73,1.35,-.52)),
                                       dot(world,float3(-.44,1.92,.81)));
                float2 face = abs(frac(planes + float2(stone,edge)*.45)-.5);
                float2 bevel = smoothstep(.18,.28,face)*2-1;
                float facet = rock * (.65*bevel.x + .35*bevel.y);
                n = normalize(n + exposure * float3(.28*rock*bevel.y, .35*roll+.43*facet, -.25*rock*bevel.x));
                color *= 1 + exposure * (.16*shoulder - .19*recess + .16*facet);
            }
            #endif

            // Green encodes land (0), pond (.25), weather crossing (.5),
            // shallow trench (.75) and dry trench (1). Point sampled, no history.
            float groundAt(float2 cell)
            {
                return SAMPLE_TEXTURE2D(_Cells,sampler_Cells,(cell+.5)*_Cells_TexelSize.xy).g;
            }

            float2 waterMask(float g)
            {
                return 1-step(.12,float2(min(abs(g-.25),abs(g-.75)),abs(g-.5)));
            }

            float bankMoisture(float2 cell, float2 local, float g, float height, float edge)
            {
                float2 side = step(0,local)*2-1;
                float2 reach = smoothstep(.16,.53,abs(local)+edge*.055);
                float2 wet = waterMask(g);
                wet = max(wet,reach.x*waterMask(groundAt(cell+float2(side.x,0))));
                wet = max(wet,reach.y*waterMask(groundAt(cell+float2(0,side.y))));
                float2 above = height - float2(_PondLevel,1.49) + edge*.09;
                wet *= 1-smoothstep(.03,float2(.45,.22),above);
                return max(wet.x,wet.y);
            }

            float3 groundColor(Varyings i, float3 normal)
            {
                float2 p = i.world.xz;
                float y = i.world.y;
                float2 cell = floor(p);
                float2 local = frac(p) - .5;
                float4 data = SAMPLE_TEXTURE2D(_Cells,sampler_Cells,(cell+.5)*_Cells_TexelSize.xy);
                float2 brush = float2(.8*p.x+.6*p.y,.8*p.y-.6*p.x);
                float patchTone = field(brush*.31 + 4.7);
                float edge = field(p*2.7) - .5;
                float slope = 1-smoothstep(.38,.84,normal.y);
                float stone = patchTone;
                float grain = 0;
                #if !defined(GTD_TERRAIN_LITE)
                float3 q = i.world * float3(1.6,3.8,1.6);
                q.y += 1.3*patchTone + .35*edge;
                stone = stoneField(q,normal);
                // Fade the finest marks before they become subpixel at grazing angles.
                float footprint = max(length(ddx(i.world)),length(ddy(i.world)));
                float closeUp = (1-smoothstep(.66,.95,_TerrainZoom)) * (1-smoothstep(.04,.10,footprint));
                UNITY_BRANCH if (closeUp > 0)
                    grain = (stoneField(i.world*9.3 + 17.1,normal)-.5)*closeUp;
                #endif

                float meadow = smoothstep(.08,.92,patchTone*.72 + .28*field(p*.93) + edge*.14);
                float3 grass = lerp(float3(.095,.255,.029),float3(.345,.535,.065),meadow);
                float cut = y + .16*(patchTone-.5) + .05*edge;
                float lip = normal.y + .19*edge;
                float turf = smoothstep(.46,.64,lip) * smoothstep(1.18,1.38,cut);
                // Distinct beds in the exposed base, broken stone on higher slopes.
                float bed = .55*smoothstep(.28,.42,cut) + .45*smoothstep(.76,.87,cut);
                float3 earth = lerp(float3(.14,.052,.025),float3(.39,.149,.046),bed);
                float rock = slope * smoothstep(.56,.74,stone+.19*(patchTone-.5)) * smoothstep(.55,1.46,cut);
                float3 soil = lerp(earth,float3(.245,.196,.158),rock);
                soil *= .81 + .29*stone;
                // Keep the grass lip light and the soil immediately below it dark.
                soil *= .78 + .22*smoothstep(.07,.37,abs(lip-.4));
                grass *= 1 + .19*(1-smoothstep(.58,.78,lip));
                float3 color = lerp(soil,grass,turf);
                float road = 0;
                if (data.r > .5)
                {
                    float2 offset = step(0,local)*2-1;
                    float east = SAMPLE_TEXTURE2D(_Cells,sampler_Cells,(cell+.5+float2(offset.x,0))*_Cells_TexelSize.xy).r;
                    float north = SAMPLE_TEXTURE2D(_Cells,sampler_Cells,(cell+.5+float2(0,offset.y))*_Cells_TexelSize.xy).r;
                    float width = length(local*(1-float2(east,north)))+.08*edge;
                    float3 path = lerp(float3(.84,.425,.16),float3(.49,.209,.065),smoothstep(.24,.45,width));
                    path *= .90 + .16*patchTone + .09*edge + .23*grain;
                    road = (1-smoothstep(.37,.46,width))*smoothstep(.42,.72,normal.y);
                    color = lerp(color,path,road);
                }
                if (data.g > .5)
                {
                    color = soil*.82;
                    road = 0;
                }
                float roughness = saturate(.97 - .41*rock - .13*road + .07*edge);
                float3 shadeNormal = normal;
                #if !defined(GTD_TERRAIN_LITE)
                float relief = lerp(.035,.14,rock) + road*.04;
                shadeNormal += relief*float3(edge,stone-.5,-edge) + grain*float3(.14,-.06,.12);
                float exposed = (1-road) * (1-step(.1,data.b)) * (1-step(.5,i.tint.r));
                shadeCut(i.world,normal.y,rock,stone,edge,exposed,color,shadeNormal);
                #endif
                color *= 1 + .12*grain + .07*edge;
                if (i.tint.b > .5 && i.tint.r < .1) color = lerp(color,float3(.82,.61,.32),.78);
                if (i.tint.g > .5 && i.tint.r < .1) color = lerp(color,float3(.33,.47,.54),.78);
                if (y < 1.78 && data.b < .1 && i.tint.r < .1)
                {
                    float wet = bankMoisture(cell,local,data.g,y,edge)*(1-road);
                    color = lerp(color,color*float3(.48,.58,.68)+float3(.012,.009,.008),wet);
                    roughness = lerp(roughness,.42,wet);
                }
                if (i.tint.r > .5)
                {
                    shadeNormal = normal;
                    roughness = 1;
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
                color *= surfaceLight(i,shadeNormal,roughness);
                if (_SeparateInk > .5) return color;
                float4 ink = boardInk(p,normal.y,data.a);
                return color*(1-ink.a)+ink.rgb;
            }

            float3 waterColor(float2 p, bool crossing)
            {
                float2 local = frac(p)-.5;
                float2 side = step(0,local)*2-1;
                float2 edge = abs(local);
                if (!crossing)
                {
                    float2 cell = floor(p);
                    edge *= 1-float2(waterMask(groundAt(cell+float2(side.x,0))).x,
                                     waterMask(groundAt(cell+float2(0,side.y))).x);
                    edge = max(edge,(1-waterMask(groundAt(cell)).x)*.5);
                }
                float rim = max(edge.x,edge.y);
                float2 q = p - _VillageTime*float2(.13,.034);
                float row = q.y*3.4 + .12*sin(q.x*4+q.y*2);
                float lane = floor(row);
                float along = q.x*.83 + lane*.37;
                float lengthMix = noise(float2(floor(along),lane));
                float lineDistance = abs(frac(row)-.5);
                float aa = max(.01,fwidth(row)*.55);
                float shine = (1-smoothstep(.08-aa,.08+aa,lineDistance)) *
                    (1-smoothstep(.09+.26*lengthMix,.16+.26*lengthMix,abs(frac(along)-.5)));
                float3 deep = float3(.006,.21,.32);
                float foam = 0;
                #if !defined(GTD_WATER_LITE)
                float tone = field(p*1.25);
                deep += float3(.008,.102,.127)*tone;
                rim += (tone-.5)*.064;
                // Broken highlights along the bank, well below ice brightness.
                float width = max(.018,fwidth(rim));
                foam = (1-smoothstep(.008,.008+width,abs(rim-.432))) *
                       smoothstep(.53,.82,field(p*3.1+q*.5));
                #endif
                float shallow = smoothstep(.075,.49,rim);
                float3 water = lerp(deep,float3(.047,.48,.46),shallow);
                water *= 1-.22*smoothstep(.45,.51,rim);
                return lerp(water,float3(.39,.84,.83),.46*shine*(1-shallow)+.44*foam);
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
                if (_Scenery <= .5)
                    return half4(groundColor(i,normal),1);
                half3 light = .62 + .55 * saturate(dot(normal,normalize(float3(-.5,.9,.28))));
                if (_Pilot > .5)
                    light = BoardDiffuse(GetBoardLight(i.world,i.position,normal),normal);
                if (i.tint.a < .1)
                {
                    bool crossing = i.tint.a > .02;
                    float2 p = i.world.xz;
                    half3 color = crossing && _Frozen > .5 ? iceColor(frac(p)) : waterColor(p,crossing);
                    float planned = SAMPLE_TEXTURE2D(_Cells,sampler_Cells,p*_Cells_TexelSize.xy).a;
                    float4 ink = boardInk(p,1,planned);
                    return half4(color*light*(1-ink.a)+ink.rgb,1);
                }
                return half4(i.tint.rgb * light,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
