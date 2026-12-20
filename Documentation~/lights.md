# Lights

| A point light | A beam | Two colours meeting |
|---|---|---|
| <img src="images/point.jpg" width="260"> | <img src="images/beam.jpg" width="260"> | <img src="images/blend.jpg" width="260"> |

## Point lights and beams

```csharp
var lamp = new FieldLight(position, radius: 3f, intensity: 2f, new LightTint(Color.red));
var beam = FieldLight.Segment(start, end, radius: 0.5f);

var on = field.RegisterLight(lamp);   // on
on.Dispose();                         // off

field.ClearLights();                  // all off
```

Change a light's properties while it is on and it follows.

| To | Do |
|---|---|
| Move a point light | Set both `Position` and `EndPosition`: one alone stretches it into a beam |
| Taper a beam | Give `Radius` and `EndRadius` different values |
| Fade a light | Animate `Intensity`: a light doesn't fade by itself |
| Tighten the falloff | Raise `FalloffPower` |
| Light something for a moment | `field.Flash(...)`. It ends on game time, and is drawn at least once |
| Stop a lamp lighting itself | Give its `LightTint` a tag, 0 to 15, and [leave the tag out in the shader](shaders.md#what-a-shader-can-ask) |

A `LightTint` without a colour takes the main light's. Up to 32 lights are drawn; later ones are left out, with one
warning.

## The main light

<img src="images/main-light.webp" width="360">

```csharp
AmbientLight.Set(directionToLight, color, intensity);
```

It falls everywhere. Call it once, and again whenever it changes: changing it never redraws the light field.

## When things are drawn

| | Drawn |
|---|---|
| **Light field** | When a light changes, is turned on or off, or `WeightedDirections` or `DirectionResponse` changes. Moves smaller than half a texel are skipped. A camera step (about two-thirds of a unit at the default density) draws it at once. It runs on unscaled time, so lights still move while the game is paused |
| **Scene capture and bounce light** | On a timer of their own |

Intervals are written as "every Nth frame at 60 frames a second" and counted in seconds, so a 120 Hz screen costs no
more.

| To | Use |
|---|---|
| Spare a slower device | `RefreshScale` on `LightField` and `SceneCapture` (how many times longer to wait), `ResolutionScale` on `SceneCapture` |
| Keep timed effects on different frames | `SetRenderPhase`, which starts one part of the way to its next drawing |
| Deepen or lighten shadows while the scene runs | `BounceLight2D.ShadowStrengthScale` |

## The types

| Type | What it is |
|---|---|
| `AmbientLight` | The main light |
| `FieldLight` | One light you own |
| `LightTint` | A light's colour and tag |
| `LightField` | Draws the lights. Call `Tick(camera, ...)` once a frame, after the camera has moved, and `Dispose()` at the end. `Tick(rect, ...)` covers a rectangle of the world you choose instead |
| `SceneCapture` | The small copy of the scene. It is drawn only while something holds it (`Acquire` and `Release`) |
| `BounceLight2D` | The shadows and the colour between objects |
| `BounceLightSettings` | Sizes, timing, strengths and shaders |
