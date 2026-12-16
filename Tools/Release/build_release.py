#!/usr/bin/env python3
# tako:run tako queue python3 Tools/Release/build_release.py
"""
Build every player and package what gets published, in one go.

    python3 Tools/Release/build_release.py                  # build WebGL, macOS, Windows, then package
    python3 Tools/Release/build_release.py --skip-build     # package the players already in Builds/
    python3 Tools/Release/build_release.py --version 1.0.1  # override PlayerSettings > Version

Run it through `tako queue` (heavy: three Unity launches, one after the other). The project must
not be open in another Unity editor. Output (git-ignored), with <v> = the version:

    Builds/Release/<v>/buppa-fes-<v>-mac.zip       BuppaFes.app + README.txt + LICENSE + CREDITS + font licences
    Builds/Release/<v>/buppa-fes-<v>-windows.zip   BuppaFes.exe, its Data folder and DLLs + the same documents
    Builds/Release/<v>/buppa-fes-<v>-webgl.zip     the browser build, index.html at the root (itch.io etc.)
    Builds/Release/<v>/pages/                      the site for GitHub Pages (see publish.py pages)
    Builds/Release/<v>/SHA256SUMS.txt
    Builds/Release/<v>/release-notes.md            body for the GitHub release (see publish.py github)

Each zip unpacks into one folder named like the zip. Burst debug information never ships.
"""
import argparse
import hashlib
import os
import pathlib
import plistlib
import shutil
import subprocess
import sys
import time
import zipfile

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
from common import (BUILDS, GAME_SLUG, PAGES_URL, RELEASES_URL, ROOT, asset_names, git,  # noqa: E402
                    human_size, project_version, release_dir, tree_size)

UNITY = pathlib.Path("/Applications/Unity/Hub/Editor/6000.5.6f1/Unity.app/Contents/MacOS/Unity")

# name -> (BuildScript method, output folder under Builds/)
TARGETS = {
    "webgl": ("BuildWebGL", "WebGL"),
    "mac": ("BuildMac", "macOS"),
    "windows": ("BuildWindows", "Windows"),
}
NEVER_SHIP = "_BurstDebugInformation_DoNotShip"
DOCS = [  # (source, name inside the package)
    (ROOT / "LICENSE", "LICENSE.txt"),
    (ROOT / "LICENSE-ASSETS.md", "LICENSE-ASSETS.md"),
    (ROOT / "docs/CREDITS.md", "CREDITS.md"),
]
FONT_LICENSES = sorted((ROOT / "Assets/_Project/Fonts").glob("OFL-*.txt"))


def log(msg: str) -> None:
    print(f"[release] {msg}", flush=True)


# ---------------------------------------------------------------- build

def build(target: str, unity: pathlib.Path) -> None:
    method, folder = TARGETS[target]
    out = BUILDS / folder
    # Start from nothing so files of an older build (renamed DLLs, old bundles) can't ship.
    if out.exists():
        shutil.rmtree(out)
    burst = BUILDS / f"BuppaFes{NEVER_SHIP}"
    if target == "webgl" and burst.exists():
        shutil.rmtree(burst)
    log_file = ROOT / "Logs" / f"release-{target}.log"
    log_file.parent.mkdir(exist_ok=True)
    cmd = [str(unity), "-batchmode", "-quit", "-projectPath", str(ROOT), "-logFile", str(log_file),
           "-executeMethod", f"BuppaFes.Editor.BuildScript.{method}"]
    log(f"building {target} (log: {log_file.relative_to(ROOT)}) ...")
    started = time.time()
    code = subprocess.run(cmd).returncode
    summary = [l for l in log_file.read_text(errors="replace").splitlines() if "[BuildScript]" in l]
    for line in summary[-1:]:
        log("  " + line.strip())
    if code != 0:
        tail = log_file.read_text(errors="replace").splitlines()[-40:]
        print("\n".join(tail))
        sys.exit(f"Unity exited with {code} while building {target}; see {log_file}")
    log(f"  {target} done in {time.time() - started:.0f}s")


# ---------------------------------------------------------------- package helpers

