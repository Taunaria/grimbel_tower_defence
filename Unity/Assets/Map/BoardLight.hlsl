#ifndef GRIMBEL_BOARD_LIGHT
#define GRIMBEL_BOARD_LIGHT

#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
#pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
#pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// Sample the current meshes, including animated characters and rebuilt ground tiles.
struct BoardLight
{
    half3 direction;
    half3 direct;
    half3 sky;
};

BoardLight GetBoardLight(float3 world, float4 pixel, half3 normal)
{
    Light sun = GetMainLight(TransformWorldToShadowCoord(world));
    AmbientOcclusionFactor contact = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(pixel));
    BoardLight light;
    light.direction = sun.direction;
    light.direct = sun.color * sun.shadowAttenuation * contact.directAmbientOcclusion;
    light.sky = lerp(half3(.16,.14,.15), half3(.32,.40,.54), saturate(.5 + .5 * normal.y))
        * contact.indirectAmbientOcclusion;
    return light;
}

half3 BoardDiffuse(BoardLight light, half3 normal)
{
    return light.sky + .68 * light.direct * saturate(dot(normal, light.direction));
}
#endif
