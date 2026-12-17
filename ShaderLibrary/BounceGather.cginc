#ifndef BL2D_BOUNCE_GATHER_INCLUDED
#define BL2D_BOUNCE_GATHER_INCLUDED

// Builds the bounce light's buffer from a small copy of the scene, with mipmaps and with how much of each pixel a
// sprite covers in its alpha (the copy clears with alpha 0). The result's alpha is how much shadow falls there and
// its colour what the surroundings bounce onto it.
//
// BounceGatherFrag marches from each pixel, every step further and into a blurrier mip, in directions set by the
// light field at that pixel, so a local light bends them around itself:
//   SHADOW: one direction, toward the light, looking for what stands in its way. Skipped inside a sprite, which
//     takes no shadow from here.
//   BOUNCE: 4 directions a quarter turn apart, taking in the colour seen that way. The one the light shines along
//     weighs 1, the others _SecondaryWeight.
// BounceSoftenFrag then blurs the marks of the single steps away with a 3x3 box.
//
// A hook, defined before this include:
//   BL2D_SHADOW_RECEIVED(worldPos)  how much of the shadow lands there, 0 to 1. Without it, all of it.

#include "UnityCG.cginc"
#include "LightField.cginc"

#ifdef BL2D_LOW_QUALITY
    #define BL2D_TAPS 5
    #define BL2D_BOUNCE_DIRS 2
#else
    #define BL2D_TAPS 8
    #define BL2D_BOUNCE_DIRS 4
#endif

sampler2D _MainTex;
float4 _MainTex_TexelSize;
float4 _LightMin;  // xy = world-space min corner of what the copy shows
float4 _LightSize; // xy = its world-space size
half   _TapStepScale;
half   _TapAspect;
half   _SideAspect; // the copy's aspect, or 1 to turn the sideways bounce on the screen instead of in the world
half   _TapDecay;
half   _TapStart;
// _MipSpread/_ShadowMipSpread stay float — they feed log2/lod.
float  _MipSpread;
float  _ShadowMipSpread;
half   _SecondaryWeight;

fixed4 BounceGatherFrag(v2f_img IN) : SV_Target
{
    // Coverage at this pixel — casters have ~1, open ground/sky ~0.
    half ownCoverage = tex2Dlod(_MainTex, float4(IN.uv, 0, 0)).a;

    // Per-fragment march direction from the light field, as non-normalizing FLOW rather
    // than BL2D_DirectionAt: the normalized decode snaps ~180° where a local light
    // cancels the ambient or its peak crosses the sample, and the single-direction shadow
    // march below turns that snap into a hard border around each mapped light. Flow shrinks
    // toward 0 at a cancellation (the step shrinks, so the shadow fades THROUGH rest instead
    // of flipping); its length is exactly 1 at rest / field-off, leaving those unchanged.
    float2 worldPos = _LightMin.xy + IN.uv * _LightSize.xy;
    float2 downLight = -BL2D_FlowAtLOD(worldPos, 0.0);
    float2 stepBase = float2(downLight.x / _TapAspect, downLight.y) * _TapStepScale;

    // The last mip there is.
    float maxMip = log2(max(_MainTex_TexelSize.z, _MainTex_TexelSize.w));

    // --- Shadow: single direction (toward the light) ---
    // Skipped entirely inside sprites (ownCoverage ~= 1): the result is multiplied
    // by (1 - ownCoverage) below anyway, so the 8 taps would just compute a value
    // that gets zeroed. The branch is spatially coherent (whole sprite interiors on
    // a busy screen), so it's cheap on mobile. The 0.999 threshold bounds the skipped
    // contribution to <= 0.001 — below what the ARGB32 buffer resolves.
    float shadow = 0;

    [branch]
    if (ownCoverage < 0.999)
    {
        half shadowAcc = 0;
        half shadowWeightSum = 0;

        [unroll]
        for (int s = 0; s < BL2D_TAPS; s++)
        {
            // offset stays float: it scales a UV step below.
            float offset = _TapStart + s;
            half w = pow(_TapDecay, s);
            float shadowMip = min(_ShadowMipSpread * log2(1.0 + (float)s), maxMip);
            half4 occluder = tex2Dlod(_MainTex, float4(IN.uv - stepBase * offset, 0, shadowMip));
            shadowAcc += occluder.a * w;
            shadowWeightSum += w;
        }

        shadow = (shadowAcc / shadowWeightSum) * (1.0 - ownCoverage);

        #ifdef BL2D_SHADOW_RECEIVED
            shadow *= BL2D_SHADOW_RECEIVED(worldPos);
        #endif
    }

    // --- Bounce: BL2D_BOUNCE_DIRS directions (primary + secondary at 90° spacing) ---
    half sideAspect = _SideAspect > 0.0 ? _SideAspect : 1.0;
    float2 side = float2(-stepBase.y / sideAspect, stepBase.x * sideAspect);
    half2 dirs[4] = {
        stepBase,                                // 0°   (primary, down-light)
        side,                                    // +90°
        -stepBase,                               // 180° (up-light)
        -side                                    // -90°
    };
    half dirWeights[4] = { 1.0, _SecondaryWeight, _SecondaryWeight, _SecondaryWeight };

    half3 bounceAcc = 0;
    half  bounceWeightSum = 0;

    [unroll]
    for (int d = 0; d < BL2D_BOUNCE_DIRS; d++)
    {
        half dw = dirWeights[d];
        if (dw < 0.001) continue;

        [unroll]
        for (int t = 0; t < BL2D_TAPS; t++)
        {
            // offset stays float: it scales a UV step below.
            float offset = _TapStart + t;
            half w = pow(_TapDecay, t) * dw;
            float mip = min(_MipSpread * log2(1.0 + (float)t), maxMip);
            half4 lit = tex2Dlod(_MainTex, float4(IN.uv + (float2)dirs[d] * offset, 0, mip));
            bounceAcc += lit.rgb * w;
            bounceWeightSum += w;
        }
    }

    return float4(bounceAcc / bounceWeightSum, shadow);
}

fixed4 BounceSoftenFrag(v2f_img IN) : SV_Target
{
    float2 texel = _MainTex_TexelSize.xy;
    float4 acc = 0;

    [unroll]
    for (int y = -1; y <= 1; y++)
    {
        [unroll]
        for (int x = -1; x <= 1; x++)
        {
            acc += tex2D(_MainTex, IN.uv + texel * float2(x, y));
        }
    }

    return acc / 9.0;
}

#endif
