// Match the opaque pass exactly when testing the visible surface for PP2.
float _Bend, _Release;
float4 _EarPivot, _EarBend;
float3 KitWorld(float3 p)
{
    float3 world;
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
    world = TransformObjectToWorld(p);
    // Only the two village trees set _Bend. Roots and low branches stay fixed.
    float height = world.y - TransformObjectToWorld(float3(0,0,0)).y;
    world.x += _Bend * smoothstep(.8,2.9,height);
    return world;
}

float3 PilotWorld(float3 p)
{
    float3 world;
    world = TransformObjectToWorld(p);
    // The pilot has rigid ears with no separate bones. Only the two
    // outer tips above the neck follow the nod with a short delay.
    if (_EarBend.w != 0)
    {
        float3 offset = world - _EarPivot.xyz;
        float tip = smoothstep(.19,.32,abs(dot(offset,_EarBend.xyz)));
        world.y -= _EarBend.w * tip * smoothstep(.03,.13,offset.y);
    }
    return world;
}
