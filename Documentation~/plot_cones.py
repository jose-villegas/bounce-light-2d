"""Rebuild the cone plots with Python, Matplotlib, NumPy and Pillow."""

from pathlib import Path

import numpy as np
from matplotlib.figure import Figure
from matplotlib.patches import Rectangle
from PIL import Image

IMAGES = Path(__file__).parent / "images"
INK, MUTED, GRID = "#192f44", "#465d71", "#dce4ec"
SHADOW, BOUNCE = "#a4470b", "#006893"

# BounceLightSettings defaults, unit flow and a full eight-tap march.
REACH, START, DENSITY, DECAY = 1.5, 1, 24, 0.8
SHADOW_SPREAD, BOUNCE_SPREAD = 1.33, 0.7
TAPS = np.arange(8)
STEP = REACH / 8
DISTANCE = (START + TAPS) * STEP


def save(fig, name):
    fig.savefig(IMAGES / f"cone-{name}.png", dpi=180, metadata={"Software": None})


def distance_axis(ax):
    ticks = np.arange(0, 9, 2) * STEP
    ax.set_xticks(ticks, [f"{d:g}" for d in ticks])
    ax.tick_params(length=0, pad=6, colors=MUTED, labelsize=12)
    ax.set_xlabel("Distance from the starting point (world units)", color=INK, fontsize=12, labelpad=9)
    ax.set_yticks([])
    ax.spines[:].set_visible(False)


def geometry():
    fig = Figure(figsize=(10, 7.5))
    cone = fig.add_axes([0.08, 0.5, 0.9, 0.44])
    lod = fig.add_axes([0.08, 0.12, 0.9, 0.30])
    for ax in (cone, lod):
        ax.set_xlim(-0.04, 1.94)
        for d in DISTANCE:
            ax.axvline(d, color=GRID, lw=1, zorder=0)
    cone.set_aspect("equal")
    cone.set_ylim(-0.36, 0.36)
    cone.axis("off")
    cone.set_title("Width across the march", loc="left", color=INK, weight="bold", fontsize=14)
    cone.plot([0, REACH], [0, 0], color=MUTED, lw=1)
    cone.plot(0, 0, "o", color=INK, ms=7)
    cone.text(0, -0.07, "P", ha="center", color=INK, fontsize=12)
    distance_axis(lod)
    lod.set_title("Requested mip level", loc="left", color=INK, weight="bold", fontsize=14)
    lod.set_ylim(-0.2, 4.2)
    lod.set_yticks(range(5))
    lod.grid(axis="y", color=GRID)
    lod.set_axisbelow(True)

    # A spread of one gives a constant angle. Show it as a reference between
    # the two curves, using the same distance and width scales.
    for sign in (-1, 1):
        cone.plot([0, REACH], [0, sign * 8 / (2 * DENSITY)], "--", color=MUTED, lw=1.5)
    cone.text(1.54, 4 / DENSITY, "0.33 units", color=MUTED, fontsize=12, va="center")
    lod.plot(DISTANCE, np.log2(TAPS + 1), "--", color=MUTED, lw=1.5)
    lod.text(1.54, 3, "Spread 1   3.00", color=MUTED, va="center", fontsize=12)

    for label, p, color in [("Shadow", SHADOW_SPREAD, SHADOW), ("Bounce", BOUNCE_SPREAD, BOUNCE)]:
        # Show the continuous scale implied by the LOD, before mip selection.
        n = np.linspace(0, 8, 201)
        radius = n**p / (2 * DENSITY)
        cone.fill_between(n * STEP, -radius, radius, color=color, alpha=0.15)
        half_width = (TAPS + 1)**p / (2 * DENSITY)
        cone.vlines(DISTANCE, -half_width, half_width, color=color, lw=3)
        cone.text(1.54, half_width[-1], f"{2 * half_width[-1]:.2f} units", color=color, fontsize=12, va="center")
        levels = p * np.log2(TAPS + 1)
        lod.plot(DISTANCE, levels, "o-", color=color, lw=2, ms=7)
        lod.text(1.54, levels[-1], f"{label}  {levels[-1]:.2f}", color=color, va="center", fontsize=12, weight="bold")
    cone.plot(DISTANCE, np.zeros(8), "o", color=INK, mec="white", ms=6)
    save(fig, "geometry")


