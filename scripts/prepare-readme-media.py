"""Prepare README screenshots from an isolated winter gallery.

Run the integration harness with --github-gallery, GALLERY_WINTER_TOUR=1
and GALLERY_OUT pointing to the same staging folder first.
The animated hero has its own script, scripts/make-readme-hero.py.
"""
import os
from pathlib import Path
from shutil import copyfile
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "assets/readme"
GALLERY = Path(os.environ.get("GALLERY_OUT", ROOT / "artifacts/winter-tour"))
OUT.mkdir(parents=True, exist_ok=True)


# Apply the corner mask once, at final resolution, in make-readme-hero.py.
names = ["home.png", "editor.png", "recorder.png", "markdown-source.png", "markdown.png"]
for name in names:
    with Image.open(GALLERY / name) as image:
        if image.size != (2400, 1560):
            raise ValueError(f"Unexpected tour viewport for {name}: {image.size}")
        image.verify()
if GALLERY.resolve() != OUT.resolve():
    for name in names:
        copyfile(GALLERY / name, OUT / name)
print("Prepared five winter screenshots. Run scripts/make-readme-hero.py to animate them.")
