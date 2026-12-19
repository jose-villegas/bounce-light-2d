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
| **G, B** | The direction of increasing brightness, weighted by how much the local lights count there. The shader stores this vector as $(\mathbf{v}+1)/2$ | 0.5 |
| **A** | The tag of the strongest light that has one, where it is above 20% of its own peak, as $(\mathrm{tag}+1)/16$. A tag can't be filtered, so it is read at a texel's centre | 0 |

`_BL2D_FieldColorTex` is smaller, with 8 bits a channel: the lights' own colours, blended by how much each adds and
multiplied by the alpha, which is the share of the added light that has a colour of its own.

The first pass adds up the lights. At distance $d$ from the line between a light's ends, its share of peak
brightness is $\max(0,1-d/r)^f$, where $r$ is the radius there and $f$ is `FalloffPower`. The second pass
finds the direction from the way the combined brightness rises.

## The bounce light

| A small copy of the scene | What covers the ground | The shadow | The colour |
|---|---|---|---|
| <img src="images/how-scene.jpg" width="180"> | <img src="images/how-cover.jpg" width="180"> | <img src="images/how-shadow.jpg" width="180"> | <img src="images/how-bounce.jpg" width="180"> |

Pick a point on the grass beside a balloon. To find its **shadow**, look from that point toward the light.
How much of the view does the balloon block? To find the **bounce**, look around the point. What colours
do the nearby balloons lend the grass?

