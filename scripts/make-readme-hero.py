"""Render a looping, silent tour from the synthetic README screenshots.

Run prepare-readme-media.py first. Requires Pillow and ffmpeg on PATH.
"""
import math
import subprocess
from functools import lru_cache
import tempfile
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageOps

ROOT = Path(__file__).resolve().parents[1]
MEDIA = ROOT / "assets/readme"
ASSETS = ROOT / "src/DesktopTools/Assets"
FPS, HOLD = 25, 105
SIZE = (960, 460)
SCENES = [
    ("home", "Capture", "Drag to select a region.\nCheck the edges up close."),
    ("editor", "Annotate", "Point out the detail.\nExport a separate copy."),
    ("recorder", "Record", "Choose a window, region\nor the whole screen."),
    ("markdown-source", "Markdown", "Edit the source. Preview\nheadings, tasks and tables."),
]


@lru_cache
def font(size, weight="Regular"):
    return ImageFont.truetype(str(ASSETS / f"Fonts/Inter-{weight}.otf"), size)


def scene(name, title, caption):
    frame = Image.new("RGB", SIZE, "#111213")
    pen = ImageDraw.Draw(frame)
    icon = Image.open(ASSETS / "Icons/AppIcon.png").convert("RGBA").resize((34, 34), Image.Resampling.LANCZOS)
    frame.paste(icon, (34, 42), icon)
    pen.text((79, 45), "DesktopTools", font=font(21, "SemiBold"), fill="#f3f4f4")
    pen.text((34, 164), title, font=font(46, "Bold"), fill="#fafafa")
    pen.multiline_text((36, 233), caption, spacing=7, font=font(17), fill="#c1c4c6")
    pen.text((36, 390), "Windows 11", font=font(15, "Medium"), fill="#acafb2")
    screen = ImageOps.contain(Image.open(MEDIA / f"{name}.png").convert("RGBA"),
                              (632, 414), Image.Resampling.LANCZOS)
    x, y = 618 - screen.width // 2, 230 - screen.height // 2
    pen.rounded_rectangle((x-2, y-2, x+screen.width+1, y+screen.height+1), 15, fill="#393b3e")
    frame.paste(screen, (x, y), screen)
    return frame


def ease(t, start, end):
    p = max(0, min(1, (t-start)/(end-start)))
    return p*p*(3-2*p)


def move(a, b, p, bend=0):
    return (round(a[0]+(b[0]-a[0])*p), round(a[1]+(b[1]-a[1])*p + bend*math.sin(math.pi*p)))


def pointer(frame, pos, press=None):
    x, y = pos
    pen = ImageDraw.Draw(frame, "RGBA")
    if press is not None and 0 <= press < .42:
        p = press/.42
        r = 5+19*(1-(1-p)**3)
        pen.ellipse((x-r, y-r, x+r, y+r), (110, 150, 210, int(75*(1-p))),
                    outline=(55, 112, 220, int(255*(1-p))), width=2)
    points = [(0, 0), (1, 21), (6, 16), (10, 24), (15, 21), (11, 14), (19, 14)]
    pen.polygon([(x+dx, y+dy) for dx, dy in points], "white", "#121315", 2)


def canvas(base, slide, origin):
    frame = base.copy()
    x, y = origin
    pen = ImageDraw.Draw(frame)
    pen.rounded_rectangle((x-6, y-6, x+slide.width+5, y+slide.height+5), 10, "#343639")
    frame.paste(slide, origin)
    return frame


