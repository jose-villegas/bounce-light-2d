# Getting started

Needs Unity 6000.3 (URP 17.3) or newer, with the 2D renderer. The tests pass on 6000.3 and 6000.6.

## 1. Install

Add this to the project's `Packages/manifest.json`:

```json
"com.baiyuandian.bouncelight2d": "https://github.com/jose-villegas/bounce-light-2d.git#v0.2.1"
```

Until 1.0, a minor version may change the API: keep the tag.

## 2. Make the settings

*Create > Bounce Light 2D > Settings*. Assign its four shaders, or a build leaves them out: `FieldAccumulate`,
`FieldGradient`, `BounceGather` and `BounceOverlay`, in the package's `Shaders` folder.

Every setting has a tooltip.

## 3. Set up the camera

Add `BounceLight2D` to the camera. It adds `SceneCapture` too. Give both the settings, then pick the layers:

| On | Pick |
|---|---|
| `SceneCapture` | The layers of what should cast a shadow or lend its colour. **Leave out the interface and the background** |
| `BounceLight2D` | A sorting layer above the scene and below the interface |

The light is drawn on Unity's `TransparentFX` layer, so the camera must draw that layer.

<details>
<summary>Why leave out the background, and how to put a ground in the copy anyway</summary>

Whatever the capture finds opaque casts a shadow and takes none, so a captured background would be one object as large
as the screen. To let a ground lend its colour and show in [reflections](shaders.md#reflections), capture its layer and
draw it with a shader that writes no alpha (`ColorMask RGB`): it then casts nothing, and the bounce is measured against
it, so it doesn't tint itself.

</details>

## 4. Turn a light on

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

    // Late, once whatever moves the camera has moved it this frame.
    private void LateUpdate()
    {
        _field.Tick(Camera.main, Time.deltaTime, Time.unscaledDeltaTime);
    }

    private void OnDestroy()
    {
        _field.Dispose();
    }
}
```

The red light shows on shaders that read it: [Shaders](shaders.md) has the one line it takes.

## Moving the camera

The settings' **Moving Camera** is on by default: the light covers a margin round the view, at least as wide as the
**Reach**, in steps that keep it still on the world. Move the camera before `LateUpdate` ends, in `Update` or an earlier
`LateUpdate`: the light is placed then, and a follow camera or Cinemachine's brain that runs later leaves it a frame
behind.

Its copy of the scene has a fixed number of texels to the world unit, the settings' **Capture Texels Per Unit**. Zoomed
in, it is coarser than the screen; zoomed out, it grows, up to 1024 texels a side, past which it halves its texels to
the unit.

For a camera that never scrolls or zooms, not even to shake, switch it off: the textures then cover the view alone, at a
share of the screen's resolution, and cost less. To light a fixed part of the world with a camera that moves inside it,
call `Tick(rect, ...)` instead.

## What it can't do

- **A perspective camera.** It must be orthographic, looking straight down the Z axis.
- **Linear colour.** It is set up for Gamma.
- **Light more than one camera at a time.**
- **Long shadows.** The main light is a sun high above a flat scene. All objects share the same short
  [march](how-it-works.md#where-the-taps-land), regardless of height.
- **Full global illumination.** Colour bounces once. Only objects in the scene capture count, including
  those in the margin around a moving camera's view.
