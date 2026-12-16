# Bounce Light 2D

Light for URP 2D scenes seen from above: a board, a village, a garden. Two systems that work together or apart:

- The **light field** draws up to 32 point and beam lights into one small texture of brightness, direction and colour.
  Any shader reads all of them with one or two samples, however many there are, so ordinary sprites can take their
  colour and turn their highlights and drop shadows toward them.
- The **bounce light** blurs a small copy of the scene along the light's direction. Objects near each other cast soft
  shadows and tint each other, and the result is laid over the frame with one blended quad.

It uses no compute shaders and reads nothing back from the frame. An unchanged light field costs nothing.

## What it doesn't do

- **The camera must be orthographic and stay still over the world's origin.** The light field is centred there, and the
  bounce light uses the frame before's copy of the scene.
- **It is set up for Gamma colour.**
- **It is not full global illumination.** The main light is a sun high above a flat scene: every shadow has the same
  short reach, set in the settings. An object only shades or tints what lies within that reach, nothing off screen
  counts, and colour bounces once.
- **One lit camera at a time.**

Unity 6000.3 (URP 17.3) or newer. The tests pass there and on 6000.6 (URP 17.6).

## Installing

Add it to the project's `Packages/manifest.json`, pinned to a release tag:

```json
"com.baiyuandian.bouncelight2d": "https://github.com/jose-villegas/bounce-light-2d.git#v0.1.0"
```

## Setting up

1. **Settings.** *Create > Bounce Light 2D > Settings*. Assign its four shaders, or a build leaves them out:
   `FieldAccumulate`, `FieldGradient`, `BounceGather` and `BounceOverlay`, in the package's `Shaders` folder.
2. **The bounce light.** Add `BounceLight2D` to the camera, which adds `SceneCapture` too, and give both the settings.
   - On `SceneCapture`, pick the layers of what should cast a shadow or lend its colour. **Leave out the interface and
     the background.** Whatever the copy finds opaque casts and takes no shadow, so a captured background would be one
     object as large as the screen. To let a ground lend its colour, draw it with a shader that writes no alpha
     (`ColorMask RGB`), and define `BL2D_NEUTRAL_COLOR` below, so it doesn't tint itself.
   - On `BounceLight2D`, pick a sorting layer above the scene and below the interface. The light is drawn on Unity's
     `TransparentFX` layer, so the camera must draw that layer.
3. **The main light.** Call `AmbientLight.Set` once, and again whenever it changes.
4. **The light field.** Create one `LightField`, tick it every frame, and turn lights on in it:

```csharp
using Baiyuandian.BounceLight;
using UnityEngine;

public class SceneLights : MonoBehaviour
{
    [SerializeField] private BounceLightSettings _settings;

    private LightField _field;

    private void Awake()
    {
        AmbientLight.Set(new Vector2(-0.7f, 0.7f), Color.white, 1f);

        _field = new LightField(_settings);
        _field.RegisterLight(new FieldLight(Vector3.zero, radius: 3f, intensity: 2f, new LightTint(Color.red)));
    }

    private void Update()
    {
        var height = Camera.main.orthographicSize * 2f;
        _field.Tick(new Vector2(height * Camera.main.aspect, height), Time.deltaTime, Time.unscaledDeltaTime);
    }

    private void OnDestroy()
    {
        _field.Dispose();
    }
}
```

The lights show on shaders that read them; see *Reading the light in a shader*.

## Contents

| Type | What it is |
|---|---|
| `AmbientLight` | The main light, which falls everywhere: `Set(direction, color, intensity)` gives it to the shaders, and `Intensity` reads it back |
| `FieldLight` | One light you own: `Position`, `EndPosition`, `Radius`, `EndRadius`, `Intensity`, `FalloffPower`, `Tint`. Both ends in one place make a round light. Set apart, or made with `FieldLight.Segment(start, end, ...)`, they make a beam that fades from its axis to its sides, and tapers if the two radii differ |
| `LightTint` | A light's colour, and a tag from 0 to 15 that a shader can leave lights out by. The default has neither: a light in the main light's colour |
| `LightField` | Draws the field. `RegisterLight(light)` turns a light on until you dispose what it returns, `Flash(...)` turns one on for a time, `ClearLights()` turns all off, and `Tick(...)` once a frame does the work. `Dispose()` releases the textures and leaves the shaders the main light alone |
| `SceneCapture` | The small copy of the scene, with mipmaps, and in its alpha how much of each pixel a sprite covers. It is drawn by a second camera, on its own timer, only while something holds it (`Acquire` and `Release`). Any shader can read it as `_BL2D_SceneTex`, for a rough reflection of the screen |
| `BounceLight2D` | Builds the bounce light after each copy, and carries the quad that lays it over the frame |
| `BounceLightSettings` | How all three are drawn: densities, timing, limits, strengths and shaders. Each setting has a tooltip |

To spare a slower device, `LightField` and `SceneCapture` have a `RefreshScale` (how many times longer to wait between
drawings) and `SceneCapture` a `ResolutionScale`. `SetRenderPhase` starts one part of the way to its next drawing, so
that timed effects fall on different frames. `BounceLight2D.ShadowStrengthScale` deepens or lightens the shadows while
the scene runs.

