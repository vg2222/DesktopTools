"""Render a looping, silent tour from the synthetic README screenshots.

Run --github-gallery with GALLERY_WINTER_TOUR=1 and GALLERY_OUT set to
assets/readme during the winter season. Requires Pillow and ffmpeg on PATH.
"""
import math
import random
import subprocess
from functools import lru_cache
import tempfile
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageOps, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
MEDIA = ROOT / "assets/readme"
ASSETS = ROOT / "src/DesktopTools/Assets"
FRAME_MS, HOLD = 30, 144
FPS = 1000 / FRAME_MS
TRANSITION = 22
SIZE = (960, 460)
SCENES = [
    ("home", "Capture", "Drag to select a region.\nCheck the edges up close."),
    ("editor", "Annotate", "Draw a freehand circle.\nAdd an arrow for clarity."),
    ("recorder", "Record", "Choose a window, region\nor the whole screen."),
    ("markdown-source", "Markdown", "Edit the source. Preview\nheadings, tasks and tables."),
]


@lru_cache
def font(size, weight="Regular"):
    return ImageFont.truetype(str(ASSETS / f"Fonts/Inter-{weight}.otf"), size)


@lru_cache
def backdrop():
    sky = ImageOps.fit(Image.open(ASSETS / "Winter/aurora.png").convert("RGB"),
                       SIZE, Image.Resampling.LANCZOS, centering=(.5, 1))
    return Image.blend(Image.new("RGB", SIZE, "#040912"), sky, .15)


def scene(name, title, caption):
    frame = backdrop().copy()
    pen = ImageDraw.Draw(frame)
    icon = Image.open(ASSETS / "Icons/AppIcon.png").convert("RGBA").resize((34, 34), Image.Resampling.LANCZOS)
    frame.paste(icon, (34, 42), icon)
    pen.text((79, 45), "DesktopTools", font=font(21, "SemiBold"), fill="#f3f4f4")
    number = next(i for i, item in enumerate(SCENES, 1) if item[1] == title)
    pen.text((36, 133), f"0{number}   /   0{len(SCENES)}", font=font(14, "SemiBold"), fill="#95f0e2")
    pen.text((33, 161), title, font=font(46, "Bold"), fill="#ffffff")
    pen.multiline_text((36, 230), caption, spacing=7, font=font(17), fill="#e2efff")
    pen.text((36, 370), "Windows 11", font=font(15, "Medium"), fill="#ccdeef")
    with Image.open(MEDIA / f"{name}.png") as source:
        if source.size != (2400, 1560):
            raise ValueError(f"Refresh the winter gallery before rendering {name}")
        screen = source.convert("RGB").resize((620, 403), Image.Resampling.LANCZOS)
    paste_window(frame, screen, (308, 28))
    return frame


def paste_window(frame, image, origin):
    w, h = image.size
    mask = Image.new("L", (4*w, 4*h))
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, 4*w-1, 4*h-1), 40, fill=255)
    mask = mask.resize(image.size, Image.Resampling.LANCZOS)
    shadow = Image.new("L", SIZE)
    shadow.paste(mask, (origin[0], origin[1]+8))
    frame.paste("#01030a", (0, 0, *SIZE), shadow.filter(ImageFilter.GaussianBlur(12)))
    frame.paste(image, origin, mask)


def ease(t, start, end):
    p = max(0, min(1, (t-start)/(end-start)))
    return p**3 * (10 + p*(6*p-15))


def travel(t, start, end, bias=1.6):
    # A short acceleration and a longer aiming phase. Bias shifts the
    # velocity peak without introducing a stop in the middle of a gesture.
    u = max(0, min(1, (t-start)/(end-start)))
    u = bias*u / (1 + (bias-1)*u)
    return u*u*(3-2*u)


def move(a, b, p, bend=0):
    dx, dy = b[0]-a[0], b[1]-a[1]
    length = max(1, math.hypot(dx, dy))
    arc = 4*p*(1-p)*bend*(1.4-.8*p)
    return (round(a[0]+dx*p-dy/length*arc), round(a[1]+dy*p+dx/length*arc))


