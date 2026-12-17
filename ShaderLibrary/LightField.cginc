#ifndef BL2D_LIGHT_FIELD_INCLUDED
#define BL2D_LIGHT_FIELD_INCLUDED

// The light field, read from any shader. Two layers behind one set of functions:
//
//   * the main light's globals: BL2D_MainDirection() / BL2D_MainTint() / BL2D_ShadowFade();
//   * the *At(worldPos) functions, which add the local lights from the field's texture, and give the main light
//     alone while no field is running (_BL2D_FieldOn < 0.5).
//
// The uniforms are declared here and belong in no Properties block: a material's own value would hide the global.

// Points TOWARD the light, normalized; upper-left (-0.707, 0.707) until something sets it.
float4 _BL2D_MainDirection;

// Colour's alpha says the main light has been set at all (see BL2D_MainTint).
float4 _BL2D_MainColor;
float  _BL2D_MainIntensity;

// The light FIELD: R = LOCAL boost above the ambient (0 at rest — the ambient
// magnitude is the global _BL2D_MainIntensity, added by the helpers below), GB = 0.5-biased toward-light
// direction, A = the tag of the strongest tagged light, encoded (tag+1)/16 (0 = untagged). Bounds
// map world XY → field UV; the on-flag is the fallback switch (0 = field absent, use the flat globals).
sampler2D _BL2D_FieldTex;
float4    _BL2D_FieldMin;   // xy = world-space min corner of the field
float4    _BL2D_FieldSize;  // xy = world-space size of the field
float4    _BL2D_FieldTexel; // xy = 1/width, 1/height — for point-sampling the A tag
float     _BL2D_FieldOn;

// The light-colour map, rendered with the field at a lower resolution: RGB = the coloured local lights'
// colours, blended by how much light each adds here, times A; A = the share of the local light
// that has a colour of its own. Filtered, unlike the tag in the field's A, so a light's colour has no texel edge and
// two coloured lights blend where they meet.
sampler2D _BL2D_FieldColorTex;

// The small copy of the scene SceneCapture draws, with mipmaps: RGB = the scene over the camera's background colour,
// A = how much of the pixel a sprite covers. A rough reflection of the screen reads it.
sampler2D _BL2D_SceneTex;
float4    _BL2D_SceneMin;  // xy = world-space min corner of what it shows
float4    _BL2D_SceneSize; // xy = its world-space size
float     _BL2D_DrawingScene; // 1 while it is being drawn: nothing in it may read it then

// Normalized, toward the light; upper-left until the global is set, as at edit time.
float2 BL2D_MainDirection()
{
    float2 raw = dot(_BL2D_MainDirection.xy, _BL2D_MainDirection.xy) < 1e-4
        ? float2(-0.707, 0.707)
        : _BL2D_MainDirection.xy;
    return normalize(raw);
}

// The light's colour × intensity — multiplies into the authored specular response.
// Neutral (white) when the main light hasn't been set yet, so nothing dims at edit time.
float3 BL2D_MainTint()
{
    return _BL2D_MainColor.a > 0.5
        ? _BL2D_MainColor.rgb * _BL2D_MainIntensity
        : float3(1.0, 1.0, 1.0);
}

// No light, no shadow: the shadow's opacity follows the light's intensity (clamped at the
// authored alpha). Neutral when the main light hasn't been set yet (edit time).
float BL2D_ShadowFade()
{
    return _BL2D_MainColor.a > 0.5 ? saturate(_BL2D_MainIntensity) : 1.0;
}

// World XY → field UV, clamped so anything outside the rectangle it covers reads the edge texel
// rather than wrapping. Guards a zero-size field (before bounds are pushed) to a safe centre.
float2 BL2D_FieldUV(float2 worldPos)
{
    float2 size = max(_BL2D_FieldSize.xy, 1e-4);
    return saturate((worldPos - _BL2D_FieldMin.xy) / size);
}

// World XY → the scene copy's UV, clamped to its edge.
float2 BL2D_SceneUV(float2 worldPos)
{
    return saturate((worldPos - _BL2D_SceneMin.xy) / max(_BL2D_SceneSize.xy, 1e-4));
}

