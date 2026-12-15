#!/usr/bin/env python3
# tako:run python3 Tools/Release/publish.py pages
"""
Publish what build_release.py made. Every command is a dry run unless --push is given.

    python3 Tools/Release/publish.py pages            # make the gh-pages commit locally and check it
    python3 Tools/Release/publish.py pages --push     # force-push it to origin/gh-pages, turn Pages on if off
    python3 Tools/Release/publish.py github           # show the release that would be made
    python3 Tools/Release/publish.py github --push    # create GitHub release v<version> with the zips
    --version 1.0.0                                    # default: PlayerSettings > Version

GitHub Pages: the site lives on its own branch, gh-pages, which holds nothing but the WebGL build
(Builds/Release/<v>/pages). Each deploy is a single parentless commit that replaces the branch, so
old builds don't pile up in the repository's history. Git LFS is switched off for that tree by its
own .gitattributes (Pages doesn't serve LFS objects); the dry run proves every file went in as real
bytes. Nothing in the working tree or on main changes.

The release is created on the commit you are on (HEAD), which must already be on origin/main.
Needs `gh` signed in with push rights to the repository.
"""
import argparse
import json
import os
import pathlib
import subprocess
import sys
import tempfile

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
from common import (GITHUB_REPO, PAGES_URL, ROOT, asset_names, git, human_size,  # noqa: E402
                    project_version, release_dir)

LFS_POINTER = b"version https://git-lfs.github.com/spec/"


def log(msg: str) -> None:
    print(f"[publish] {msg}", flush=True)


def gh(*args, check=True) -> subprocess.CompletedProcess:
    return subprocess.run(["gh", *args], cwd=ROOT, capture_output=True, text=True, check=check)


# ---------------------------------------------------------------- pages

def pages_commit(pages: pathlib.Path, version: str) -> str:
    """Commit pages/ as a parentless commit with a throwaway index; the working tree is untouched."""
    git_dir = git("rev-parse", "--absolute-git-dir")
    with tempfile.TemporaryDirectory() as tmp:
        env = dict(os.environ, GIT_DIR=git_dir, GIT_WORK_TREE=str(pages), GIT_INDEX_FILE=str(pathlib.Path(tmp) / "index"))
        git("add", "--all", "--force", ".", cwd=pages, env=env)
        tree = git("write-tree", cwd=pages, env=env)
    source = git("rev-parse", "--short", "HEAD")
    return git("commit-tree", tree, "-m", f"BUPPA FES {version} (WebGL build of {source})")


def check_commit(commit: str, pages: pathlib.Path) -> tuple[int, int]:
    """Every file of pages/ is in the commit, byte for byte (no LFS pointer, no line-ending change)."""
    listing = git("ls-tree", "-r", "-l", "-z", commit).strip("\0").split("\0")
    in_commit = {}
    for entry in listing:
        meta, path = entry.split("\t", 1)
        _mode, _type, blob, size = meta.split()
        in_commit[path] = (blob, int(size))
    on_disk = {p.relative_to(pages).as_posix(): p for p in pages.rglob("*") if p.is_file()}
    if set(in_commit) != set(on_disk):
        sys.exit(f"commit and folder differ: {sorted(set(in_commit) ^ set(on_disk))}")
    total = 0
    for path, (blob, size) in in_commit.items():
        data = on_disk[path].read_bytes()
        if size != len(data) or data.startswith(LFS_POINTER):
            sys.exit(f"{path} did not go in as its own bytes (Git LFS or a text filter got in the way)")
        if git("hash-object", "--no-filters", str(on_disk[path])) != blob:
            sys.exit(f"{path}: blob differs from the file")
        total += size
    if "index.html" not in in_commit or ".nojekyll" not in in_commit:
        sys.exit("index.html or .nojekyll missing at the site root")
    return len(in_commit), total


def enable_pages() -> None:
    current = gh("api", f"repos/{GITHUB_REPO}/pages", check=False)
    wanted = {"branch": "gh-pages", "path": "/"}
    if current.returncode == 0:
        source = json.loads(current.stdout).get("source") or {}
        if source == wanted:
            log("GitHub Pages already serves gh-pages /")
            return
        gh("api", "-X", "PUT", f"repos/{GITHUB_REPO}/pages", "-f", "source[branch]=gh-pages", "-f", "source[path]=/")
        log(f"GitHub Pages source changed from {source} to gh-pages /")
    else:
        gh("api", "-X", "POST", f"repos/{GITHUB_REPO}/pages", "-f", "source[branch]=gh-pages", "-f", "source[path]=/")
        log("GitHub Pages turned on (branch gh-pages, folder /)")


def cmd_pages(version: str, push: bool) -> None:
    pages = release_dir(version) / "pages"
    if not (pages / "index.html").is_file():
        sys.exit(f"{pages} has no index.html: run Tools/Release/build_release.py first")
    commit = pages_commit(pages, version)
    files, total = check_commit(commit, pages)
    log(f"gh-pages commit {commit[:10]}: {files} files, {human_size(total)}, no LFS pointers")
    if not push:
        log("dry run: nothing pushed. Add --push to replace origin/gh-pages with this commit.")
        return
    subprocess.run(["git", "push", "--force", "origin", f"{commit}:refs/heads/gh-pages"], cwd=ROOT, check=True)
    enable_pages()
    log(f"pushed. The site updates in a minute or two: {PAGES_URL}")


# ---------------------------------------------------------------- github release

def cmd_github(version: str, push: bool) -> None:
    out = release_dir(version)
    files = [out / name for name in asset_names(version).values()] + [out / "SHA256SUMS.txt"]
    missing = [f for f in files if not f.is_file()]
    notes = out / "release-notes.md"
    if missing or not notes.is_file():
        sys.exit(f"missing {missing or notes}: run Tools/Release/build_release.py first")
    tag = f"v{version}"
    head = git("rev-parse", "HEAD")
    cmd = ["gh", "release", "create", tag, *map(str, files), "--repo", GITHUB_REPO, "--target", head,
           "--title", f"ぶっぱフェス {version}", "--notes-file", str(notes), "--latest"]
    for f in files:
        log(f"  {f.name:<36} {human_size(f.stat().st_size):>10}")
    log("command: " + " ".join(c if " " not in c else repr(c) for c in cmd))
    if not push:
        log(f"dry run: no release made. Add --push to create {tag} on {head[:10]}.")
        return
    subprocess.run(["git", "fetch", "origin", "main"], cwd=ROOT, check=True)
    if subprocess.run(["git", "merge-base", "--is-ancestor", head, "origin/main"], cwd=ROOT).returncode != 0:
        sys.exit(f"HEAD {head[:10]} is not on origin/main: merge and push first")
    if gh("release", "view", tag, "--repo", GITHUB_REPO, check=False).returncode == 0:
        sys.exit(f"release {tag} already exists (delete it, or bump the version)")
    subprocess.run(cmd, cwd=ROOT, check=True)
    log(f"released: https://github.com/{GITHUB_REPO}/releases/tag/{tag}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("what", choices=["pages", "github"])
    parser.add_argument("--push", action="store_true", help="really publish (default: dry run)")
    parser.add_argument("--version", default=None, help="default: PlayerSettings > Version")
    args = parser.parse_args()
    version = args.version or project_version()
    (cmd_pages if args.what == "pages" else cmd_github)(version, args.push)


if __name__ == "__main__":
    main()
