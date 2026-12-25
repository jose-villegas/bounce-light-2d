# Bounce Light 2D

**Lights, soft shadows and bounced colour for Unity 2D scenes seen from above.**

[How it works](Documentation~/how-it-works.md)

| A puzzle board | A village, day to night | How it works |
|---|---|---|
| <img src="Documentation~/images/hero.webp" width="260" alt="Two coloured lights circling through a board of balloons at night"> | <img src="Documentation~/images/village.webp" width="300" alt="The camera travelling over a pixel-art village as day turns to night and lanterns light up"> | <a href="Documentation~/how-it-works.md#local-lights"><img src="Documentation~/images/tune-LocalLights.webp" width="350" alt="Shadow samples swinging toward two circling lights, with the shadow, the bounced colour and the lit board"></a> |

## Lights

| Point | Beam | Colours mix |
|---|---|---|
| <img src="Documentation~/images/point.jpg" width="260" alt="An orange point light"> | <img src="Documentation~/images/beam.jpg" width="260" alt="A blue beam"> | <img src="Documentation~/images/blend.jpg" width="260" alt="An orange and a blue light overlapping"> |

Up to 32 at once, and a sprite reads them all with one or two texture samples.

## Shadows and bounced colour

| Off | On | What it adds |
|---|---|---|
| <img src="Documentation~/images/bounce-off.webp" width="260" alt="Two coloured lights circling balloons on grass, without the bounce light"> | <img src="Documentation~/images/bounce-on.webp" width="260" alt="The same lights with soft shadows and tinted grass that turn with them"> | <img src="Documentation~/images/bounce-alone.webp" width="260" alt="The bounce light alone, on grey"> |

Nearby objects shade and tint each other. The strength is turned up here to show it.

## Sprites that turn with the light

| The sun goes round | A lamp goes by |
|---|---|
| <img src="Documentation~/images/main-light.webp" width="300" alt="Highlights and shadows turning as the main light goes round"> | <img src="Documentation~/images/turning.webp" width="300" alt="Highlights turning toward passing lights"> |

## Mirrors

<img src="Documentation~/images/mirror-ball.jpg" width="400" alt="Two mirror balls on a village path at night, reflecting the ground and the people near them">

The copy of the scene the shadows come from also gives reflections. A Mirror Ball shader comes with it.

## Under the hood

| All the lights | The scene, small | Its shadows | Its colour |
|---|---|---|---|
| <img src="Documentation~/images/how-field.webp" width="180" alt="The light field texture"> | <img src="Documentation~/images/how-scene.webp" width="180" alt="The scene capture"> | <img src="Documentation~/images/how-shadow.webp" width="180" alt="The shadow"> | <img src="Documentation~/images/how-bounce.webp" width="180" alt="The bounced colour"> |

Four small textures, with nothing read back from the frame.
See [Tuning Parameters](Documentation~/how-it-works.md#tuning-parameters) and
[Shadow Sampling](Documentation~/how-it-works.md#shadow-sampling).

## Try it

Add it to `Packages/manifest.json`, then follow [Getting started](Documentation~/getting-started.md):

```json
"com.baiyuandian.bouncelight2d": "https://github.com/jose-villegas/bounce-light-2d.git#v0.3.0"
```

Your sprites take the light in their shader, with one include and one line:

```hlsl
color.rgb *= BL2D_TintAt(worldPosition);
```

**Needs** Unity 6000.3 or newer with URP 2D, Gamma colour, and one orthographic camera.

## Documentation

[Getting started](Documentation~/getting-started.md) ·
[Lights](Documentation~/lights.md) ·
[Shaders](Documentation~/shaders.md) ·
[How it works](Documentation~/how-it-works.md) ·
[Changelog](CHANGELOG.md)

The board is from [BalloonParty](https://github.com/jose-villegas/BalloonParty), the game it was made for. The village is
drawn with [Ninja Adventure](https://pixel-boy.itch.io/ninja-adventure-asset-pack) by Pixel-boy and AAA (CC0). MIT
licence.
