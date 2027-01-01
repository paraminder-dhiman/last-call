"""Packs a built plugin and writes the list of versions that Jellyfin reads as a plugin repository.

python3 tools/release.py <tag> <owner/repo> <folder with the build> <list so far, may be missing> <folder for the result>
"""
import hashlib
import json
import re
import sys
import zipfile
from datetime import datetime, timezone
from pathlib import Path

GUID = "61c715d2-11d6-40db-b9fa-ac9eb1efff49"
TARGET_ABI = "12.4.0.0"  # the oldest Jellyfin this build runs on
DLL = "Jellyfin.Plugin.LastCall.dll"
ABOUT = {
    "guid": GUID,
    "name": "Last Call",
    "overview": "See what is leaving soon, and vote on what goes next.",
    "description": "Adds a Leaving soon row to the home page, with the days left on every poster. Users can ask for a removal, vote, or ask to keep a title, and the admin decides. They can also report a bad copy, and the admin has Radarr or Sonarr replace it. With a history and optional messages to Discord. Needs Maintainerr and the File Transformation plugin.",
    "owner": "paraminder-dhiman",
    "category": "General",
}


def main(tag, repo, build, old, out):
    if not re.fullmatch(r"v\d+\.\d+\.\d+", tag):
        sys.exit(f"The tag {tag} should look like v0.1.0")
    version = tag[1:] + ".0"
    written = re.search(r"<Version>(.+?)</Version>", Path("Directory.Build.props").read_text("utf-8")).group(1)
    if written != version:
        sys.exit(f"The tag says {version}, but Directory.Build.props says {written}. Change one of them.")
    changes = re.search(rf"^## {re.escape(tag[1:])}\b.*?\n(.*?)(?=^## |\Z)", Path("CHANGELOG.md").read_text("utf-8"), re.S | re.M)
    if not changes:
        sys.exit(f"CHANGELOG.md has no part for {tag[1:]}")
    notes = changes.group(1).strip()
    now = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")

    out = Path(out)
    out.mkdir(exist_ok=True)
    package = out / f"last-call_{version}.zip"
    # meta.json lets the zip be unpacked into the plugins folder by hand, too.
    meta = {**ABOUT, "version": version, "targetAbi": TARGET_ABI, "timestamp": now, "changelog": notes, "assemblies": [DLL]}
    with zipfile.ZipFile(package, "w", zipfile.ZIP_DEFLATED) as z:
        z.write(Path(build) / DLL, DLL)
        z.writestr("meta.json", json.dumps(meta, indent=2, ensure_ascii=False))

    versions = json.loads(Path(old).read_text("utf-8"))[0]["versions"] if Path(old).exists() else []
    versions = [v for v in versions if v["version"] != version]
    versions.insert(0, {
        "version": version,
        "changelog": notes,
        "targetAbi": TARGET_ABI,
        "sourceUrl": f"https://github.com/{repo}/releases/download/{tag}/{package.name}",
        "checksum": hashlib.md5(package.read_bytes()).hexdigest(),  # Jellyfin asks for MD5
        "timestamp": now,
    })
    (out / "manifest.json").write_text(json.dumps([{**ABOUT, "versions": versions}], indent=2, ensure_ascii=False) + "\n", "utf-8")
    (out / "notes.md").write_text(notes + "\n", "utf-8")
    print(f"{package.name} is ready, with {len(versions)} version(s) in the list.")


if __name__ == "__main__":
    main(*sys.argv[1:])
