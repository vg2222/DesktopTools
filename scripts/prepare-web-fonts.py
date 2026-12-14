"""Build the site's Latin and Cyrillic Inter files with fonttools and brotli."""
from pathlib import Path
from shutil import copyfile

from fontTools import subset

root = Path(__file__).resolve().parents[1]
source = root / "src/DesktopTools/Assets/Fonts"
out = root / "website/fonts"
out.mkdir(exist_ok=True)
copyfile(source / "Inter-LICENSE.txt", out / "Inter-LICENSE.txt")
for weight in ("Regular", "SemiBold", "Bold"):
    name = f"Inter-{weight}"
    subset.main([
        str(source / f"{name}.otf"),
        "--unicodes=U+0000-024F,U+0300-036F,U+0400-052F,U+2000-206F,U+20AC,U+2116,U+2190-21FF",
        "--flavor=woff2", f"--output-file={out / name}.woff2",
    ])
