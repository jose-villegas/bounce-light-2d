# How it works

## Contents

- [The light field](#the-light-field)
- [The bounce light](#the-bounce-light)
  - [Tuning Parameters](#tuning-parameters)
    - [Spacing](#spacing) · [Spread](#spread) · [Weights](#weights) · [Resolution](#resolution) · [Strength](#strength) · [Local Lights](#local-lights)
  - [Shadow Sampling](#shadow-sampling)
  - [Tap Positions](#tap-positions)
  - [Mip Level Selection](#mip-level-selection)
  - [Light Accumulation and Compositing](#light-accumulation-and-compositing)
- [Moving Camera](#moving-camera)

## The light field

| Frame | Brightness and direction | Colour |
|---|---|---|
| <img src="images/how-frame.webp" width="240"> | <img src="images/how-field.webp" width="240"> | <img src="images/how-colour.webp" width="240"> |

Two textures let a shader read all local lights in one or two samples. The main light is separate.

`BL2D_FieldSample(worldPosition)` reads `_BL2D_FieldTex`:

| Channel | Meaning | No local light |
|---|---|---|
| **R** | Combined local brightness with a soft ceiling | 0 |
| **G, B** | Local light direction and weight, encoded as $(\mathbf{v}+1)/2$ | 0.5 |
| **A** | Strongest tagged light above 20% of its peak, encoded as $(\mathrm{tag}+1)/16$. Read at the texel centre to avoid blending tags. | 0 |

`_BL2D_FieldColorTex` stores the brightness-weighted colour, premultiplied by the fraction of local light
with its own colour.

The field sums lights with falloff $\max(0,1-d/r)^f$, where $d$ is distance from the light's axis,
$r$ is the local radius and $f$ is `FalloffPower`.

**Weighted Directions** blends the directions to those lights in the same pass, weighted by how much
brightness each contributes. It treats each light as hovering 15% of its radius above the plane. The
projected direction shortens smoothly at the centre of a point light or across a beam's axis. Opposing
lights can cancel even where the field stays bright. The main light fills the remaining weight.

`DirectionResponse` scales the local pull. Turn **Weighted Directions** off to use the previous
brightness gradient pass, which also pulls toward the wider end of a tapered beam. The shadow gather
follows one combined direction per pixel in either mode.

## The bounce light

| Scene capture | Sprite coverage | Shadow | Bounced colour |
|---|---|---|---|
| <img src="images/how-scene.webp" width="180"> | <img src="images/how-cover.jpg" width="180"> | <img src="images/how-shadow.webp" width="180"> | <img src="images/how-bounce.webp" width="180"> |

[SceneCapture](../Runtime/SceneCapture.cs) draws a small copy of the scene into `_BL2D_SceneTex`, also
used for [reflections](shaders.md#reflections). At each point **P**, the [gather shader](../ShaderLibrary/BounceGather.cginc)
takes a series of samples called *taps*:

- **Shadow:** sample sprite coverage (alpha) toward the light.
- **Bounce:** sample colour (RGB) in four directions around **P**.

### Tuning Parameters

Each loop varies one setting on the [same board](images/bounce-on.jpg), lit from the upper left.
Blue squares show bounce taps; orange squares show shadow taps. Size indicates width, darkness indicates weight.
The thumbnails show the shadow and colour before compositing.

<details>
<summary>Compare bounce taps with the package defaults</summary>

The first row shows the [defaults](../Runtime/BounceLightSettings.cs). Each subsequent row changes one setting.

![Halving Reach compresses the spacing. TapStart 2 shifts the row one step. MipSpread 1 widens later taps. Doubling capture density halves each width. Lower TapDecay fades distant taps in place.](images/cone-settings.png)

At 0.75 world units, halving `Reach` replaces tap 4 (mip 1) with tap 8 (mip 2).

</details>

#### Spacing

**`Reach`** controls tap spacing. Wider spacing extends shadows and picks up more distant colours.

![Reach increases from 0.3 to 2.4 world units. The shadow extends across the grass as the tap spacing grows.](images/tune-Reach.webp)

**`TapStart`** shifts all taps by the same number of steps. At 0 the first tap samples **P**.
At 2 the last tap lands one step beyond `Reach`.

![TapStart moves from zero to three steps. All eight centres shift together.](images/tune-TapStart.webp)

#### Spread

**`MipSpread`** widens distant bounce taps, blending more colours. At 0 all bounce taps use mip 0.

![MipSpread increases from zero to 1.33. The blue squares widen and the balloon colours blend.](images/tune-MipSpread.webp)

**`ShadowMipSpread`** softens the far edge of the shadow. At 0 it inherits `MipSpread`.

![ShadowMipSpread increases from 0.01 to 1.33. The shadow softens and the bounce stays fixed.](images/tune-ShadowMipSpread.webp)

#### Weights

**`TapDecay`** sets each tap's weight: $w_n=\mathrm{TapDecay}^{n-1}$. At the default of 0.8,
tap 8 carries about 21% of tap 1's weight. At 1 all taps count equally.

![TapDecay increases from 0.1 to 1. The distant squares darken without moving or growing.](images/tune-TapDecay.webp)

**`SecondaryBounceWeight`** controls the three extra directions. At 0 the shader samples only away
from the light (down and right here). At 1 all four directions count equally.

![SecondaryBounceWeight increases from zero to one. Three more arms appear around the starting point and the colour spreads to both sides.](images/tune-SecondaryBounceWeight.webp)

#### Resolution

**`CaptureTexelsPerUnit`** sets capture density for a [moving camera](getting-started.md#moving-the-camera).
Doubling it halves each mip texel's world width. Fixed cameras use `CaptureDownscale` instead.
`SceneCapture.ResolutionScale` scales both modes.

![Capture density rises from 8 to 48 texels per unit. The footprints shrink and the shadow gains detail.](images/tune-CaptureTexelsPerUnit.webp)

**`GatherDownscale`** reduces the number of points shaded per axis. At 2 the shader processes a quarter
as many points, and the blur covers more ground.

![GatherDownscale steps from 1 to 4. The grid thins from 24 to 6 points per axis and both buffers soften.](images/tune-GatherDownscale.webp)

#### Strength

Both strengths affect only the final overlay.

**`ShadowStrength`** shifts shaded areas toward `ShadowTint`.

![ShadowStrength rises from zero to one. The grass darkens on the lower right of the balloons.](images/tune-ShadowStrength.webp)

**`BounceStrength`** scales the difference between gathered colour and background colour.

![BounceStrength rises from zero to two. The tints intensify while both buffer images stay the same.](images/tune-BounceStrength.webp)

#### Local Lights

Here the settings stay fixed and two local lights circle the board at night. At **P** the shadow taps
swing toward the stronger pull. Shadows fall away from each light, and the bounce picks up its colour.

![An orange and a blue light circle five balloons. The shadow taps, balloon highlights, shadows and bounced colour turn with them.](images/tune-LocalLights.webp)

<details>
<summary>Regenerating the plots and animations</summary>

Unity applies the overlay to the [original frame](images/bounce-off.jpg). The capture uses balloon
silhouettes reconstructed from the 2.4-unit crop against a neutral background.

For visibility, the loops use `Reach` 0.75, `GatherDownscale` 1, `ShadowStrength` 1, a dark blue-grey
`ShadowTint` and `BounceStrength` 0.6. See [BalloonParty](https://github.com/jose-villegas/BalloonParty/blob/main/Docs/gi-light-buffer.md)
for the game's settings. The local lights loop uses the same values, captured in the game.

Run from the package root with Matplotlib, NumPy and Pillow. The loops also need Unity 6 and a graphics device.

```sh
python Documentation~/plot_cones.py
python Documentation~/animate_cones.py "path/to/Unity"
```

</details>

### Shadow Sampling

Each row shows the same [coverage](images/how-cover.jpg) at a different mip level. White is covered,
black is open. The eight taps move right toward the light. Lower rows cover more ground per texel.

![Eight equally spaced shadow taps cross two balloons. Taps 1, 2 and 3 use mips 0, 1 and 2, taps 4–6 use mip 3, and taps 7–8 use mip 4.](images/cone-mips.png)

**Tap 5** sits in a gap between balloons. At mip 0 the gap is black. At mip 3 each texel averages an
$8 \times 8$ patch, so the nearby balloons contribute partial shadow.

Both plots use the [package defaults](../Runtime/BounceLightSettings.cs): 24 capture texels per world
unit and only the main light.

### Tap Positions

The shader reads [light flow](shaders.md#turning-with-the-light) $\mathbf{F}$ once at **P**.
For `Reach` $R$ and `TapStart` $a$, shadow tap $n$ (starting at 1) lands at:

$$
\Delta = \frac{R}{8}, \qquad
d_n = (a+n-1)\Delta, \qquad
\mathbf{P}_n = \mathbf{P} + d_n\mathbf{F}.
$$

With unit flow, $R=1.5$ and $a=1$, each step spans 0.1875 world units (4.5 texels).
Tap 8 reaches 1.5 units. **Mobile** stops at tap 5 (0.9375 units).

Where local lights balance, $\mathbf{F}$ follows the main light. Where the local pull opposes the main
light, $\mathbf{F}$ can shorten, pulling taps closer to **P**. Each tap keeps the same texture coordinates
across all mip levels.

### Mip Level Selection

A cone with half-angle $\theta$ has width $W=2d\tan\theta$ at distance $d$. Doubling the distance
doubles the width, just as moving up one mip doubles the texel width. At $\rho$ texels per world unit:

$$
W = \frac{2^L}{\rho}
\qquad\Longrightarrow\qquad
L = \log_2(\rho W).
$$

The shader uses tap number $n$ and spread $p$ to request a mip level. Changing `Reach` or `TapStart`
moves the taps without changing their levels.

$$
L_n = p\log_2 n, \qquad
W_n = \frac{2^{L_n}}{\rho} = \frac{n^p}{\rho}.
$$

With `TapStart` 1 and unit flow, $d_n=n\Delta$. At $p=1$ the cone has straight sides (dashed),
with $\tan\theta=1/(2\rho\Delta)$. Bounce ($p=0.7$) widens more slowly; shadow ($p=1.33$) widens faster.

![At the same eight distances, shadow width grows to 0.66 world units and bounce width to 0.18. The corresponding requested mip levels reach 3.99 and 2.10.](images/cone-geometry.png)

**Tap 4** requests level 2.66 for shadow and 1.40 for bounce. Bilinear filtering blends texels within
the nearest available mip (**3** and **1**, respectively). Thin objects can still fall between taps.

### Light Accumulation and Compositing

**Shadow** is the [weighted](#weights) average of coverage $A_n$ toward the light, scaled by the
uncovered fraction of **P**. Opaque sprites skip this step.

$$
S = \bigl(1-A(\mathbf{P})\bigr)\frac{\sum_n w_n A_n}{\sum_n w_n}.
$$

**Bounce** averages RGB in four directions, starting away from the light and turning $90^\circ$ each
time. Mobile uses the first two directions.

A $3 \times 3$ blur softens streaks. The [overlay](../ShaderLibrary/BounceOverlay.cginc) combines
shadow and bounce into a tint that multiplies the frame.

## Moving Camera

The capture extends at least `Reach` beyond the view. It moves in multiples of 16 base texels,
keeping mips 0–4 aligned with the world. [BounceLight2D](../Runtime/BounceLight2D.cs) caps both
spreads at $4/3$ so tap 8 stays within mip 4: $(4/3)\log_2 8=4$.

Each camera step refreshes the capture and light field immediately. A cut outside the previous capture
skips shadow and bounce for one frame.
