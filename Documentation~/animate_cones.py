"""Render the documentation loops: python animate_cones.py /path/to/Unity"""

import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np
from matplotlib import get_data_path
from PIL import Image, ImageDraw, ImageFont

from plot_cones import (BOUNCE, BOUNCE_SPREAD, DECAY, DENSITY, GRID, IMAGES, INK,
                        MUTED, SHADOW, SHADOW_SPREAD, START, TAPS)

DOCS = IMAGES.resolve().parent
ROOT = DOCS.parent
REACH = 0.75


def sweep(low, high):
    return np.linspace(low, high, 31).round(2)


SWEEPS = {
    "Reach": sweep(0.3, 2.4),
    "TapStart": sweep(0, 3),
    "TapDecay": sweep(0.1, 1),
    "MipSpread": sweep(0, 1.33),
    "ShadowMipSpread": sweep(0.01, 1.33),
    "CaptureTexelsPerUnit": range(8, 49, 4),
    "GatherDownscale": range(1, 5),
    "SecondaryBounceWeight": sweep(0, 1),
    "ShadowStrength": sweep(0, 1),
    "BounceStrength": sweep(0, 2),
}


def board(project):
    # Keep the original frame untouched for the overlay. Reconstruct coverage
    # from the balloon silhouettes in the same shot with the overlay off.
    frame = Image.open(IMAGES / "bounce-off.jpg")
    frame.save(project / "board.png")
    mask = Image.new("L", frame.size)
    draw = ImageDraw.Draw(mask)
    for x, y in [(22, -61), (172, -61), (322, -61), (472, -61), (-53, 69),
                 (247, 69), (22, 199), (322, 199), (247, 329), (322, 459)]:
        draw.ellipse((x-62, y-62, x+62, y+62), fill=255)
        draw.polygon([(x-11, y+60), (x-4, y+60), (x+1, y+74), (x-17, y+74)], fill=255)
    # 2.4 world units across the crop, with a clear margin on every side.
    colour = Image.new("RGB", (1600, 1600), (140, 140, 140))
    coverage = Image.new("L", colour.size)
    colour.paste(frame, (560, 560), mask)
    coverage.paste(mask, (560, 560))
    for density in SWEEPS["CaptureTexelsPerUnit"]:
        size = (density * 8,) * 2
        capture = colour.resize(size, Image.Resampling.LANCZOS)
        capture.putalpha(coverage.resize(size, Image.Resampling.LANCZOS))
        capture.save(project / f"capture-{size[0]}.png")


def render(project, unity):
    assets = project / "Assets"
    (assets / "Editor").mkdir(parents=True)
    (assets / "Shaders").mkdir()
    (project / "Packages").mkdir()
    (project / "ProjectSettings").mkdir()
    (project / "Packages/manifest.json").write_text(
        '{"dependencies":{"com.unity.modules.imageconversion":"1.0.0"}}')
    for name in ("BounceGather", "BounceOverlay"):
        shutil.copy(ROOT / f"Shaders/{name}.shader", assets / "Shaders")
    shutil.copytree(ROOT / "ShaderLibrary", assets / "ShaderLibrary")
    shutil.copy(ROOT / "Runtime/BounceLightSettings.cs", assets / "Editor")
    shutil.copy(DOCS / "ConeFrames.cs", assets / "Editor")
    board(project)
    (project / "frames.txt").write_text("".join(
        f"{name}-{i} {name} {value}\n" for name, values in SWEEPS.items() for i, value in enumerate(values)))
    subprocess.run([unity, "-batchmode", "-quit", "-projectPath", str(project),
                    "-executeMethod", "ConeFrames.Render", "-logFile", "-"], cwd=project, check=True)


def label(draw, pos, text, size, colour=INK, bold=False, anchor="mm"):
    face = "DejaVuSans-Bold.ttf" if bold else "DejaVuSans.ttf"
    font = ImageFont.truetype(str(Path(get_data_path()) / "fonts/ttf" / face), size)
    draw.text(pos, text, font=font, fill=colour, anchor=anchor)


