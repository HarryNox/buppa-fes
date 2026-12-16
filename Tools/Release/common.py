"""Shared paths and helpers for build_release.py and publish.py (not run on its own)."""
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
BUILDS = ROOT / "Builds"
RELEASE_ROOT = BUILDS / "Release"
GAME_SLUG = "buppa-fes"
GITHUB_REPO = "HarryNox/buppa-fes"
PAGES_URL = "https://harrynox.github.io/buppa-fes/"
RELEASES_URL = f"https://github.com/{GITHUB_REPO}/releases/latest"


def project_version() -> str:
    """PlayerSettings > Version (bundleVersion), the one the players show."""
    text = (ROOT / "ProjectSettings/ProjectSettings.asset").read_text(encoding="utf-8")
    match = re.search(r"^\s*bundleVersion:\s*(\S+)\s*$", text, re.MULTILINE)
    if not match:
        sys.exit("bundleVersion not found in ProjectSettings/ProjectSettings.asset")
    return match.group(1)


def release_dir(version: str) -> pathlib.Path:
    return RELEASE_ROOT / version


def asset_names(version: str) -> dict:
    return {
        "mac": f"{GAME_SLUG}-{version}-mac.zip",
        "windows": f"{GAME_SLUG}-{version}-windows.zip",
        "webgl": f"{GAME_SLUG}-{version}-webgl.zip",
    }


def git(*args, cwd=ROOT, env=None, check=True) -> str:
    result = subprocess.run(["git", *args], cwd=cwd, env=env, check=check,
                            capture_output=True, text=True)
    return result.stdout.strip()


def human_size(n: int) -> str:
    for unit in ("B", "KB", "MB", "GB"):
        if n < 1024 or unit == "GB":
            return f"{n:.1f} {unit}" if unit != "B" else f"{n} B"
        n /= 1024
    return f"{n:.1f} GB"


def tree_size(path: pathlib.Path) -> int:
    if path.is_file():
        return path.stat().st_size
    return sum(p.stat().st_size for p in path.rglob("*") if p.is_file() and not p.is_symlink())