def capture(home, stage, t):
    frame = Image.blend(home, stage, ease(t, .88, 1.18))
    if t < 1.18:
        pointer(frame, move((565, 255), (717, 110), ease(t, .06, .69), -38), t-.72)
        return frame
    start = (346, 77)
    end = move(start, (890, 383), ease(t, 1.7, 3.42), 16)
    x, y = end
    mask = Image.new("L", SIZE, 0)
    shade = ImageDraw.Draw(mask)
    shade.rectangle((314, 59, 921, 400), round(132*ease(t, 1.18, 1.48)))
    shade.rectangle((*start, x, y), 0)
    frame.paste("#101216", (0, 0, *SIZE), mask)
    if t < 1.7:
        pointer(frame, move((717, 110), start, ease(t, 1.18, 1.7), 45))
        return frame
    pen = ImageDraw.Draw(frame)
    pen.rectangle((*start, x, y), outline="white", width=2)
    for cx, cy in (start, (x, start[1]), (start[0], y), end):
        pen.ellipse((cx-4, cy-4, cx+4, cy+4), "white", "#33383d")
    pen.rounded_rectangle((346, 40, 464, 69), 8, "#272a2e")
    pen.text((405, 54), f"{round((x-346)*1600/608)} × {round((y-77)*900/342)}",
             font=font(13, "SemiBold"), fill="white", anchor="mm")
    if t < 3.51:
        # Sample only the clean slide, never the reticle or previous frames.
        lens = stage.crop((x-13, y-13, x+13, y+13)).resize((94, 94), Image.Resampling.NEAREST)
        lx, ly = min(x+71, 881), min(y+69, 286)
        circle = Image.new("L", lens.size)
        ImageDraw.Draw(circle).ellipse((0, 0, 93, 93), 255)
        frame.paste(lens, (lx-47, ly-47), circle)
        pen.ellipse((lx-47, ly-47, lx+46, ly+46), outline="#25272a", width=4)
        pen.ellipse((lx-44, ly-44, lx+43, ly+43), outline="white", width=2)
        for color, w in (("white", 3), ("#16191b", 1)):
            pen.line((lx-12, ly, lx+12, ly), color, w)
            pen.line((lx, ly-12, lx, ly+12), color, w)
    pointer(frame, end, t-3.5)
    return frame


def annotate(editor, t):
    frame = editor.copy()
    pen = ImageDraw.Draw(frame)
    ink = "#236af2"
    start, finish = (342, 177), (533, 249)
    corner = move(start, finish, ease(t, .59, 1.55))
    if t >= .59:
        pen.rounded_rectangle((*start, *corner), 3, outline=ink, width=3)
    tail = (646, 304)
    tip = move(tail, (530, 237), ease(t, 2.12, 2.88))
    if t > 2.12:
        pen.line((tail, tip), ink, 3)
        x, y = tip
        k = ease(t, 2.13, 2.38)
        pen.line((x+15*k, y+k, x, y, x+8*k, y+13*k), ink, 3)
    if t < .59:
        pos = move((360, 86), start, ease(t, .05, .59), -8)
    elif t < 1.55:
        pos = corner
    elif t < 2.12:
        pos = move(finish, tail, ease(t, 1.55, 2.12), -14)
    elif t < 2.88:
        pos = tip
    else:
        pos = move(tip, (901, 391), ease(t, 2.88, 3.61), 38)
    pointer(frame, pos, t-(.59 if t < 2 else 2.12 if t < 3 else 3.62))
    return frame


