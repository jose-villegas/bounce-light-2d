#ifndef BL2D_BOUNCE_OVERLAY_INCLUDED
#define BL2D_BOUNCE_OVERLAY_INCLUDED

// Lays the bounce light's buffer (alpha = shadow, rgb = bounced colour) over the frame, with a quad the size of the
// view drawn above the lit scene. Not a post effect: the blend multiplies the frame in place (2 * src * dst, so 0.5
// leaves it as it is) and reads nothing back, which a tile GPU would stall on. The light field's brightness at each
// pixel scales both the shadow and the bounce.
//
// Two hooks, defined before this include:
//   BL2D_NEUTRAL_COLOR(worldPos, background)  the colour the bounce is measured against there: scenery that
//     looks like it gets no tint. Without it, what the scene copy shows there where no sprite covers it: a ground
//     drawn into the copy without alpha, or else the camera's background colour.
//   BL2D_MAX_LIFT(magnitude)  the most the overlay may multiply the frame by, where that much light falls.
//     Without it, no limit but the target's own.

#include "UnityCG.cginc"
#include "LightField.cginc"

sampler2D _LightTex;
float4 _LightMin;  // xy = world-space min corner of what the buffer covers
float4 _LightSize; // xy = its world-space size
fixed4 _ShadowTint;
float  _ShadowStrength;
float  _BounceStrength;
float  _MagnitudeRef;
fixed4 _AmbientColor;

struct BounceOverlayInput
{
    float4 vertex   : POSITION;
};

struct BounceOverlayVaryings
{
    float4 vertex   : SV_POSITION;
    float2 worldPos : TEXCOORD0;
};

BounceOverlayVaryings BounceOverlayVert(BounceOverlayInput IN)
{
    BounceOverlayVaryings OUT;
    OUT.vertex = UnityObjectToClipPos(IN.vertex);
    OUT.worldPos = mul(unity_ObjectToWorld, float4(IN.vertex.xyz, 1.0)).xy;
    return OUT;
}

fixed4 BounceOverlayFrag(BounceOverlayVaryings IN) : SV_Target
{
    // Both textures are read by where this pixel is in the world, not on the screen: the buffer was made from a copy
    // of the frame before, and the camera may have moved since.
    float2 worldPos = IN.worldPos;
    fixed4 gathered = tex2D(_LightTex, (worldPos - _LightMin.xy) / max(_LightSize.xy, 1e-4));

    // Local light magnitude from the field at this fragment's world position. Field-off the helper returns
    // the flat global intensity everywhere. The strengths come without the light's
    // intensity: it is applied here, at each pixel.
    float magnitude = BL2D_MagnitudeAt(worldPos);

    // Shadow scales by RELATIVE magnitude (local / reference): field-off this is
    // forced to 1 so the authored shadow strength is untouched,
    // while field-on a brighter patch deepens the shadow and a dim one lifts it.
    float relative = _BL2D_FieldOn < 0.5 ? 1.0 : (magnitude / _MagnitudeRef);
    float shadow = saturate(gathered.a * _ShadowStrength * relative);
    fixed3 shadowTint = lerp(fixed3(1, 1, 1), _ShadowTint.rgb, shadow);

    // Bounce is the scene color down-light measured against the ambient sky:
    // flat sky (bounce == ambient) contributes zero, a bright sprite pushes
    // positive (brightens neighbours in its hue), a dark/black sprite pushes
    // negative (absorbs — darkens neighbours). 0.5 * tint is blend-neutral.
    // Scaled by the ABSOLUTE local magnitude: field-off that equals the global intensity.
    #ifdef BL2D_NEUTRAL_COLOR
        fixed3 ambient = BL2D_NEUTRAL_COLOR(worldPos, _AmbientColor.rgb);
    #else
        // Under a sprite, the background as the lights there would show it: the copy is drawn lit, and against the
        // unlit background a lamp's light would be counted again as bounce.
        fixed4 here = tex2D(_BL2D_SceneTex, BL2D_SceneUV(worldPos));
        float3 key = _BL2D_MainColor.a > 0.5 ? _BL2D_MainColor.rgb : float3(1.0, 1.0, 1.0);
        fixed3 litBackground = _AmbientColor.rgb * BL2D_TintAt(worldPos) / max(key * BL2D_MainMagnitude(), 1e-3);
        fixed3 ambient = lerp(here.rgb, litBackground, here.a);
    #endif
    fixed3 bounce = (gathered.rgb - ambient) * _BounceStrength * magnitude;
    fixed3 color = shadowTint * 0.5 + bounce;

    #ifdef BL2D_MAX_LIFT
        color = min(color, 0.5 * BL2D_MAX_LIFT(magnitude));
    #endif

    return fixed4(color, 1.0);
}

#endif