## Lights

**When the field is drawn.** Only when a light was turned on or off or has changed, and no more often than
*Field Frame Interval* allows. That is written as "every Nth frame at 60 frames a second" and counted in seconds, so a
120 Hz screen costs no more. It is unscaled time, so lights still move while the game is paused. A change smaller than
half a texel is skipped too.

**A light is on or off, and doesn't fade by itself.** Fade it by changing `Intensity`. To move a
round light, set both `Position` and `EndPosition`: one alone stretches it into a beam. A flash ends on game time and is drawn at least once, however long the frame was. Lights past the 32nd are left out, in
the order they were turned on, with one warning.

## Reading the light in a shader

```hlsl
#include "Packages/com.baiyuandian.bouncelight2d/ShaderLibrary/LightField.cginc"
```

| Functions | Give |
|---|---|
| `BL2D_MainDirection()`, `BL2D_MainTint()`, `BL2D_ShadowFade()` | The main light alone |
| `BL2D_DirectionAt`, `BL2D_MagnitudeAt`, `BL2D_TintAt`, `BL2D_ShadowFadeAt` (world position) | The main light with the lights near that point. The `...LOD` versions work in a vertex shader |
| `BL2D_LocalTintAt` (world position) | The nearby lights without the main one |
| `BL2D_FlowAtLOD`, `BL2D_LocalFlowAtLOD` (world position, receiver radius) | A direction that isn't normalized: its length says how sure it is |
| `BL2D_TintMaskedAtLOD`, `BL2D_DirectionMaskedAtLOD` (world position, mask) | The main light alone wherever the strongest tagged light's tag is in the mask, bit *i* for tag *i*, so a lamp can glow without lighting itself. Any other light there is left out with it. Elsewhere, the same as without a mask. `BL2D_TagInMaskAtLOD` says which of the two applies |
| `BL2D_LocalColorAt` (world position) | The nearby lights' blended colour, and the main light's where they have none |
| `BL2D_MainMagnitude()`, `BL2D_FieldUV` (world position) | The main light's intensity, and where a point lies in the field's textures |

These functions, the `_BL2D_` uniforms and the hooks below are what to build on; the rest of the library may change.
Until 1.0, so may any of it between minor versions: pin a tag.

The simplest lit sprite multiplies its colour by `BL2D_TintAt(worldPosition)`.

**Use the flow for anything that turns or slides with the light.** Where a light cancels the main one, or passes
straight over a sprite, the direction flips from one texel to the next, and a normalized one snaps round by 180
degrees. The flow shrinks to nothing there, so a shadow or a highlight fades through the middle. With a receiver radius
it averages the field over a small disc, so a light crossing a sprite turns it gradually.

**Don't put the `_BL2D_` uniforms in a `Properties` block.** A material's own value would hide the global one.

## Changing what the bounce light does

`BounceGather.cginc` and `BounceOverlay.cginc` do the work, and the two shaders of those names are nothing but them. To
change how the light falls on your scene:

1. Copy the shader into your project and give it a name of your own.
2. Change its includes to `Packages/com.baiyuandian.bouncelight2d/ShaderLibrary/...`.
3. Define any of these before the include. A hook that calls the light's functions needs `LightField.cginc` included
   before it.
4. Assign the copy in the settings.

| Hook | Says |
|---|---|
| `BL2D_SHADOW_RECEIVED(worldPos)`, in the gather | How much of a shadow lands there, 0 to 1 |
| `BL2D_NEUTRAL_COLOR(worldPos, background)`, in the overlay | The colour the bounce is measured against there: scenery that looks like it gets no tint. By default, the camera's background colour |
| `BL2D_MAX_LIFT(magnitude)`, in the overlay | The most the overlay may multiply the frame by, where that much light falls |

Keep the rest as it is: the gather's two passes in their order, its `BL2D_LOW_QUALITY` keyword, which phones use, and the overlay's
blending. `worldPos` comes from the light field's rectangle, so it needs a running `LightField`.

## The light field's textures

`_BL2D_FieldTex`, in half floats where the device has them. `BL2D_FieldSample(worldPosition)` reads it raw:

| Channel | Meaning | With no light near |
|---|---|---|
| **R** | How much the lights add above the main one, with a soft ceiling. The main light isn't in it, so changing that one never redraws the field | 0 |
| **G, B** | The direction toward the nearest light times how much it counts there, stored as `v * 0.5 + 0.5` | 0.5 |
| **A** | The tag of the strongest light that has one, where it is above 20% of its own peak, as `(tag + 1) / 16`. A tag can't be filtered, so it is read at a texel's centre | 0 |

`_BL2D_FieldColorTex` is smaller, with 8 bits a channel: the lights' own colours, blended by how much each adds and
multiplied by the alpha, which is the share of the added light that has a colour of its own.

Each drawing starts over, in two passes. The first adds up every light, as
`pow(saturate(1 - distance / radius), falloffPower)` from the line between its ends, and its second target holds the
colours. The other works out the direction: the way the brightness rises is the way to the light.

## Tests

List the package under `testables` in the project's manifest, and run the edit-mode tests. They draw on the GPU and
read the pictures back, so they are skipped without a graphics device.

## Licence

MIT; see `LICENSE.md`.
