# How it works

## The light field

| What you see | Brightness and direction | Colour |
|---|---|---|
| <img src="images/how-frame.jpg" width="240"> | <img src="images/how-field.jpg" width="240"> | <img src="images/how-colour.jpg" width="240"> |

Every light is drawn into two small textures. A shader reads them all with one or two samples, however many there are.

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

## The bounce light

| A small copy of the scene | What covers the ground | The shadow | The colour |
|---|---|---|---|
| <img src="images/how-scene.jpg" width="180"> | <img src="images/how-cover.jpg" width="180"> | <img src="images/how-shadow.jpg" width="180"> | <img src="images/how-bounce.jpg" width="180"> |

For each point of a small texture, a shader steps through the copy of the scene. Toward the light, it adds up how much
stands in the way: the shadow. In four directions, or two on phones, it adds up the colours nearby: the bounce. Each
step reads a blurrier level of the copy, so both come out soft. One blended quad then lays the result over the frame.

Any shader can read the copy as `_BL2D_SceneTex`, for [reflections](shaders.md#reflections). It has mipmaps, and its
alpha says how much of each pixel a sprite covers.

## A camera that moves

The copy, the shadows and the light field each cover a rectangle of the world: the view, with a margin round it at
least as wide as the shadows reach (the field covers a rectangle of your own with `Tick(rect, ...)`). The rectangle
moves in steps of 16 texels, so a texel, and the first four levels of the copy's blur, always cover the same patch of
the world, and the light stays still on what it falls on. Everything is read by its place in the world, so the light
worked out from the copy before still lines up after the camera has moved.

Each step draws the field and the copy again at once, whatever their intervals. After a cut to somewhere the copy
doesn't cover, the shadows and the bounce are left out for the one frame the new copy takes.

It uses no compute shaders and reads nothing back from the frame.