// What a mirror ball shows at a point of it: the scene around the ball, bent round it, as the copy has it. A is how much
// of it there is: 0 past the copy's edge, in the middle, where the ball would see itself, while the copy itself is drawn,
// and with no copy.
//   reach: how far round the ball it sees, in radii
//   wrap:  0 is a flat picture of that, 1 crowds it to the rim as a round mirror does
float4 BL2D_BallReflection(float2 worldPos, float2 center, float radius, float reach, float wrap)
{
    if (_BL2D_DrawingScene > 0.5 || _BL2D_SceneSize.x <= 0.0)
    {
        return 0.0;
    }

    float2 offset = (worldPos - center) / max(radius, 1e-4);
    float r = length(offset);
    float bent = saturate(r / max(sqrt(1.0 - min(r * r, 0.99)), 0.1));
    float away = lerp(r, bent, wrap) * reach;
    float2 seen = center + offset / max(r, 1e-3) * away * radius;

    float2 uv = (seen - _BL2D_SceneMin.xy) / max(_BL2D_SceneSize.xy, 1e-4);
    float2 inside = smoothstep(0.0, 0.02, uv) * smoothstep(0.0, 0.02, 1.0 - uv);
    return float4(tex2Dlod(_BL2D_SceneTex, float4(saturate(uv), 0.0, 0.0)).rgb, inside.x * inside.y * smoothstep(0.8, 1.3, away));
}

// Raw field taps. The LOD variant is for the vertex stage, which can't use gradient-based tex2D (target 3.5).
float4 BL2D_FieldSample(float2 worldPos)
{
    return tex2D(_BL2D_FieldTex, BL2D_FieldUV(worldPos));
}

float4 BL2D_FieldSampleLOD(float2 worldPos)
{
    return tex2Dlod(_BL2D_FieldTex, float4(BL2D_FieldUV(worldPos), 0.0, 0.0));
}

// Decode the toward-light direction from a field tap. The field GB stores (localWeight * localDir), so
// un-biasing gives that vector: its length is how much the LOCAL light captures the direction here
// (0 = none), its direction is the local light's. We blend the global (ambient) direction toward the
// local by that weight — the field carries no ambient, so a rest tap (weight 0) resolves to the global.
float2 BL2D_DecodeDirection(float4 s)
{
    float2 raw = s.gb * 2.0 - 1.0;
    float weight = length(raw);
    if (weight < 1e-4)
    {
        return BL2D_MainDirection();
    }

    return normalize(lerp(BL2D_MainDirection(), raw / weight, saturate(weight)));
}

// Toward-light direction at a world position. Field-aware, with a flat-global fallback when the
// field is off. The LOD variant samples in a vertex stage.
float2 BL2D_DirectionAt(float2 worldPos)
{
    return _BL2D_FieldOn < 0.5
        ? BL2D_MainDirection()
        : BL2D_DecodeDirection(BL2D_FieldSample(worldPos));
}

float2 BL2D_DirectionAtLOD(float2 worldPos)
{
    return _BL2D_FieldOn < 0.5
        ? BL2D_MainDirection()
        : BL2D_DecodeDirection(BL2D_FieldSampleLOD(worldPos));
}

// The LOCAL light's toward-direction ONLY — no ambient/global blend. `weightOut` (0..1) is how strongly
// a local light defines the direction here (0 = none), so a caller can fade an effect in from rest by
// it. Returns a neutral up-vector when there's no local light or the field is off. Vertex-stage (LOD).
float2 BL2D_LocalDirectionAtLOD(float2 worldPos, out float weightOut)
{
    weightOut = 0.0;
    if (_BL2D_FieldOn < 0.5)
    {
        return float2(0.0, 1.0);
    }

    float2 raw = BL2D_FieldSampleLOD(worldPos).gb * 2.0 - 1.0;
    float len = length(raw);
    weightOut = saturate(len);
    return len > 1e-4 ? raw / len : float2(0.0, 1.0);
}

