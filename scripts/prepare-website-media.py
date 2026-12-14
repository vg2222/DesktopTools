"""Encode localized WPF gallery renders. Run after GALLERY_WEBSITE_ONLY=1 (see website/README.md)."""
from pathlib import Path
from PIL import Image

root = Path(__file__).resolve().parents[1]
screens = root / "website/images/screens"
for locale in ("en", "ru", "de", "fr", "es"):
    gallery = root / "artifacts/website-locales" / locale
    suffix = "" if locale == "en" else f"-{locale}"
    with Image.open(gallery / "home-wide.png") as home:
        if home.size != (2880, 1620):
            raise ValueError(f"{locale}: unexpected Home dimensions: {home.size}")
        home.save(screens / f"home{suffix}.webp", quality=94, method=6)
    with Image.open(gallery / "03-presentation-tools-dark.png") as presentation:
        presentation.thumbnail((1680, 1200), Image.Resampling.LANCZOS)
        presentation.save(screens / f"presentation{suffix}.webp", quality=92, method=6)
