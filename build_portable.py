"""Build into a new directory. Never overwrite a running installation or its state."""
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parent
NAME = "PetitPlanetMap"
out_dir = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else ROOT / "dist"
dest = out_dir / NAME
if dest.exists() or dest.with_suffix(".zip").exists():
    sys.exit("请先备份并移走已有发布目录及压缩包，再重新构建。")
if sys.version_info[:2] != (3, 14) or sys.maxsize < 2**32:
    sys.exit("请使用 64 位 CPython 3.14。")

env = dict(os.environ, PYTHONPATH=str(ROOT / "Lib/site-packages"), PYTHONUTF8="1")
args = [sys.executable, "-m", "PyInstaller", "--onedir", "--windowed", "--uac-admin",
        "--name", NAME, "--noupx", "--specpath", "build", "--distpath", str(out_dir),
        "--log-level", "WARN"]
for entry in ("snapshot_view.html", "renderer/snapshot_view.js", "map-assets", "icons",
              "README.md", "state/codex_catalog.json", "state/recipe_catalog.json",
              "neighbors", "state/neighbors.json",
              "collection/crafting.json", "collection/crafting-sources.md",
              "collection/index.json", "collection/set-info.json", "collection/gifts-sources.md", "collection/outfits", "collection/growing.json", "collection/growing-sources.md", "collection/images", "collection/sources.md",
              "state/terrain_names.json", "state/quality_by_config.json",
              "state/quality_by_name.json"):
    target = entry if (ROOT / entry).is_dir() else Path(entry).parent
    args.extend(["--add-data", f"{ROOT / entry};{target}"])
subprocess.run(args + [str(ROOT / "launcher.py")], cwd=ROOT, env=env, check=True)
from desktop.compile import compile_gui
launcher = dest / (NAME + ".exe")
service = dest / "MapService.exe"
if launcher.resolve() != dest.resolve() / "PetitPlanetMap.exe" or service.exists():
    raise RuntimeError("Unexpected executable layout")
launcher.rename(service)
# Do not launch elevated binaries from the build; test imports in source mode.
subprocess.run([sys.executable, "-B", str(ROOT / "launcher.py"), "--check"],
               cwd=ROOT, env=env, check=True, timeout=45)
compile_gui(launcher)
for notice in ("LICENSE", "LICENSE-Resource-Map.txt", "THIRD_PARTY_NOTICES.md"):
    shutil.copyfile(ROOT / notice, dest / notice)
shutil.make_archive(str(dest), "zip", dest.parent, NAME)
print(dest)