// ---- Flow: magnitude-carrying direction, safe to blend without ever normalizing ----
//
// BL2D_DecodeDirection (above) decodes a direction and re-normalizes it — correct once a local
// light dominates, but that normalize() is exactly why a sprite turned by the light
// can SNAP 180°: when the local and ambient directions oppose enough to cancel, the lerp's input
// passes near the zero vector and normalize() picks an arbitrary side; and since the field's raw GB
// is (weight * localDir), it is itself near-zero and sign-flips the instant a light's peak crosses the
// sample point, which normalize() turns into an instant flip instead of a smooth swing. The functions
// below never normalize: they return a FLOW whose magnitude IS the confidence in its direction (0 = no
// defined direction, reads as "at rest" — not a coin-flip), so a consumer that scales its response by
// that magnitude fades smoothly THROUGH the cancellation instead of
// teleporting across it.

// Shared tap set behind BL2D_FlowAtLOD / BL2D_LocalFlowAtLOD: the field's raw GB decode
// (weight * localDir, un-biased, NOT renormalized), averaged over a receiver disc. receiverRadius <= 0
// is a single anchor tap (point-sample parity with the existing helpers' cost). receiverRadius > 0
// also taps the 4 rim points (+-X, +-Y at receiverRadius WORLD units — offset before the UV mapping,
// so the bounds-to-UV scale the other helpers rely on stays correct even when the field isn't square
// in world space) and averages all 5 raws. Averaging VECTORS (not weights-then-directions) is the
// point: a light sweeping across the disc rotates the net flux continuously instead of flipping the
// instant its peak crosses one texel.
float2 BL2D_RawFlowAtLOD(float2 worldPos, float receiverRadius)
{
    float2 raw = BL2D_FieldSampleLOD(worldPos).gb * 2.0 - 1.0;
    if (receiverRadius <= 1e-4)
    {
        return raw;
    }

    float2 rawPX = tex2Dlod(_BL2D_FieldTex, float4(BL2D_FieldUV(worldPos + float2(receiverRadius, 0.0)), 0.0, 0.0)).gb * 2.0 - 1.0;
    float2 rawNX = tex2Dlod(_BL2D_FieldTex, float4(BL2D_FieldUV(worldPos - float2(receiverRadius, 0.0)), 0.0, 0.0)).gb * 2.0 - 1.0;
    float2 rawPY = tex2Dlod(_BL2D_FieldTex, float4(BL2D_FieldUV(worldPos + float2(0.0, receiverRadius)), 0.0, 0.0)).gb * 2.0 - 1.0;
    float2 rawNY = tex2Dlod(_BL2D_FieldTex, float4(BL2D_FieldUV(worldPos - float2(0.0, receiverRadius)), 0.0, 0.0)).gb * 2.0 - 1.0;
    return (raw + rawPX + rawNX + rawPY + rawNY) * (1.0 / 5.0);
}

// Toward-light FLOW (ambient + local), never normalized. Contract: exactly BL2D_MainDirection() at
// local weight 0; approaches the local direction as weight approaches 1; in between, ambient and local
// combine as VECTORS, so an opposing local light doesn't flip the result — it shrinks toward zero (the
// cancellation dip) and grows out the other side.
// Field-off falls back to the flat ambient direction, matching the other …At helpers.
float2 BL2D_FlowAtLOD(float2 worldPos, float receiverRadius)
{
    if (_BL2D_FieldOn < 0.5)
    {
        return BL2D_MainDirection();
    }

    float2 avgRaw = BL2D_RawFlowAtLOD(worldPos, receiverRadius);
    float w = saturate(length(avgRaw));
    return BL2D_MainDirection() * (1.0 - w) + avgRaw;
}

// The LOCAL-only flow — no ambient term. Its length does the job of
// BL2D_LocalDirectionAtLOD's weightOut (0 = no local light here, growing toward 1 as one nears):
// a caller multiplies its swing by it directly instead of reading a separate weightOut.
// Zero vector when there's no local light or the field is off (atan2 on a zero vector is undefined but
// harmless downstream — that same zero length kills the amplitude that would use its angle).
float2 BL2D_LocalFlowAtLOD(float2 worldPos, float receiverRadius)
{
    if (_BL2D_FieldOn < 0.5)
    {
        return float2(0.0, 0.0);
    }

    return BL2D_RawFlowAtLOD(worldPos, receiverRadius);
}

