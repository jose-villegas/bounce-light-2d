# Shaders

## Making a sprite take the light

Include the library, and multiply the sprite's colour by the light at its place in the world:

```hlsl
#include "Packages/com.baiyuandian.bouncelight2d/ShaderLibrary/LightField.cginc"

color.rgb *= BL2D_TintAt(worldPosition);
```

Don't put the `_BL2D_` uniforms in a `Properties` block: a material's own value would hide the global one.

## Turning with the light

<img src="images/turning.webp" width="360">

For highlights and drop shadows that turn or slide with the light, use the **flow**:

```hlsl
float2 flow = BL2D_FlowAtLOD(worldPosition, receiverRadius);
```

A unit direction can flip by 180 degrees where lights oppose each other. The flow shrinks as the directions
cancel, so a highlight can fade through the turn. Use it directly, keeping its length. A positive receiver
radius averages the light over a small disc around the sprite.

For long shadows from distant objects such as clouds, offset the whole shape by `BL2D_MainDirection()`
times the distance. Turning a long offset at every pixel can fold the shape where local lights meet.

## What a shader can ask

| Functions | Give |
|---|---|
| `BL2D_MainDirection()`, `BL2D_MainTint()`, `BL2D_ShadowFade()` | The main light alone |
| `BL2D_DirectionAt`, `BL2D_MagnitudeAt`, `BL2D_TintAt`, `BL2D_ShadowFadeAt` (world position) | The main light with the lights near that point. The `...LOD` versions work in a vertex shader |
| `BL2D_LocalTintAt` (world position) | The nearby lights without the main one |
| `BL2D_FlowAtLOD`, `BL2D_LocalFlowAtLOD` (world position, receiver radius) | A direction that isn't normalized: its length says how sure it is |
| `BL2D_TintMaskedAtLOD`, `BL2D_DirectionMaskedAtLOD` (world position, mask) | The main light alone wherever the strongest tagged light's tag is in the mask, bit *i* for tag *i*, so a lamp can glow without lighting itself. Any other light there is left out with it. Elsewhere, the same as without a mask. `BL2D_TagInMaskAtLOD` says which of the two applies |
| `BL2D_LocalColorAt` (world position) | The nearby lights' blended colour, and the main light's where they have none |
| `BL2D_MainMagnitude()`, `BL2D_FieldUV` (world position) | The main light's intensity, and where a point lies in the field's textures |
| `BL2D_SceneUV` (world position), `BL2D_BallReflection` | Where a point lies in the scene copy, and what a mirror ball shows ([Reflections](#reflections)) |

These functions, the `_BL2D_` uniforms and the hooks below are what to build on; the rest of the library may change.

## Reflections

<img src="images/mirror-ball.jpg" width="360">

`SceneCapture`'s small copy of the scene, with its mipmaps, is there for any shader to read as `_BL2D_SceneTex`.
`BL2D_SceneUV(worldPosition)` says where a point of the world is in it. Its alpha says how much of each pixel a sprite
covers.

The **Bounce Light 2D/Mirror Ball** shader makes a round sprite a mirror, centred on its object's position, so the
sprite's pivot is its middle. For one of your own:

```hlsl
float4 seen = BL2D_BallReflection(worldPosition, ballCentre, ballRadius, reach, wrap);
color.rgb = lerp(color.rgb, seen.rgb, seen.a * strength);
```

`reach` is how far round the ball it sees, in radii, and `wrap` how much it crowds that to the rim. The alpha fades it
where the copy ends, in the middle, where the ball would see itself, and while the copy itself is drawn: a mirror in the
copy can't read it then.

A mirror shows only what the copy has. To give it the ground too, draw the ground into the copy without alpha, as
[Getting started](getting-started.md#3-set-up-the-camera) says.

## Changing the bounce light

To change how the shadows and the colour fall on your scene:

1. Copy `BounceGather.shader` or `BounceOverlay.shader` into your project and give it a name of your own.
2. Change its includes to `Packages/com.baiyuandian.bouncelight2d/ShaderLibrary/...`.
3. Define any of these before the include.
4. Assign the copy in the settings.

| Hook | Says |
|---|---|
| `BL2D_SHADOW_RECEIVED(worldPos)`, in the gather | How much of a shadow lands there, 0 to 1 |
| `BL2D_NEUTRAL_COLOR(worldPos, background)`, in the overlay | The colour the bounce is measured against there: scenery that looks like it gets no tint. By default, what the scene copy shows there where no sprite covers it, and under a sprite the camera's background as the lights there would show it |
| `BL2D_MAX_LIFT(magnitude)`, in the overlay | The most the overlay may multiply the frame by, where that much light falls |

A hook that calls the light's functions needs `LightField.cginc` included before it.

Keep the rest as it is: the gather's two passes in their order, its `BL2D_LOW_QUALITY` keyword, which phones use, and
the overlay's blending.