def record(recorder, stage, t):
    frame = Image.blend(recorder, stage, ease(t, .83, 1.12))
    if t < 1.12:
        pointer(frame, move((736, 202), (579, 402), ease(t, .03, .69), 14), t-.72)
        return frame
    elapsed = t-1.12
    pen = ImageDraw.Draw(frame)
    # Presentation pointer traces a loop around the detail as the clock runs.
    theta = math.tau*ease(elapsed, .36, 2.13)-math.pi/2
    point = (round(789+69*math.cos(theta)), round(268+69*math.sin(theta)))
    if elapsed < .36:
        point = move((579, 402), point, ease(elapsed, 0, .36))
    if elapsed > 2.13:
        point = move(point, (712, 399), ease(elapsed, 2.13, 2.68), 12)
    x, y = point
    glow = ImageDraw.Draw(frame, "RGBA")
    for radius, alpha in ((20, 26), (12, 46), (6, 200)):
        glow.ellipse((x-radius, y-radius, x+radius, y+radius), (247, 66, 63, alpha))
    pen.rounded_rectangle((503, 377, 736, 421), 16, "#191b1e", "#494c51")
    r = 5+1.5*math.sin(elapsed*math.tau*1.35)
    pen.ellipse((524-r, 399-r, 524+r, 399+r), "#ff615e")
    pen.text((541, 399), f"00:0{int(elapsed)}", font=font(17, "SemiBold"), anchor="lm", fill="white")
    for i in range(12):
        h = round(2+7*abs(math.sin(i*.65+elapsed*5)*math.cos(i*.38-elapsed*3)))
        pen.line((605+i*4, 399-h, 605+i*4, 399+h), "#bcdacf", 2)
    for px in (671, 677):
        pen.line((px, 392, px, 406), "white", 3)
    pen.rounded_rectangle((705, 392, 719, 406), 3, "#ff615e")
    if elapsed > 2.13:
        pointer(frame, point, elapsed-2.7)
    return frame


def main():
    scenes = [scene(*item) for item in SCENES]
    reading = scene("markdown", *SCENES[3][1:])
    # Synthetic PresentationSlide(0) from GitHubGallery, before annotation.
    slide = Image.open(ROOT / "scripts/readme-slide.png").convert("RGB")
    scenes[1].paste(slide.resize((504, 284), Image.Resampling.LANCZOS), (318, 98))
    large = slide.resize((608, 342), Image.Resampling.LANCZOS)
    stages = []
    for scene_frame in scenes:
        clean = scene_frame.copy()
        clean.paste("#111213", (300, 0, *SIZE))
        stages.append(canvas(clean, large, (314, 59)))

    def render(i, t):
        if i == 0:
            return capture(scenes[0], stages[0], t)
        if i == 1:
            return annotate(scenes[1], t)
        if i == 2:
            return record(scenes[2], stages[2], t)
        frame = Image.blend(scenes[3], reading, ease(t, 1.18, 1.46))
        # Travel from the source checklist to the preview button, then follow
        # the same checklist in the rendered document.
        start = move((405, 159), (881, 66), ease(t, .16, 1.14), -24)
        point = move(start, (421, 208), ease(t, 1.56, 2.45), 36)
        pointer(frame, move(point, (421, 231), ease(t, 2.72, 3.18)), t-1.16)
        return frame

    with tempfile.TemporaryDirectory(prefix="desktoptools-tour-") as work:
        for i in range(len(scenes)):
            for tick in range(HOLD):
                frame = render(i, tick/FPS)
                if tick >= HOLD-8:
                    frame = Image.blend(frame, render((i+1) % len(scenes), 0), ease(tick, HOLD-8, HOLD-1))
                pen = ImageDraw.Draw(frame)
                for j in range(len(scenes)):
                    x = 36 + j * 61
                    pen.rounded_rectangle((x, 344, x+51, 347), 2, fill="#424448")
                    if j == i:
                        pen.rounded_rectangle((x, 344, x+round(51*(tick+1)/HOLD), 347), 2, fill="#f3f4f4")
                frame.save(Path(work) / f"{i*HOLD+tick:04}.png")
        command = ["ffmpeg", "-v", "error", "-y", "-framerate", str(FPS), "-i", str(Path(work) / "%04d.png")]
        palette = str(Path(work) / "palette.png")
        subprocess.run(command + ["-vf", "palettegen=max_colors=224", palette], check=True)
        subprocess.run(command + ["-i", palette, "-lavfi", "paletteuse=dither=none:diff_mode=rectangle",
                                  "-loop", "0", str(MEDIA / "hero.gif")], check=True)


if __name__ == "__main__":
    main()