// The ambient (global) light magnitude — the key light's intensity, 1.0 until it
// is set. This is the baseline the field's local boost adds ON TOP of; the field itself doesn't
// store it (its R channel is the local boost only, 0 at rest).
float BL2D_MainMagnitude()
{
    return _BL2D_MainColor.a > 0.5 ? _BL2D_MainIntensity : 1.0;
}

// Light magnitude ("how much light here") at a world position: the ambient baseline + the field's
// local boost (R). Field-off there is no local boost, so it's just the ambient.
float BL2D_MagnitudeAt(float2 worldPos)
{
    float ambient = BL2D_MainMagnitude();
    return _BL2D_FieldOn < 0.5 ? ambient : ambient + BL2D_FieldSample(worldPos).r;
}

float BL2D_MagnitudeAtLOD(float2 worldPos)
{
    float ambient = BL2D_MainMagnitude();
    return _BL2D_FieldOn < 0.5 ? ambient : ambient + BL2D_FieldSampleLOD(worldPos).r;
}

// The tag (0..15) packed into A as (tag+1)/16, or -1 for none.
float BL2D_DecodeTag(float a)
{
    return a > 0.001 ? min(floor(a * 16.0 + 0.5) - 1.0, 15.0) : -1.0;
}

// The colour of the local light at a field UV: the colours of the lights there, blended by how much light each
// adds, with the key light's colour for whatever share of the local light has none of its own. One filtered tap of
// the colour map. It says nothing of how much light there is: a light's colour holds to its edge, and the caller
// scales it by the field's R.
float3 BL2D_LocalColorAt(float2 fieldUV, float3 keyColor)
{
    float4 colour = tex2D(_BL2D_FieldColorTex, fieldUV);
    return keyColor * (1.0 - colour.a) + colour.rgb;
}

float3 BL2D_LocalColorAtLOD(float2 fieldUV, float3 keyColor)
{
    float4 colour = tex2Dlod(_BL2D_FieldColorTex, float4(fieldUV, 0.0, 0.0));
    return keyColor * (1.0 - colour.a) + colour.rgb;
}

// Boost above the ambient rest at which a light's colour reaches full strength. The colour
// fades in with the SMOOTH local magnitude, so a light's colour edge is as soft as its brightness
// falloff (R and the colour map are both bilinear).
#define BL2D_COLOR_RAMP 1.0

// Light colour × magnitude at a world position. Near a coloured light it blends from the key light toward that
// light's colour by how far the local magnitude sits above the ambient rest, so the colour's edge is soft.
// With no coloured light, or no field, it is the key light unchanged.
float3 BL2D_TintAt(float2 worldPos)
{
    float3 keyColor = _BL2D_MainColor.a > 0.5 ? _BL2D_MainColor.rgb : float3(1.0, 1.0, 1.0);
    float ambient = BL2D_MainMagnitude();
    if (_BL2D_FieldOn < 0.5)
    {
        return keyColor * ambient;
    }

    float local = BL2D_FieldSample(worldPos).r;
    float colorAmount = saturate(local / BL2D_COLOR_RAMP);
    float3 localColor = BL2D_LocalColorAt(BL2D_FieldUV(worldPos), keyColor);
    return lerp(keyColor, localColor, colorAmount) * (ambient + local);
}

float3 BL2D_TintAtLOD(float2 worldPos)
{
    float3 keyColor = _BL2D_MainColor.a > 0.5 ? _BL2D_MainColor.rgb : float3(1.0, 1.0, 1.0);
    float ambient = BL2D_MainMagnitude();
    if (_BL2D_FieldOn < 0.5)
    {
        return keyColor * ambient;
    }

    float local = BL2D_FieldSampleLOD(worldPos).r;
    float colorAmount = saturate(local / BL2D_COLOR_RAMP);
    float3 localColor = BL2D_LocalColorAtLOD(BL2D_FieldUV(worldPos), keyColor);
    return lerp(keyColor, localColor, colorAmount) * (ambient + local);
}