def diagram(name, value):
    # Work at twice the output size to keep small tap outlines legible.
    image = Image.new("RGB", (560, 392), "white")
    draw = ImageDraw.Draw(image, "RGBA")
    colour = SHADOW if name.startswith("Shadow") else BOUNCE
    label(draw, (32, 45), name, 34, bold=True, anchor="lm")
    values = SWEEPS[name]
    fraction = (value - values[0]) / (values[-1] - values[0])
    x = 170 + 342 * fraction
    label(draw, (32, 120), f"{value:.2f}" if isinstance(values, np.ndarray) else str(value),
          44, colour, True, "lm")
    draw.line((170, 120, 512, 120), GRID, 9)
    draw.line((170, 120, x, 120), colour, 9)
    draw.circle((x, 120), 15, colour)

    if name == "SecondaryBounceWeight":
        # Primary march is away from the light, to the lower right.
        for dx, dy in [(1, 1), (1, -1), (-1, -1), (-1, 1)]:
            weight = 1 if (dx, dy) == (1, 1) else value
            for n in range(1, 9):
                draw.circle((260 + dx * 12 * n, 270 + dy * 12 * n), 7,
                            BOUNCE + f"{round(255 * weight * DECAY**(n - 1)):02x}")
        draw.circle((260, 270), 7, INK)
        label(draw, (376, 354), "Primary", 26, MUTED, anchor="lm")
    elif name == "GatherDownscale":
        # One world unit across, with 24 capture texels per unit.
        count = DENSITY // value
        for i in range(count):
            for j in range(count):
                draw.circle((50 + (i + 0.5) * 208 / count, 165 + (j + 0.5) * 208 / count), 3, BOUNCE)
        label(draw, (404, 265), f"{count} × {count}", 36, bold=True)
        label(draw, (404, 316), "per unit²", 30, MUTED)
    else:
        reach = value if name == "Reach" else REACH
        start = value if name == "TapStart" else START
        density = value if name == "CaptureTexelsPerUnit" else DENSITY
        decay = value if name == "TapDecay" else DECAY
        spread = SHADOW_SPREAD if colour == SHADOW else BOUNCE_SPREAD
        if name.endswith("Spread"):
            spread = value
        scale = 190 if name == "Reach" else 280
        for d in np.arange(4) * (0.75 if name == "Reach" else 0.5):
            x = 44 + d * scale
            draw.line((x, 166, x, 316), GRID, 2)
            label(draw, (x, 352), f"{d:g}" if d else "P", 27, MUTED)
        draw.circle((44, 241), 7, INK)
        for t in TAPS:
            x = 44 + scale * (start + t) * reach / 8
            r = scale * (t + 1)**spread / (2 * density)
            fill = colour + f"{round(220 * decay**t):02x}"
            draw.rectangle((x-r, 241-r, x+r, 241+r), fill, colour, 2)
            draw.circle((x, 241), 3, INK)
    return image.resize((320, 224), Image.Resampling.LANCZOS)


def compose(project, name, i):
    image = Image.new("RGB", (744, 412), "white")
    image.paste(diagram(name, SWEEPS[name][i]))
    draw = ImageDraw.Draw(image)
    light = Image.open(project / f"{name}-{i}-light.png")
    for j, (title, panel) in enumerate([("Shadow", light.getchannel("A")), ("Bounce", light.convert("RGB"))]):
        x = 8 + j * 156
        label(draw, (x + 74, 240), title, 16, MUTED, True)
        pad = panel.width * 0.35
        image.paste(panel.resize((148, 148), Image.Resampling.BILINEAR,
                                 box=(pad, pad, panel.width - pad, panel.height - pad)), (x, 258))
    frame = Image.open(project / f"{name}-{i}-frame.png").convert("RGB")
    image.paste(frame.resize((400, 400), Image.Resampling.LANCZOS), (338, 6))
    return image


def animate(project):
    for name, values in SWEEPS.items():
        frames = [compose(project, name, i) for i in range(len(values))]
        loop = frames + frames[-2:0:-1]
        durations = [900] + [round(2500 / (len(frames) - 1))] * (len(frames) - 2)
        loop[0].save(IMAGES / f"tune-{name}.webp", save_all=True, append_images=loop[1:],
                     duration=durations * 2, loop=0, quality=80, method=5)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as folder:
        render(Path(folder), sys.argv[1])
        animate(Path(folder))