def readme_text(version: str, commit: str, platform: str) -> str:
    template = (pathlib.Path(__file__).with_name("dist-readme.txt")).read_text(encoding="utf-8")
    notes = (pathlib.Path(__file__).with_name(f"dist-readme-{platform}.txt")).read_text(encoding="utf-8")
    return template.format(version=version, commit=commit, platform_notes=notes.strip(),
                           pages_url=PAGES_URL, releases_url=RELEASES_URL)


def add_docs(dest: pathlib.Path, readme: str | None, crlf: bool, fonts_dir: str = "Licenses") -> None:
    """LICENSE, CREDITS and the font licences (the OFL must travel with the fonts) into dest."""
    dest.mkdir(parents=True, exist_ok=True)
    for src, name in DOCS:
        text = src.read_text(encoding="utf-8")
        (dest / name).write_bytes(text.replace("\n", "\r\n").encode() if crlf else text.encode())
    licenses = dest / fonts_dir
    licenses.mkdir(exist_ok=True)
    for font_license in FONT_LICENSES:
        shutil.copy2(font_license, licenses / font_license.name)
    if readme is not None:
        data = readme.replace("\n", "\r\n") if crlf else readme
        # BOM so old Notepad versions read the Japanese as UTF-8.
        (dest / "README.txt").write_bytes((b"\xef\xbb\xbf" if crlf else b"") + data.encode())


def copy_player(src: pathlib.Path, dest: pathlib.Path) -> None:
    """Copy a player folder, leaving Burst debug info and .DS_Store behind."""
    shutil.copytree(src, dest, symlinks=True,
                    ignore=lambda d, names: [n for n in names if n.endswith(NEVER_SHIP) or n == ".DS_Store"])


def zip_folder(folder: pathlib.Path, zip_path: pathlib.Path, keep_parent: bool) -> None:
    """Deflate zip with forward slashes and UTF-8 names (what Windows Explorer and itch.io expect)."""
    zip_path.unlink(missing_ok=True)
    base = folder.parent if keep_parent else folder
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as zf:
        for path in sorted(folder.rglob("*")):
            if path.is_file():
                zf.write(path, path.relative_to(base).as_posix())


def ditto_zip(folder: pathlib.Path, zip_path: pathlib.Path) -> None:
    """macOS: ditto keeps the bundle's symlinks, exec bits and code signature intact (Finder's own format)."""
    zip_path.unlink(missing_ok=True)
    subprocess.run(["ditto", "-c", "-k", "--norsrc", "--keepParent", str(folder), str(zip_path)], check=True)


# ---------------------------------------------------------------- packages

def package_mac(version: str, commit: str, stage: pathlib.Path, out: pathlib.Path) -> pathlib.Path:
    apps = sorted((BUILDS / "macOS").glob("*.app"))
    if len(apps) != 1:
        sys.exit(f"expected one .app in Builds/macOS, found {apps}")
    # BuildScript.Version stamps every player; it must match the release being packaged.
    built = plistlib.loads((apps[0] / "Contents/Info.plist").read_bytes()).get("CFBundleShortVersionString")
    if built != version:
        sys.exit(f"{apps[0].name} says version {built}, the release is {version}: update BuildScript.Version")
    folder = stage / f"{GAME_SLUG}-{version}-mac"
    folder.mkdir(parents=True)
    subprocess.run(["ditto", str(apps[0]), str(folder / apps[0].name)], check=True)
    subprocess.run(["codesign", "--verify", "--deep", "--strict", str(folder / apps[0].name)], check=True)
    add_docs(folder, readme_text(version, commit, "mac"), crlf=False)
    zip_path = out / asset_names(version)["mac"]
    ditto_zip(folder, zip_path)
    return zip_path


