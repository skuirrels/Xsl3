#!/usr/bin/env python3
"""Finish the GitHub release after the protected NuGet publish job."""
import argparse
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
import re
import subprocess
import time
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen
from zipfile import ZipFile

PACKAGE_IDS = ("Xsl3", "Xsl3.Build", "Xsl3.Cli")
VERSION_TAG = re.compile(r"v(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.-]+))?")


def read_public(url):
    request = Request(url, headers={"User-Agent": "Xsl3-release", "Cache-Control": "no-cache"})
    with urlopen(request, timeout=20) as response:
        return response.read()


def wait_for_public(check, description):
    deadline = time.monotonic() + 180
    while True:
        try:
            if check():
                return
        except HTTPError as error:
            error.close()
            if error.code not in (404, 408, 429, 500, 502, 503, 504):
                raise
        except (URLError, TimeoutError):
            pass
        if time.monotonic() >= deadline:
            raise RuntimeError(f"Timed out verifying {description}")
        time.sleep(5)


def package_payload(data):
    # NuGet adds a repository signature to the archive it serves.
    with ZipFile(BytesIO(data)) as archive:
        return {name: sha256(archive.read(name)).digest() for name in archive.namelist()
                if name != ".signature.p7s"}


def verify_nuget(packages, version):
    for package_id in PACKAGE_IDS:
        expected = package_payload((packages / f"{package_id}.{version}.nupkg").read_bytes())
        name, lower_version = package_id.lower(), version.lower()
        url = f"https://api.nuget.org/v3-flatcontainer/{name}/{lower_version}/{name}.{lower_version}.nupkg"

        def matches():
            if package_payload(read_public(url)) != expected:
                raise RuntimeError(f"Public NuGet payload differs from the tagged build for {package_id} {version}")
            return True

        wait_for_public(matches, f"NuGet package {package_id} {version}")


def release_assets(packages, version):
    names = {f"{name}.{version}.nupkg" for name in PACKAGE_IDS} | {f"Xsl3.{version}.snupkg"}
    actual = {path.name for path in packages.iterdir() if path.suffix in (".nupkg", ".snupkg")}
    if actual != names:
        raise RuntimeError(f"Unexpected tagged artifact files: {sorted(actual ^ names)}")
    digests = {name: sha256((packages / name).read_bytes()).hexdigest() for name in sorted(names)}
    manifest = packages / "SHA256SUMS"
    manifest.write_bytes("".join(f"{digest}  {name}\n" for name, digest in digests.items()).encode("ascii"))
    digests[manifest.name] = sha256(manifest.read_bytes()).hexdigest()
    return digests


def missing_assets(release, expected):
    actual = set()
    for asset in release["assets"]:
        name = asset["name"]
        if (name in actual or name not in expected or asset["state"] != "uploaded"
                or asset.get("digest") != f"sha256:{expected[name]}"):
            raise RuntimeError(f"Unexpected or mismatched GitHub release asset: {name}")
        actual.add(name)
    return sorted(expected.keys() - actual)


def gh(*args):
    return subprocess.check_output(("gh", *args), text=True)


def release_for(releases, tag):
    matches = [release for release in releases if release["tag_name"] == tag]
    if len(matches) > 1:
        raise RuntimeError(f"Multiple GitHub releases use tag {tag}")
    return matches[0] if matches else None


def stable_version(tag):
    match = VERSION_TAG.fullmatch(tag)
    return tuple(map(int, match.groups()[:3])) if match and not match[4] else ()


def verify_github(repository, tag, prerelease, latest, expected):
    root = f"https://api.github.com/repos/{repository}/releases"

    def visible():
        release = json.loads(read_public(f"{root}/tags/{tag}"))
        if release["draft"] or not release["published_at"]:
            return False
        if release["tag_name"] != tag or release["prerelease"] != prerelease:
            raise RuntimeError(f"Unexpected public GitHub release for {tag}")
        if missing_assets(release, expected):
            return False
        if latest:
            public_latest = json.loads(read_public(f"{root}/latest"))
            return stable_version(public_latest["tag_name"]) >= stable_version(tag)
        return True

    wait_for_public(visible, f"public GitHub release {tag}")


def publish(repository, tag, packages, notes):
    match = VERSION_TAG.fullmatch(tag)
    if not match:
        raise ValueError(f"Invalid release tag: {tag}")
    version, prerelease = tag[1:], bool(match[4])
    expected = release_assets(packages, version)
    verify_nuget(packages, version)

    def releases():
        pages = json.loads(gh("api", "--paginate", "--slurp", f"repos/{repository}/releases?per_page=100"))
        return [release for page in pages for release in page]

    release = release_for(releases(), tag)
    if release is None:
        notes_args = ("--notes-file", str(notes)) if notes.is_file() else ("--generate-notes",)
        gh("release", "create", tag, "-R", repository, "--verify-tag", "--draft",
           f"--prerelease={str(prerelease).lower()}", "--title", f"Xsl3 {version}", *notes_args)
        release = release_for(releases(), tag)
        if release is None:
            raise RuntimeError(f"GitHub draft {tag} is not visible to the workflow")

    if release["prerelease"] != prerelease:
        raise RuntimeError(f"GitHub prerelease status does not match {tag}")
    missing = missing_assets(release, expected)
    if release["draft"] and missing:
        gh("release", "upload", tag, "-R", repository, *(str(packages / name) for name in missing))

    all_releases = releases()
    release = release_for(all_releases, tag)
    if release is None or missing_assets(release, expected):
        raise RuntimeError(f"GitHub release {tag} is missing assets")
    latest = not prerelease and not any(
        not other["draft"] and not other["prerelease"]
        and stable_version(other["tag_name"]) > stable_version(tag)
        for other in all_releases
    )
    if release["draft"]:
        gh("release", "edit", tag, "-R", repository, "--draft=false", f"--latest={str(latest).lower()}")
    verify_github(repository, tag, prerelease, latest, expected)
    print(f"Verified NuGet packages and public GitHub release https://github.com/{repository}/releases/tag/{tag}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repository", required=True)
    parser.add_argument("--tag", required=True)
    parser.add_argument("--packages", required=True, type=Path)
    parser.add_argument("--notes", required=True, type=Path)
    args = parser.parse_args()
    publish(args.repository, args.tag, args.packages.resolve(), args.notes)


if __name__ == "__main__":
    main()
