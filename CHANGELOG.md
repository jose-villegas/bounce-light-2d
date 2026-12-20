# Changelog

## 0.3.0

- **Weighted Directions** is on by default, including for existing settings. It softens turns at light
  centres and between overlapping lights. Brightness, colour, tags and the shader functions are unchanged.
- The field now draws directions in the same pass as brightness. Turn **Weighted Directions** off to restore
  the gradient pass from 0.2.1. Custom accumulate shaders without the new keyword keep using that pass.
- Changing `DirectionResponse` redraws the field even when the lights stand still.
- Resizing or disposing the field and the bounce light releases the active render target safely.

## 0.2.1

- Under a sprite, the bounce is measured against the background as the lights there would show it, so a pale sprite
  near a lamp no longer flares with the lamp's light counted a second time.

## 0.2.0

- The camera can move: scroll, zoom and roll. The settings' Moving Camera is on by default.
- Lights that don't reach the view take no place among the 32.
- Reflections: `BL2D_BallReflection` and the Mirror Ball shader.

### Changes to existing projects

- `LightField.Tick` takes the camera, or a rectangle of the world, instead of a size centred on the origin.
- Settings made with 0.1.0 have Moving Camera on when they are next loaded. Switch it off to keep 0.1.0's textures and
  cost for a camera that never moves.
- The light is read by its place in the world, so a camera that shakes or zooms moves the light with the world, where
  0.1.0 kept it on the screen.
- The bounce is measured against what the scene copy shows where nothing covers it, so a ground drawn into the copy
  without alpha no longer tints itself. Anything else drawn into the copy without alpha, such as an additive sprite, is
  measured against in the same way.
- The default Shadow Mip Spread is 1.33.

## 0.1.0

The first version: the light field, the bounce light and the scene capture, for a camera that stays still over the
world's origin, in projects that use Gamma colour.
