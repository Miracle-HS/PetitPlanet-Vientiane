"""Build the WPF launcher using Windows .NET Framework 4.x (no SDK download)."""
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
framework = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319"
sys.path.insert(0, str(ROOT / "Lib/site-packages"))
from PIL import Image


def compile_gui(target, review=False):
    icon = ROOT / "build/planet.ico"
    icon.parent.mkdir(exist_ok=True)
    with Image.open(ROOT / "icons/1764_Furn_302dabaijian_lansexingqiuyi_b.png") as source:
        image = Image.new("RGBA", (64, 64))
        image.paste(source, ((64-source.width)//2, (64-source.height)//2))
        image.save(icon, sizes=[(s, s) for s in (16, 24, 32, 48, 64)])
    import json
    from PIL import ImageFilter
    if __package__:
        from .pantry import make_index
    else:
        from pantry import make_index
    index = ROOT / "build/pantry.json"
    index.write_text(json.dumps(make_index(), ensure_ascii=False), encoding="utf8")
    # Optimize display at 176 px. These derivatives are NOT high-resolution originals.
    previews = target.parent / "_internal/previews"
    previews.mkdir(parents=True, exist_ok=True)
    hd = target.parent / "icons-hd"
    hd.mkdir(exist_ok=True)
    if not review:
        import shutil
        shutil.copyfile(ROOT / "desktop/高清图标说明.txt", hd / "高清图标说明.txt")
    files = set()
    for kind in ("codex", "recipe"):
        catalog = json.loads((ROOT / f"state/{kind}_catalog.json").read_text(encoding="utf8"))
        files.update(Path(item["icon"]).name for item in catalog["entries"])
    for filename in sorted(files):
        src = ROOT / "icons" / filename
        dest = previews / filename
        if dest.exists() and dest.stat().st_mtime >= max(src.stat().st_mtime, Path(__file__).stat().st_mtime):
            continue
        with Image.open(src) as original:
            scale = 176 / max(original.size)
            size = tuple(max(1, round(n * scale)) for n in original.size)
            resized = original.convert("RGBA").resize(size, Image.Resampling.LANCZOS)
            sharp = resized.convert("RGB").filter(ImageFilter.UnsharpMask(radius=1.6, percent=95, threshold=3))
            sharp.putalpha(resized.getchannel("A"))
            sharp.save(dest)
    # Keep the original 64 px icons and personal overrides untouched.
    import shutil
    for image in (ROOT / "icons-hd").glob("*.png"):
        if not (hd / image.name).exists():
            shutil.copyfile(image, hd / image.name)
    if not review:
        shutil.copyfile(ROOT / "ASSET-SOURCES.md",target.parent / "ASSET-SOURCES.md")
    sources = ["Launcher.cs", "Handbook.cs", "Art.cs", "Ingredients.cs",
               "Collection.cs", "Sets.cs", "Growing.cs", "Furniture.cs", "/resource:Collection.xaml,Collection.xaml",
               "/resource:collection-scene.png,Collection.png",
               "PictureViewer.cs", "/resource:PictureViewer.xaml,PictureViewer.xaml",
               "Neighbors.cs", "/resource:Neighbors.xaml,Neighbors.xaml",
               f"/resource:{index},pantry.json", "/resource:Handbook.xaml,Handbook.xaml"]
    if review:
        sources += ["/define:REVIEW", "/main:Review", "Review.cs"]
    else:
        sources.append("/win32manifest:require-admin.manifest")
    refs = ["WPF/PresentationFramework", "WPF/PresentationCore", "WPF/WindowsBase",
            "System.Xaml", "System.Net.Http", "System.Web.Extensions"]
    subprocess.run([str(framework / "csc.exe"), "/nologo", "/codepage:65001",
                    "/target:" + ("exe" if review else "winexe"), "/platform:x64",
                    "/optimize+", f"/win32icon:{icon}", f"/out:{target}",
                    "/resource:Launcher.xaml,Launcher.xaml",
                    *[f"/reference:{framework / ref}.dll" for ref in refs], *sources],
                   check=True, cwd=ROOT / "desktop")


if __name__ == "__main__":
    compile_gui(ROOT / "build/Review.exe", review=True)
