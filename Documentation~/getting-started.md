# Getting started

Needs Unity 6000.3 (URP 17.3) or newer, with the 2D renderer. The tests pass on 6000.3 and 6000.6.

## 1. Install

Add this to the project's `Packages/manifest.json`:

```json
"com.baiyuandian.bouncelight2d": "https://github.com/jose-villegas/bounce-light-2d.git#v0.1.0"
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
<summary>Why leave out the background, and how to let a ground lend its colour</summary>

Whatever the capture finds opaque casts a shadow and takes none, so a captured background would be one object as large
as the screen. To let a ground lend its colour, draw it with a shader that writes no alpha (`ColorMask RGB`), and define
[`BL2D_NEUTRAL_COLOR`](shaders.md#changing-the-bounce-light), so it doesn't tint itself.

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

The red light shows on shaders that read it: [Shaders](shaders.md) has the one line it takes.

## What it can't do

- **Move the camera.** It must be orthographic and stay still over the world's origin.
- **Linear colour.** It is set up for Gamma.
- **Light more than one camera at a time.**
- **Long shadows.** The main light is a sun high above a flat scene. Every shadow has the same short reach, set in the
  settings, and an object only shades or tints what lies within it.
- **Full global illumination.** Colour bounces once, and nothing off screen counts.