def transition_frame(current, following, tick):
    # Keep branding fixed. Let the outgoing window recede, then bring the
    # next one up from below. Whole windows stay legible during the handoff.
    frame = current.copy()
    bg = backdrop()
    bounds = (288, 0, *SIZE)
    frame.paste(bg.crop(bounds), bounds)
    # Translate in whole pixels, keeping the screenshot at native scale
    # so fine type stays sharp and the GIF can reuse unchanged pixels.
    under = frame.crop(bounds)
    def lifted(source, dy):
        layer = under.copy()
        layer.paste(source.crop(bounds), (0, round(dy)))
        return layer

    mix = travel(tick, 3, 12, 1.0)
    outgoing = lifted(current, -24*travel(tick, 0, 13, .65))
    u = max(0, (tick-3)/(TRANSITION-3))
    incoming = lifted(following, 38*(1-u)**3*(1-3.5*u))
    frame.paste(Image.blend(outgoing, incoming, mix), bounds)
    for delay, top, bottom in [(0, 120, 156), (2, 156, 222), (4, 222, 302)]:
        area = (18, top, 288, bottom)
        under = bg.crop(area)
        entering = tick >= 6+delay
        content = (following if entering else current).crop(area)
        amount = (travel(tick, 6+delay, 17+delay) if entering
                  else 1-travel(tick, delay, 6+delay, .8))
        shifted = under.copy()
        shifted.paste(content, (0, round((1-amount)*(10 if entering else -7))))
        frame.paste(Image.blend(under, shifted, amount), area)
    return frame


@lru_cache
def arrow(size):
    sprite = Image.new("RGBA", (160, 208))
    draw = ImageDraw.Draw(sprite)
    outline = [(2, 1), (2, 21), (6.7, 16.4), (10, 24), (15, 21.8), (11.7, 14.5), (18.2, 14.5)]
    fill = [(3.3, 3.8), (3.3, 17.9), (7.2, 14.1), (10.7, 22.2), (13.2, 21.1), (9.7, 13.2), (14.6, 13.2)]
    for path, color in [(outline, "white"), (fill, "black")]:
        draw.polygon([(round(x*8), round(y*8)) for x, y in path], color)
    shadow = Image.new("RGBA", sprite.size)
    shadow.paste((0, 0, 0, 180), (0, 9, 160, 217), sprite.getchannel("A"))
    return Image.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(7)), sprite).resize(
        (size, round(size*1.3)), Image.Resampling.LANCZOS)


def pointer(frame, pos, press=None):
    pulse = math.sin(math.pi*press/.24) if press is not None and 0 < press < .24 else 0
    sprite = arrow(round(20-2*pulse))
    frame.paste(sprite, (pos[0]-2, pos[1]-1), sprite)


def canvas(base, slide, origin):
    frame = base.copy()
    paste_window(frame, slide, origin)
    return frame