def mip_walk():
    # Model a 64 x 48 capture using the existing coverage picture. Enlarge each
    # level with bilinear filtering and show the same horizontal slice of each.
    base = Image.open(IMAGES / "how-cover.jpg").convert("L").crop((0, 0, 512, 384))
    base = base.resize((64, 48), Image.Resampling.BOX)
    fig = Figure(figsize=(10, 5.35))
    ax = fig.add_axes([0.16, 0.17, 0.81, 0.80])
    distance_axis(ax)
    left, right = -4 / DENSITY, 44 / DENSITY
    ax.set_xlim(left, right)
    ax.set_ylim(4.5, -0.5)
    for m in range(5):
        side = 2**m
        mip = base.resize((64 // side, 48 // side), Image.Resampling.BOX)
        strip = mip.resize((1024, 768), Image.Resampling.BILINEAR).crop((0, 456, 768, 552))
        ax.imshow(strip, cmap="gray", vmin=0, vmax=255, aspect="auto",
                  extent=(left, right, m + 0.47, m - 0.47))
        ax.text(-0.23, m - 0.08, f"Mip {m}", ha="right", fontsize=13, color=INK, weight="bold")
        ax.text(-0.23, m + 0.24, f"{side} × {side}", ha="right", fontsize=12, color=MUTED)

    levels = np.rint(SHADOW_SPREAD * np.log2(TAPS + 1))
    ax.plot(np.r_[0, DISTANCE], np.r_[0, levels], color="#ffbe56", lw=2.5)
    for x, y, label in zip(np.r_[0, DISTANCE], np.r_[0, levels], ["P", *(TAPS + 1)]):
        ax.text(x, y, label, ha="center", va="center", color="white", fontsize=12, weight="bold",
                bbox=dict(boxstyle="circle,pad=0.32", fc=INK if label == "P" else SHADOW, ec="white", lw=1.5))
    save(fig, "mips")


def settings():
    fig = Figure(figsize=(10, 5.2))
    ax = fig.add_axes([0.26, 0.16, 0.72, 0.82])
    distance_axis(ax)
    ax.set_aspect("equal")
    ax.set_xlim(-0.03, 1.82)
    for x in [0, *DISTANCE]:
        ax.axvline(x, color=GRID, lw=1, zorder=0)

    def row(y, label, reach=REACH, start=START, spread=BOUNCE_SPREAD, density=DENSITY, decay=DECAY):
        ax.text(-0.07, y, label, fontsize=12, color=INK, ha="right", va="center")
        ax.plot(0, y, "o", color=INK, ms=5)
        for t in TAPS:
            d = (start + t) * reach / 8
            width = (t + 1)**spread / density
            corner = (d - width / 2, y - width / 2)
            ax.add_patch(Rectangle(corner, width, width, fc=BOUNCE, alpha=0.85 * decay**t))
            ax.add_patch(Rectangle(corner, width, width, fill=False, ec=BOUNCE, lw=1))
            ax.plot(d, y, ".", color=INK, ms=4)

    row(0.9, "Bounce defaults")
    row(0.64, "Reach  0.75", reach=0.75)
    row(0.38, "TapStart  2", start=2)
    row(0.07, "MipSpread  1", spread=1)
    row(-0.24, "48 texels per unit", density=48)
    row(-0.46, "TapDecay  0.5", decay=0.5)
    ax.set_ylim(-0.58, 1.01)
    save(fig, "settings")


if __name__ == "__main__":
    geometry()
    mip_walk()
    settings()
