// Premultiplied grid, hover and construction ink, shared by both render paths.
float4 boardInk(float2 p, float normalY, float planned)
{
    float edge = max(abs(frac(p).x-.5),abs(frac(p).y-.5));
    float gridLine = smoothstep(.5-max(.017,fwidth(edge)),.5,edge);
    float alpha = gridLine*_Grid*.62*smoothstep(.15,.55,normalY);
    float4 ink = float4(.94,.89,.54,1)*alpha;
    if (planned > .1 || all(floor(p) == _Hover))
    {
        float3 tint = planned < .1 ? float3(1,.98,.69) : planned < .4 ?
            float3(1,.28,.06) : planned < .7 ? float3(.35,.99,.33) : float3(.04,.91,1);
        ink = lerp(ink,float4(tint,1),edge > .44 ? 1 : planned < .1 ? .23 :
            .38 + .29*step(.5,frac(5*(p.x+p.y))));
    }
    return ink;
}
