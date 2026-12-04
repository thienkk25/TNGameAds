#!/usr/bin/env python3
"""
Validates the TNGameAds UPM package without Unity. (Kiểm tra package UPM mà không cần Unity.)

  python3 .github/scripts/validate_package.py                  # all checks (mọi kiểm tra)
  python3 .github/scripts/validate_package.py --tag v1.1.0     # + tag matches package.json version
  python3 .github/scripts/validate_package.py --release-notes  # print the CHANGELOG section of the current version
  python3 .github/scripts/validate_package.py --root path/to/package   # check another checkout (kiểm tra thư mục khác)

Checks (Kiểm tra):
  - package.json: valid JSON, required fields, SemVer version, samples exist
  - CHANGELOG.md has an entry for the package version
  - every asset has a .meta, no orphan .meta, GUIDs valid and unique (required for Git installs)
  - every .asmdef / .json parses
"""
import argparse
import json
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SEMVER = re.compile(r"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$")
GUID = re.compile(r"^guid: ([0-9a-f]{32})\s*$", re.MULTILINE)
REQUIRED_FIELDS = ("name", "version", "displayName", "unity", "description")

errors = []


def error(message):
    errors.append(message)


def rel(path):
    return os.path.relpath(path, ROOT)


def is_ignored(name):
    """Unity ignores hidden files/folders and names ending with '~'. (Unity bỏ qua file ẩn và tên kết thúc bằng ~.)"""
    return name.startswith(".") or name.endswith("~") or name == "cvs" or name.endswith(".tmp")


def load_package():
    path = os.path.join(ROOT, "package.json")
    try:
        with open(path, encoding="utf-8") as f:
            package = json.load(f)
    except (OSError, ValueError) as e:
        error(f"package.json: {e}")
        return None

    for field in REQUIRED_FIELDS:
        if not package.get(field):
            error(f"package.json: missing '{field}'")
    version = package.get("version", "")
    if version and not SEMVER.match(version):
        error(f"package.json: version '{version}' is not SemVer (x.y.z)")
    if not re.match(r"^[a-z0-9-]+(\.[a-z0-9-]+)+$", package.get("name", "")):
        error(f"package.json: name '{package.get('name')}' must be reverse-domain, lowercase (com.company.package)")
    for sample in package.get("samples", []):
        sample_path = os.path.join(ROOT, sample.get("path", ""))
        if not os.path.isdir(sample_path):
            error(f"package.json: sample path '{sample.get('path')}' does not exist")
    return package


def changelog_section(version):
    path = os.path.join(ROOT, "CHANGELOG.md")
    try:
        with open(path, encoding="utf-8") as f:
            text = f.read()
    except OSError as e:
        error(f"CHANGELOG.md: {e}")
        return None

    match = re.search(r"^## \[" + re.escape(version) + r"\][^\n]*\n(.*?)(?=^## \[|\Z)", text, re.MULTILINE | re.DOTALL)
    return match.group(1).strip() if match else None


def check_meta_files():
    guids = {}
    for directory, dirs, files in os.walk(ROOT):
        # Don't descend into folders Unity ignores. (Không duyệt thư mục Unity bỏ qua.)
        dirs[:] = sorted(d for d in dirs if not is_ignored(d))
        names = set(files) | set(dirs)

        for name in sorted(names):
            if name.endswith(".meta") or is_ignored(name):
                continue
            if directory == ROOT and name in ("node_modules",):
                continue
            if name + ".meta" not in files:
                error(f"missing meta: {rel(os.path.join(directory, name))}.meta")

        for name in sorted(files):
            if not name.endswith(".meta") or is_ignored(name):
                continue
            asset = name[: -len(".meta")]
            if asset not in names:
                error(f"orphan meta (asset deleted?): {rel(os.path.join(directory, name))}")
                continue
            path = os.path.join(directory, name)
            with open(path, encoding="utf-8") as f:
                match = GUID.search(f.read())
            if not match:
                error(f"meta without a valid guid: {rel(path)}")
                continue
            guid = match.group(1)
            if guid in guids:
                error(f"duplicate guid {guid}: {rel(path)} and {guids[guid]}")
            guids[guid] = rel(path)
    return len(guids)


def check_json_files():
    count = 0
    for directory, dirs, files in os.walk(ROOT):
        dirs[:] = [d for d in dirs if not d.startswith(".")]
        for name in files:
            if name.endswith((".asmdef", ".asmref")) or (name.endswith(".json") and not name.startswith(".")):
                path = os.path.join(directory, name)
                try:
                    with open(path, encoding="utf-8") as f:
                        json.load(f)
                    count += 1
                except ValueError as e:
                    error(f"invalid JSON in {rel(path)}: {e}")
    return count


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--tag", help="git tag that must match the package version, e.g. v1.1.0")
    parser.add_argument("--root", help="package folder (default: this repository)")
    parser.add_argument("--release-notes", action="store_true", help="print the CHANGELOG section and exit")
    args = parser.parse_args()
    if args.root:
        global ROOT
        ROOT = os.path.abspath(args.root)

    package = load_package()
    version = package.get("version") if package else None

    if args.release_notes:
        notes = changelog_section(version) if version else None
        if not notes:
            print(f"CHANGELOG.md has no section for {version}", file=sys.stderr)
            return 1
        print(notes)
        return 0

    if version:
        if changelog_section(version) is None:
            error(f"CHANGELOG.md: no '## [{version}]' section")
        if args.tag and args.tag.lstrip("v") != version:
            error(f"tag '{args.tag}' does not match package.json version '{version}'")

    metas = check_meta_files()
    jsons = check_json_files()

    if errors:
        for message in errors:
            print(f"::error::{message}" if os.environ.get("GITHUB_ACTIONS") else f"ERROR: {message}")
        print(f"\n{len(errors)} problem(s) found. (Tìm thấy {len(errors)} lỗi.)")
        return 1

    print(f"OK: {package['name']}@{version} — {metas} meta files, {jsons} JSON files. (Package hợp lệ.)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