// The LOCAL field-light contribution at a world position — nearby point/area lights only, with NO
// ambient baseline: the light colour × how far the magnitude sits ABOVE the ambient rest. Zero at rest
// and when the field is off, so a consumer using this reacts only to local lights, never the global one.
float3 BL2D_LocalTintAt(float2 worldPos)
{
    if (_BL2D_FieldOn < 0.5)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float local = BL2D_FieldSample(worldPos).r;
    float3 keyColor = _BL2D_MainColor.a > 0.5 ? _BL2D_MainColor.rgb : float3(1.0, 1.0, 1.0);
    return BL2D_LocalColorAt(BL2D_FieldUV(worldPos), keyColor) * local;
}

float3 BL2D_LocalTintAtLOD(float2 worldPos)
{
    if (_BL2D_FieldOn < 0.5)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float local = BL2D_FieldSampleLOD(worldPos).r;
    float3 keyColor = _BL2D_MainColor.a > 0.5 ? _BL2D_MainColor.rgb : float3(1.0, 1.0, 1.0);
    return BL2D_LocalColorAtLOD(BL2D_FieldUV(worldPos), keyColor) * local;
}

// No light, no shadow, at a world position — same clamp as BL2D_ShadowFade(), scaled by the
// local magnitude once the field is live (the fallback comes free from BL2D_MagnitudeAt's
// own field-off branch, so this needs no separate _BL2D_FieldOn check).
float BL2D_ShadowFadeAt(float2 worldPos)
{
    return _BL2D_MainColor.a > 0.5 ? saturate(BL2D_MagnitudeAt(worldPos)) : 1.0;
}

float BL2D_ShadowFadeAtLOD(float2 worldPos)
{
    return _BL2D_MainColor.a > 0.5 ? saturate(BL2D_MagnitudeAtLOD(worldPos)) : 1.0;
}

// ---- Leaving lights out by tag ----
//
// A receiver can ignore the lights of some tags by passing a MASK of them (bit i = tag i). Where the strongest
// tagged light carries one of them, its local light is dropped and only the main light remains: an emitter can
// refuse its own light (glow, not be lit) and still take every other. Mask 0 (or no field) leaves nothing out.

// True when the strongest tagged light here has its tag's bit set in `excludeMask`. The bit test is float math,
// for shader models without integers: 16 tags fit a float exactly.
bool BL2D_TagInMaskAtLOD(float2 worldPos, float excludeMask)
{
    if (_BL2D_FieldOn < 0.5 || excludeMask < 0.5)
    {
        return false;
    }

    // Point-sample A at the nearest texel CENTRE — never a bilinear tap: an interpolated (tag+1)/16
    // between two lights decodes to a third, unrelated tag.
    float2 texel = _BL2D_FieldTexel.xy;
    float2 centre = (floor(BL2D_FieldUV(worldPos) / texel) + 0.5) * texel;
    float tag = BL2D_DecodeTag(tex2Dlod(_BL2D_FieldTex, float4(centre, 0.0, 0.0)).a);
    if (tag < 0.0)
    {
        return false;
    }

    return fmod(floor(excludeMask / exp2(tag)), 2.0) >= 0.5;
}

// The tint without the masked-out lights: the main light's alone where one of them is strongest.
float3 BL2D_TintMaskedAtLOD(float2 worldPos, float excludeMask)
{
    if (BL2D_TagInMaskAtLOD(worldPos, excludeMask))
    {
        float3 keyColor = _BL2D_MainColor.a > 0.5 ? _BL2D_MainColor.rgb : float3(1.0, 1.0, 1.0);
        return keyColor * BL2D_MainMagnitude();
    }

    return BL2D_TintAtLOD(worldPos);
}

// Direction counterpart: masked-out tag -> the ambient/global direction, no local pull.
float2 BL2D_DirectionMaskedAtLOD(float2 worldPos, float excludeMask)
{
    return BL2D_TagInMaskAtLOD(worldPos, excludeMask)
        ? BL2D_MainDirection()
        : BL2D_DirectionAtLOD(worldPos);
}

#endif // BL2D_LIGHT_FIELD_INCLUDED