def package_windows(version: str, commit: str, stage: pathlib.Path, out: pathlib.Path) -> pathlib.Path:
    src = BUILDS / "Windows"
    exes = [p for p in src.glob("*.exe") if p.name != "UnityCrashHandler64.exe"]
    if len(exes) != 1 or not (src / f"{exes[0].stem}_Data").is_dir():
        sys.exit(f"expected one game .exe and its _Data folder in Builds/Windows, found {exes}")
    folder = stage / f"{GAME_SLUG}-{version}-windows"
    copy_player(src, folder)
    add_docs(folder, readme_text(version, commit, "windows"), crlf=True)
    zip_path = out / asset_names(version)["windows"]
    zip_folder(folder, zip_path, keep_parent=True)
    return zip_path


def package_webgl(version: str, out: pathlib.Path) -> tuple[pathlib.Path, pathlib.Path]:
    src = BUILDS / "WebGL"
    if not (src / "index.html").is_file():
        sys.exit("Builds/WebGL/index.html missing")
    pages = out / "pages"
    copy_player(src, pages)
    add_docs(pages / "Licenses", None, crlf=False, fonts_dir=".")
    oversize = [p for p in pages.rglob("*") if p.is_file() and p.stat().st_size >= 100 * 1024 * 1024]
    if oversize:
        sys.exit(f"files over GitHub's 100 MB limit: {oversize}")
    # The zip (for hosts like itch.io) is made before the Git-only files below are added.
    zip_path = out / asset_names(version)["webgl"]
    zip_folder(pages, zip_path, keep_parent=False)
    # GitHub Pages: skip Jekyll (serve every file as-is). The attributes file switches Git LFS and
    # text conversion off for this tree: Pages never serves LFS objects, so every file must be committed
    # as real bytes (publish.py builds the commit with this file in place, then checks the sizes).
    (pages / ".nojekyll").write_text("")
    (pages / ".gitattributes").write_text("* -text -filter -diff -merge\n")
    return zip_path, pages


def release_notes(version: str, out: pathlib.Path) -> pathlib.Path:
    names = asset_names(version)
    template = (pathlib.Path(__file__).with_name("release-notes.md")).read_text(encoding="utf-8")
    path = out / "release-notes.md"
    path.write_text(template.format(version=version, pages_url=PAGES_URL, **{f"{k}_zip": v for k, v in names.items()}),
                    encoding="utf-8")
    return path


def sha256sums(paths: list[pathlib.Path], out: pathlib.Path) -> pathlib.Path:
    lines = []
    for p in paths:
        digest = hashlib.sha256(p.read_bytes()).hexdigest()
        lines.append(f"{digest}  {p.name}")
    path = out / "SHA256SUMS.txt"
    path.write_text("\n".join(lines) + "\n")
    return path


# ---------------------------------------------------------------- main

def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--version", default=None, help="default: PlayerSettings > Version")
    parser.add_argument("--skip-build", action="store_true", help="package the players already in Builds/")
    parser.add_argument("--unity", type=pathlib.Path, default=pathlib.Path(os.environ.get("UNITY", UNITY)))
    args = parser.parse_args()

    version = args.version or project_version()
    commit = git("rev-parse", "--short", "HEAD")
    dirty = git("status", "--porcelain", "--untracked-files=no")
    log(f"version {version}, commit {commit}{' (uncommitted changes!)' if dirty else ''}")

    if not args.skip_build:
        if not args.unity.exists():
            sys.exit(f"Unity not found: {args.unity} (pass --unity or set UNITY)")
        for target in TARGETS:
            build(target, args.unity)

    out = release_dir(version)
    if out.exists():
        shutil.rmtree(out)
    stage = out / "stage"
    stage.mkdir(parents=True)

    mac_zip = package_mac(version, commit, stage, out)
    win_zip = package_windows(version, commit, stage, out)
    web_zip, pages = package_webgl(version, out)
    shutil.rmtree(stage)
    zips = [mac_zip, win_zip, web_zip]
    sums = sha256sums(zips, out)
    notes = release_notes(version, out)

    log(f"done: {out.relative_to(ROOT)}/")
    for path in [*zips, pages, sums, notes]:
        log(f"  {path.name + ('/' if path.is_dir() else ''):<36} {human_size(tree_size(path)):>10}")
    log("next: python3 Tools/Release/publish.py pages   (dry run; --push to publish)")


if __name__ == "__main__":
    main()
