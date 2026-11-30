"""Make the release zip: dist/release/XInvaderThai-<version>.zip

Drop-in, no installer: the zip mirrors the game folder (winhttp.dll + doorstop_config.ini next to the exe,
everything else in XInvaderThai/). Ships only Thai text, the font, the loader, the plugin and notices. Fails if any of the game's
English (12+ characters) shows up in a shipped file.
"""
import hashlib
import json
import re
import shutil
import sys
import zipfile
from pathlib import Path

from tools.build import BUILD_DIR, build
from tools.paths import DATA_DIR, DIST_DIR, DOORSTOP_DIR, GAME_CECIL, LOADER_DLL, PLUGIN_DLL, PROJECT_ROOT, THAI_FONT_LICENSE

VERSION = "1.1.0"
RELEASE_DIR = DIST_DIR / "release"


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def leak_scan(folder: Path):
    units = json.loads((DATA_DIR / "units.json").read_text(encoding="utf-8"))
    english = {u["en"].strip() for u in units.values() if len(u["en"].strip()) >= 12}
    for f in folder.rglob("*"):
        if f.is_file() and f.suffix in (".json", ".txt", ".ini"):
            text = f.read_text(encoding="utf-8", errors="ignore")
            if f.name == "th.json":  # keys are game ids (actor names); lines kept as-is (th == en) are not leaks
                data = json.loads(text)
                vals = [v for sec in ("bg", "dlg", "ui") for v in data[sec].values()]
                text = chr(10).join(x for v in vals for x in (v if isinstance(v, list) else [v]) if x)
                english = {e for e in english if not re.fullmatch(r"[^A-Za-z]*", e)}
            hits = [e for e in english if e in text]
            if hits:
                raise SystemExit(f"game English found in {f.name}: {hits[:3]}")


def stage_release(root: Path, out: Path, dump: bool = False):
    """Lay the mod out exactly as it sits in the game folder: root = the folder with "X Invader.exe"."""
    stage = root / "XInvaderThai"
    stage.mkdir(parents=True, exist_ok=True)
    for old in stage.glob("XInvaderThai-*.ttf"):
        old.unlink()
    if "target_assembly=XInvaderThai" + chr(92) + "XInvaderThai.Loader.dll" not in (DOORSTOP_DIR / "doorstop_config.ini").read_text(encoding="utf-8"):
        raise SystemExit("doorstop_config.ini does not point at XInvaderThai" + chr(92) + "XInvaderThai.Loader.dll")
    for name in ("winhttp.dll", "doorstop_config.ini"):
        shutil.copy2(DOORSTOP_DIR / name, root)
    for f in out.iterdir():
        shutil.copy2(f, stage / f.name)
    shutil.copy2(PLUGIN_DLL, stage)
    shutil.copy2(LOADER_DLL, stage)
    shutil.copy2(GAME_CECIL, stage / "Mono.Cecil.dll")
    shutil.copy2(DOORSTOP_DIR / "LGPL-2.1.txt", stage)
    shutil.copy2(THAI_FONT_LICENSE, stage / "OFL.txt")
    shutil.copy2(PROJECT_ROOT / "release" / "README-TH.txt", stage)
    shutil.copy2(PROJECT_ROOT / "release" / "LICENSES.txt", stage)
    (stage / "config.ini").write_text(
        "# Size of Thai letters (0.5 - 1.5)\nFontScale = 1.0\n# Debug: dump the game's text and enable F8/F9 test keys\n"
        f"DumpText = {'true' if dump else 'false'}\n", encoding="utf-8")
    return stage


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    if RELEASE_DIR.exists():
        shutil.rmtree(RELEASE_DIR)
    root = RELEASE_DIR / "game"
    stage = stage_release(root, build())
    leak_scan(root)
    files = sorted((f for f in root.rglob("*") if f.is_file()), key=lambda f: f.relative_to(root).as_posix())
    lines = [f"{f.relative_to(root).as_posix()}\t{f.stat().st_size}\t{sha256(f)}" for f in files]
    (stage / "FILES.txt").write_text("path\tbytes\tsha256\n" + "\n".join(lines) + "\n", encoding="utf-8")
    files.append(stage / "FILES.txt")
    zip_path = RELEASE_DIR / f"XInvaderThai-{VERSION}.zip"
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
        for f in files:
            z.write(f, f.relative_to(root).as_posix())
    print(f"{zip_path}  {zip_path.stat().st_size} bytes  sha256 {sha256(zip_path)}")


if __name__ == "__main__":
    main()