[SceneCapture](../Runtime/SceneCapture.cs) draws a small copy of the scene. Its alpha holds sprite coverage
and its RGB holds colour. The [gather shader](../ShaderLibrary/BounceGather.cginc) answers both questions by
sampling this copy at a series of points called *taps*. Other shaders can read the same copy as
`_BL2D_SceneTex` for [reflections](shaders.md#reflections).

### Following one shadow through the mipmaps

Start at **P** and walk to the right, toward the light. Each row below shows the **same strip of ground**
at a different mip level, enlarged to line up with the others. White is covered, black is open. The numbered
circles show the order of the taps. Moving right changes where we look; moving down changes how much ground
each texel covers.

![Eight equally spaced shadow taps cross two balloons. Taps 1, 2 and 3 use mips 0, 1 and 2, taps 4–6 use mip 3, and taps 7–8 use mip 4.](images/cone-mips.png)

Look straight up from tap 5. At mip 0 the centre is in the gap between balloons. At mip 3 the same spot
is grey: each texel there averages an $8 \times 8$ patch of the original, so the balloons on either side
still cast some shadow. This is how a sharp edge near a sprite can turn into a soft edge farther away.

The plot uses a reduced copy of the coverage picture above. All three plots start from the
[package defaults](../Runtime/BounceLightSettings.cs), with 24 capture texels per world unit and only the main light.

### Where the taps land

The shader reads the [light flow](shaders.md#turning-with-the-light) once at **P**. Call that vector
$\mathbf{F}$. It points toward the light. For tap $n$, counting from 1, `Reach` $R$ sets the step size
and `TapStart` $a$ sets how many steps out we begin:

$$
\Delta = \frac{R}{8}, \qquad
d_n = (a+n-1)\Delta, \qquad
\mathbf{P}_n = \mathbf{P} + d_n\mathbf{F}.
$$

With the main light alone, $\mathbf{F}$ has length 1. At the defaults, $R=1.5$ and $a=1$, so each step
is 0.1875 world units, or 4.5 capture texels. Tap 4 is halfway out and tap 8 lands at 1.5.
**Mobile builds** take just the first five taps with the same step, ending at 0.9375.

Where a local light opposes the main light, the flow can shrink. That pulls all the centres closer to **P**.
To find a tap in the texture, the shader divides its horizontal and vertical offsets by the capture's world
width and height respectively. The same texture coordinates locate that point on every mip.

### Why the mip level grows logarithmically

Stand at **P** and draw two rays, each at angle $\theta$ to the direction of travel. At distance $d$,
the strip between them is $2d\tan\theta$ wide. Double the distance and the strip doubles in width.
Now look at the mipmaps: going up **one level** doubles the width of a texel. At a capture density
of $\rho$ texels per world unit, the level that matches a strip of width $W$ is therefore

$$
W = \frac{2^L}{\rho}
\qquad\Longrightarrow\qquad
L = \log_2(\rho W).
$$

The shader uses the tap number as a measure of distance. It starts with one capture texel at tap 1
and uses a *spread* $p$ to control how fast the footprint grows. Before the mip chain runs out,
the requested level and its corresponding width are

$$
L_n = p\log_2 n, \qquad
W_n = \frac{2^{L_n}}{\rho} = \frac{n^p}{\rho}.
$$

With `TapStart` at 1 and unit flow, $d_n=n\Delta$. For $p=1$, the width grows in direct proportion
to distance: the straight sides of a cone, with $\tan\theta=1/(2\rho\Delta)$. That's the dashed line below.
The default `MipSpread` of 0.7 makes the colour footprint widen more slowly. The default `ShadowMipSpread`
of 1.33 makes the shadow flare out.

![At the same eight distances, shadow width grows to 0.66 world units and bounce width to 0.18. The corresponding requested mip levels reach 3.99 and 2.10.](images/cone-geometry.png)

Read down a column: the bar is the width implied by the level plotted below it. For example, at tap 4,
$\log_2 4=2$. The shadow requests level 2.66 and the bounce requests 1.40. The capture uses bilinear
filtering: the sampler picks the nearest available mip (**3** and **1** here) and blends neighbouring
texels within it. That's why taps 4, 5 and 6 in the first plot all read mip 3. The shader takes just
one sample per tap, so a thin object can still slip between taps.

### Tuning the march

Each row changes one setting from the first row. The dots are the centres of the bounce taps, the squares
show the widths implied by the requested levels, and darker fills mean more weight.
[Watch the settings change on the board](#watch-the-settings-change).

![Halving Reach compresses the spacing. TapStart 2 shifts the row one step. MipSpread 1 widens later taps. Doubling capture density halves each width. Lower TapDecay fades distant taps in place.](images/cone-settings.png)

- [**Move the centres.**](#spacing) `Reach` stretches the spacing. `TapStart` shifts the whole row: at 0 the first
  tap reads **P** itself; at 2 the last tap lies a step beyond `Reach`. Neither changes the mip requested
  by a given tap. Compare the first two rows at 0.75 world units: halving `Reach` puts tap 8 where tap 4
  was. The same point now contributes colour from mip 2 instead of mip 1.
- [**Widen the samples.**](#spread) Raise `MipSpread` for softer colour or `ShadowMipSpread` for softer shadows.
  A zero `ShadowMipSpread` borrows `MipSpread`. Set both to zero to keep every tap at mip 0.
- [**Change the scale.**](#resolution) Doubling the capture density halves the world width of a mip texel. With a moving
  camera the density starts at `CaptureTexelsPerUnit` times `SceneCapture.ResolutionScale`; a [wide view](getting-started.md#moving-the-camera)
  can lower it. With a fixed camera it comes from the screen resolution, `ResolutionScale`, `CaptureDownscale`
  and the size of the view. `GatherDownscale` changes how many points **P** we shade across the scene.
- [**Change what counts.**](#weights) Each tap has weight $w_n=\mathrm{TapDecay}^{n-1}$. At the default decay of
  0.8, tap 8 counts $0.8^7 \approx 0.21$ times as much as tap 1. Lowering the decay favours nearby
  objects while keeping the same positions and levels.

### From taps to the frame

For the **shadow**, the shader averages coverage $A_n$ toward the light, weighted by $w_n$.
It then scales the result by how much of **P** is open:

$$
S = \bigl(1-A(\mathbf{P})\bigr)\frac{\sum_n w_n A_n}{\sum_n w_n}.
$$

Inside an opaque sprite the shader can skip that march entirely. For the **bounce**, it averages RGB
starting in the opposite direction: a balloon away from the light presents its lit side to **P**.
It also looks a quarter turn, half a turn and three quarters of a turn from that first direction.
`SecondaryBounceWeight` scales the weights of these other directions. Mobile builds keep the first
direction and the first quarter turn.

A second pass averages a $3 \times 3$ neighbourhood of the buffer to soften streaks between taps.
The [overlay](../ShaderLibrary/BounceOverlay.cginc) multiplies the frame by a tint made from the shadow
and the difference between the gathered colour and the local background. `ShadowStrength` and
`BounceStrength` act here, after the march.

### Watch the settings change

Each loop varies one value on the [same patch of grass](images/bounce-on.jpg). Light comes from the
upper left. Follow the shadow below and to the right of the blue balloon, then look at the colour on
the grass between the blue and purple balloons. For this close-up, `Reach` starts at 0.75 world units
and `GatherDownscale` at 1. The overlay is stronger so the changes show up on the grass.

The squares show one march in world units, drawn horizontally for comparison. Blue shows a bounce march,
orange a shadow march. The two small pictures show the buffer before the overlay: white means more
shadow, and RGB shows the gathered colour.

[Spacing](#spacing) · [Spread](#spread) · [Weights](#weights) · [Resolution](#resolution) · [Strength](#strength)

#### Spacing

**`Reach`** — Watch the eight centres move apart. At short reach the shadow hugs the balloon and the
colour still looks like a copy of it. At long reach the taps pick up more of the surrounding grass and
other balloons.

![Reach increases from 0.3 to 2.4 world units. The shadow extends across the grass as the tap spacing grows.](images/tune-Reach.webp)

**`TapStart`** — At zero the first tap sits on **P**. Move it out and the other seven follow at the
same spacing. Watch the dark patch move away from the balloon as the nearest taps pass over its edge.

![TapStart moves from zero to three steps. All eight centres shift together.](images/tune-TapStart.webp)

#### Spread

**`MipSpread`** — Watch the colours meet in the small **Bounce** picture. Wider taps mix the colours
over a larger area. The shadow stays fixed because it has its own spread here.

![MipSpread increases from zero to 1.33. The blue squares widen and the balloon colours blend.](images/tune-MipSpread.webp)

**`ShadowMipSpread`** — Follow the far edge of the shadow. The first tap always reads mip 0, while
the farthest taps can reach mip 4. The loop starts just above zero because zero selects `MipSpread`.
The squares grow smoothly, but the picture changes in steps as taps switch mip levels.

![ShadowMipSpread increases from 0.01 to 1.33. The shadow softens and the bounce stays fixed.](images/tune-ShadowMipSpread.webp)

#### Weights

**`TapDecay`** — At 0.1 the first tap carries almost all the weight. At 1 every tap counts equally.
Watch the distant shadow grow more visible as the shadow near the balloon loses some of its weight.

![TapDecay increases from 0.1 to 1. The distant squares darken without moving or growing.](images/tune-TapDecay.webp)

**`SecondaryBounceWeight`** — At zero the shader only looks down and right. That's why a balloon's
colour appears up and left of it in the buffer. At 1 each of the four directions counts equally.

![SecondaryBounceWeight increases from zero to one. Three more arms appear around the starting point and the colour spreads to both sides.](images/tune-SecondaryBounceWeight.webp)

#### Resolution

**`CaptureTexelsPerUnit`** — Watch the shadow resolve into separate edges as the capture gets finer.
The taps still ask for the same mip levels, but each mip texel now covers less grass.

![Capture density rises from 8 to 48 texels per unit. The footprints shrink and the shadow gains detail.](images/tune-CaptureTexelsPerUnit.webp)

**`GatherDownscale`** — Each dot now represents a starting point **P** in one square world unit.
At 2 there are half as many per axis as at 1. The soften pass still averages nine texels, so it
smooths a larger patch of ground.

![GatherDownscale steps from 1 to 4. The grid thins from 24 to 6 points per axis and both buffers soften.](images/tune-GatherDownscale.webp)

#### Strength

Watch the two small pictures stay still. **`ShadowStrength`** changes how far the grass shifts toward
`ShadowTint` where a shadow falls.

![ShadowStrength rises from zero to one. The grass darkens on the lower right of the balloons.](images/tune-ShadowStrength.webp)

**`BounceStrength`** scales the difference from the background colour. Look for the blue cast on the
grass above the blue balloon and the deeper purple on the balloon beside it.

![BounceStrength rises from zero to two. The tints intensify while both buffer images stay the same.](images/tune-BounceStrength.webp)

<details>
<summary>How the pictures were made</summary>

The Unity Editor runs the package's gather, soften and overlay passes on the
[frame without the overlay](images/bounce-off.jpg). The capture uses the balloon silhouettes reconstructed
from this crop, with a neutral background outside them. The crop spans 2.4 world units.

To make the changes visible at this scale, the loops start from the package defaults with `Reach` at 0.75,
`GatherDownscale` at 1, `ShadowStrength` at 1, a dark blue-grey `ShadowTint` and `BounceStrength` at 0.6.
Each loop overrides only its named setting. [BalloonParty's light buffer](https://github.com/jose-villegas/BalloonParty/blob/main/Docs/gi-light-buffer.md)
shows the game's own settings.

From the package root, with Matplotlib, NumPy and Pillow installed, run `python Documentation~/plot_cones.py`
for the plots or `python Documentation~/animate_cones.py "path/to/Unity"` for the loops. The latter runs
the Unity 6 Editor in a temporary project and needs a graphics device.

</details>

## Moving Camera

The copy, the shadows and the light field each cover the view with a margin at least as wide as `Reach`
(the field covers a rectangle of your own with `Tick(rect, ...)`). As the camera scrolls, the copy moves
in multiples of 16 base texels. That's a whole number of texels at every level through mip 4, so the
averages stay on the same patches of ground.

[BounceLight2D](../Runtime/BounceLight2D.cs) therefore limits both spreads to $4/3$ with a moving camera:
even tap 8 requests at most $(4/3)\log_2 8=4$. Everything is read by its place in the world, so the light
worked out from the previous copy still lines up after the camera has moved.

Each step draws the field and the copy again at once, whatever their intervals. After a cut to somewhere the copy
doesn't cover, the shadows and the bounce are left out for the one frame the new copy takes.

The lighting system reads nothing back from the frame.
