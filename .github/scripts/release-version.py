#!/usr/bin/env python3
"""Prepares a release for publish.yml's "Run workflow" button.

    release-version.py <version> <prerelease label> <date>

<version> is X.Y.Z, or empty for the <Version> in Directory.Build.props. <prerelease label> is, say,
preview.1, or empty for a stable release. The script sets <Version> (and the README's version badge,
if there is one) to X.Y.Z. For a stable release it also moves CHANGELOG.md's [Unreleased] notes under
a new "## [X.Y.Z] - <date>" heading. It prints the package version (X.Y.Z or X.Y.Z-label) and leaves
the files changed; the workflow commits them.
"""
import pathlib
import re
import sys

SEMVER = re.compile(r"^\d+\.\d+\.\d+$")
LABEL = re.compile(r"^[0-9A-Za-z]+(\.[0-9A-Za-z]+)*$")


def fail(message: str) -> None:
    print(f"::error::{message}", file=sys.stderr)
    sys.exit(1)


def main() -> None:
    version, label, date = (sys.argv[1:] + ["", "", ""])[:3]
    version, label = version.strip().lstrip("v"), label.strip().lstrip("-")

    props = pathlib.Path("Directory.Build.props")
    text = props.read_text()
    current = re.search(r"<Version>([^<]+)</Version>", text).group(1)
    version = version or current
    if not SEMVER.match(version):
        fail(f"Version '{version}' is not X.Y.Z")
    if label and not LABEL.match(label):
        fail(f"Prerelease label '{label}' is not like preview.1 or rc.2")
    props.write_text(text.replace(f"<Version>{current}</Version>", f"<Version>{version}</Version>"))

    readme = pathlib.Path("README.md")
    if readme.exists():
        readme.write_text(re.sub(r"(img\.shields\.io/badge/version-)[0-9.]+(-)", rf"\g<1>{version}\g<2>", readme.read_text()))

    changelog = pathlib.Path("CHANGELOG.md")
    if not label and changelog.exists():
        changelog.write_text(move_unreleased(changelog.read_text(), version, date))

    print(f"{version}-{label}" if label else version)


def move_unreleased(text: str, version: str, date: str) -> str:
    """Moves the notes under ## [Unreleased] into ## [version] - date (made, or completed if a
    heading for the version is already there), and points the version's link at its tag."""
    head = re.search(r"^## \[Unreleased\][^\n]*\n", text, re.M)
    if not head:
        return text
    after = text[head.end():]
    nxt = re.search(r"^## \[", after, re.M)
    notes = (after[: nxt.start()] if nxt else after).strip("\n")
    rest = after[nxt.start():] if nxt else ""

    notes = notes or "No notable changes."
    existing = re.match(rf"## \[{re.escape(version)}\][^\n]*\n", rest)
    if existing:
        body = rest[existing.end():]
        rest = f"## [{version}] - {date}\n\n" + (notes + "\n\n" if notes != "No notable changes." else "") + body.lstrip("\n")
    else:
        rest = f"## [{version}] - {date}\n\n" + notes + "\n\n" + rest
    text = text[: head.end()] + "\n" + rest

    repo = re.search(r"^\[Unreleased\]: (https://github\.com/[^/]+/[^/\s]+)/", text, re.M)
    if repo:
        url = repo.group(1)
        text = re.sub(r"^\[Unreleased\]: .*$", f"[Unreleased]: {url}/compare/v{version}...HEAD", text, flags=re.M)
        link = f"[{version}]: {url}/releases/tag/v{version}"
        if re.search(rf"^\[{re.escape(version)}\]: ", text, re.M):
            text = re.sub(rf"^\[{re.escape(version)}\]: .*$", link, text, flags=re.M)
        else:
            text = re.sub(r"^(\[Unreleased\]: .*)$", rf"\1\n{link}", text, flags=re.M)
    return text


if __name__ == "__main__":
    main()