def capture(home, stage, t):
    frame = Image.blend(home, stage, ease(t, .88, 1.18))
    if t < 1.10:
        pointer(frame, move((565, 255), (742, 182), travel(t, .03, .69, 1.35), -42), t-.72)
        return frame
    start = (346, 77)
    sweep = travel(t, 1.78, 3.21, 1.32)
    adjust = travel(t, 3.06, 3.49, 1.15)
    end = (346+round(535*sweep+9*adjust),
           77+round(313*sweep+22*math.sin(math.pi*sweep)-7*adjust))
    x, y = end
    mask = Image.new("L", SIZE, 0)
    shade = ImageDraw.Draw(mask)
    shade.rectangle((314, 59, 921, 400), round(132*ease(t, 1.18, 1.48)))
    shade.rectangle((*start, x, y), 0)
    frame.paste("#101216", (0, 0, *SIZE), mask)
    if t < 1.78:
        pointer(frame, move((742, 182), start, travel(t, 1.10, 1.78, 1.2), -63))
        return frame
    pen = ImageDraw.Draw(frame)
    pen.rectangle((*start, x, y), outline="white", width=2)
    for cx, cy in (start, (x, start[1]), (start[0], y), end):
        pen.ellipse((cx-4, cy-4, cx+4, cy+4), "white", "#33383d")
    pen.rounded_rectangle((346, 40, 464, 69), 8, "#272a2e")
    pen.text((405, 54), f"{round((x-346)*1672/608)} × {round((y-77)*941/342)}",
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
    layer = Image.new("RGBA", (620*3, 403*3))
    pen = ImageDraw.Draw(layer)

    def stroke(points):
        if len(points) < 2:
            return
        path = [((x-308)*3, (y-28)*3) for x, y in points]
        pen.line(path, "#18223b", 15, joint="curve")
        pen.line(path, "#ffea84", 9, joint="curve")

    def loop(p):
        a = -2.42 + p*6.53
        return (638+54*math.cos(a)+2*math.sin(3*a), 238+49*math.sin(a)+2*math.cos(2*a))

    progress = travel(t, .62, 1.86, 1.08)
    progress += .024*math.sin(math.tau*2*progress)
    count = round(progress*150)
    stroke([loop(n/150) for n in range(count+1)])
    tail, tip = (492, 306), (581, 253)
    k = travel(t, 2.36, 2.96, 1.45)
    end = move(tail, tip, k, -6)
    if k > 0:
        stroke([move(tail, tip, k*n/32, -6) for n in range(33)])
    if t >= 2.95:
        h = ease(t, 2.95, 3.13)
        stroke([move(tip, (564, 253), h), tip, move(tip, (575, 269), h)])
    overlay = layer.resize((620, 403), Image.Resampling.LANCZOS)
    frame.paste(overlay, (308, 28), overlay)
    if t < .62:
        pos = move((345, 71), loop(0), travel(t, .02, .62), -48)
    elif t < 1.86:
        pos = loop(progress)
    elif t < 2.36:
        pos = move(loop(1), tail, travel(t, 1.86, 2.36, 1.22), 24)
    elif t < 3.13:
        pos = end
    else:
        pos = move(tip, (892, 414), travel(t, 3.13, 3.81, 1.35), 62)
    pointer(frame, tuple(map(round, pos)), t-(.62 if t < 2 else 2.36))
    return frame


def record(recorder, stage, t):
    frame = Image.blend(recorder, stage, ease(t, .83, 1.12))
    if t < 1.12:
        pointer(frame, move((736, 202), (573, 396), travel(t, .03, .69), -39), t-.72)
        return frame
    elapsed = t-1.12
    pen = ImageDraw.Draw(frame)
    # Presentation pointer traces a loop around the detail as the clock runs.
    theta = math.tau*travel(elapsed, .54, 2.13, 1.16)-math.pi/2
    point = (round(746+73*math.cos(theta)), round(223+70*math.sin(theta)))
    if elapsed < .54:
        point = move((573, 396), point, travel(elapsed, 0, .54, 1.1), -54)
    if elapsed > 2.13:
        point = move(point, (712, 399), travel(elapsed, 2.13, 2.68), -39)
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
    rng = random.Random(2027)
    flakes = [(rng.uniform(0, SIZE[0]), rng.random(), rng.choice((1, 2, 3)),
               rng.uniform(0, math.tau)) for _ in range(145)]
    scenes = [scene(*item) for item in SCENES]
    reading = scene("markdown", *SCENES[3][1:])
    slide = Image.open(ROOT / "scripts/readme-slide.png").convert("RGB")
    large = slide.resize((608, 342), Image.Resampling.LANCZOS)
    stages = []
    for scene_frame in scenes:
        clean = scene_frame.copy()
        clean.paste(backdrop().crop((300, 0, *SIZE)), (300, 0))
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
        start = move((426, 158), (876, 64), travel(t, .12, 1.14, 1.45), -48)
        point = move(start, (424, 155), travel(t, 1.56, 2.49, 1.32), -58)
        pointer(frame, move(point, (424, 170), ease(t, 2.72, 3.18)), t-1.16)
        return frame

    with tempfile.TemporaryDirectory(prefix="desktoptools-tour-") as work:
        for i in range(len(scenes)):
            following = render((i+1) % len(scenes), 0)
            for tick in range(HOLD):
                frame = render(i, tick/FPS)
                step = tick - (HOLD-TRANSITION)
                transition = ease(step, 0, TRANSITION)
                if step > 0:
                    frame = transition_frame(frame, following, step)
                pen = ImageDraw.Draw(frame, "RGBA")
                phase = (i*HOLD+tick) / (len(scenes)*HOLD)
                for x0, start, depth, angle in flakes:
                    y = ((start + phase*depth) % 1) * (SIZE[1]+6) - 3
                    x = x0 + 8*math.sin(phase*math.tau*2+angle)
                    if 299 < x < 944 and 12 < y < 448:
                        continue
                    r = depth*.44
                    opacity = 30 + depth*39
                    if 25 < x < 296 and (32 < y < 83 or 120 < y < 286 or 322 < y < 404):
                        opacity //= 5
                    pen.ellipse((x-r, y-r, x+r, y+r), (226, 249, 255, opacity))
                for j in range(len(scenes)):
                    x = 36 + j * 61
                    pen.rounded_rectangle((x, 335, x+51, 338), 2, fill="#455974")
                    if j <= i:
                        progress = 1 if j < i else travel(tick+1, 0, HOLD-TRANSITION, 1.1)
                        alpha = 1-transition if i == len(scenes)-1 else 1
                        pen.rounded_rectangle((x, 335, x+round(51*progress), 338), 2,
                                              fill=(139, 244, 224, round(255*alpha)))
                frame.save(Path(work) / f"{i*HOLD+tick:04}.png", compress_level=1)
        command = ["ffmpeg", "-v", "error", "-y", "-framerate", f"1000/{FRAME_MS}", "-i", str(Path(work) / "%04d.png")]
        palette = str(Path(work) / "palette.png")
        subprocess.run(command + ["-vf", "palettegen=max_colors=256", palette], check=True)
        subprocess.run(command + ["-i", palette, "-lavfi", "paletteuse=dither=none:diff_mode=rectangle",
                                  "-loop", "0", str(MEDIA / "hero.gif")], check=True)


if __name__ == "__main__":
    main()
