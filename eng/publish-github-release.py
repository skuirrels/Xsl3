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
NUGET_VISIBILITY_SECONDS = 60 * 60
GITHUB_VISIBILITY_SECONDS = 3 * 60
POLL_SECONDS = 10


class VisibilityPending(Exception):
    """A transient read failure or incomplete published state."""


def read_timeout(deadline, limit):
    remaining = deadline - time.monotonic()
    if remaining <= 0:
        raise VisibilityPending("The visibility deadline elapsed before the read could start")
    return min(limit, remaining)


def read_public(url, deadline):
    request = Request(url, headers={"User-Agent": "Xsl3-release", "Cache-Control": "no-cache"})
    with urlopen(request, timeout=read_timeout(deadline, 20)) as response:
        return response.read()


def wait_for_visibility(check, description, deadline):
    attempts = 0
    started = time.monotonic()
    next_report = started
    last_error = "No check started before the visibility deadline"
    while time.monotonic() < deadline:
        attempts += 1
        try:
            result = check(deadline)
        except HTTPError as error:
            error.close()
            if error.code not in (404, 408, 429, 500, 502, 503, 504):
                raise
            last_error = f"HTTP {error.code} {error.reason}"
        except (VisibilityPending, URLError, TimeoutError, subprocess.TimeoutExpired) as error:
            last_error = str(error)
        else:
            if time.monotonic() < deadline:
                return result
            last_error = "The check completed after the visibility deadline"
            break

        now = time.monotonic()
        seconds_left = deadline - now
        if seconds_left <= 0:
            break
        if now >= next_report:
            print(f"Waiting for {description} (check {attempts}). Last observation: {last_error}", flush=True)
            next_report = now + 5 * 60
        # Keep short waits responsive. Only NuGet has a budget longer than five minutes.
        interval = POLL_SECONDS if now - started < 5 * 60 else 60
        time.sleep(min(interval, seconds_left))
    raise RuntimeError(f"Timed out verifying {description} after {attempts} checks. Last observation: {last_error}")


def package_payload(data):
    # NuGet adds a repository signature to the archive it serves.
    with ZipFile(BytesIO(data)) as archive:
        return {name: sha256(archive.read(name)).digest() for name in archive.namelist()
                if name != ".signature.p7s"}


def verify_nuget(packages, version):
    deadline = time.monotonic() + NUGET_VISIBILITY_SECONDS
    for package_id in PACKAGE_IDS:
        expected = package_payload((packages / f"{package_id}.{version}.nupkg").read_bytes())
        name, lower_version = package_id.lower(), version.lower()
        url = f"https://api.nuget.org/v3-flatcontainer/{name}/{lower_version}/{name}.{lower_version}.nupkg"

        def matches(deadline):
            if package_payload(read_public(url, deadline)) != expected:
                raise RuntimeError(f"Public NuGet payload differs from the tagged build for {package_id} {version}")

        wait_for_visibility(matches, f"NuGet package {package_id} {version}", deadline)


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
    pending = []
    for asset in release["assets"]:
        name, state, digest = asset["name"], asset["state"], asset.get("digest")
        if name in actual or name not in expected:
            raise RuntimeError(f"Unexpected GitHub release asset: {name}")
        if digest and digest != f"sha256:{expected[name]}":
            raise RuntimeError(f"Mismatched GitHub release asset digest: {name}")
        if state != "uploaded":
            pending.append(f"{name} is {state}")
        elif not digest:
            pending.append(f"{name} has no digest yet")
        actual.add(name)
    if pending:
        raise VisibilityPending(", ".join(pending))
    return sorted(expected.keys() - actual)


def require_assets(missing):
    if missing:
        raise VisibilityPending("Missing assets: " + ", ".join(missing))


def gh(*args, timeout=None, stderr=None):
    return subprocess.check_output(("gh", *args), text=True, timeout=timeout, stderr=stderr)


def read_releases(repository, deadline):
    try:
        payload = gh("api", "--paginate", "--slurp", f"repos/{repository}/releases?per_page=100",
                     timeout=read_timeout(deadline, 60), stderr=subprocess.PIPE)
    except subprocess.CalledProcessError as error:
        diagnostic = (error.stderr or "").strip()
        status = re.search(r"\(HTTP (\d{3})\)\s*$", diagnostic)
        # A non-JSON error response can leave gh with only the HTTP status.
        if not status:
            status = re.fullmatch(r"gh: HTTP (\d{3})", diagnostic)
        if status:
            code = int(status[1])
            transient = code in (408, 429) or 500 <= code <= 599
        else:
            # Recognize Go transport errors from gh's GET. Unknown CLI and
            # authentication failures must stop instead of looking like propagation.
            transport = diagnostic.removeprefix("gh: ")
            transient = transport.startswith(('Get "https://', 'net/http:', 'read tcp ', 'dial tcp ')) and re.search(
                r'i/o timeout|TLS handshake timeout|connection (?:reset by peer|refused|timed out)'
                r'|temporary failure in name resolution|unexpected EOF|: EOF$|Client.Timeout exceeded',
                transport, re.IGNORECASE) is not None
        if transient:
            raise VisibilityPending(diagnostic) from error
        raise RuntimeError(f"GitHub authenticated release list failed: {diagnostic or error}") from error

    pages = json.loads(payload)
    if not isinstance(pages, list) or not pages or any(not isinstance(page, list) for page in pages):
        raise RuntimeError("Malformed authenticated GitHub release list")
    return [release for page in pages for release in page]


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

    def visible(deadline):
        release = json.loads(read_public(f"{root}/tags/{tag}", deadline))
        if release["tag_name"] != tag or release["prerelease"] != prerelease:
            raise RuntimeError(f"Unexpected public GitHub release for {tag}")
        missing = missing_assets(release, expected)
        if release["draft"] or not release["published_at"]:
            raise VisibilityPending(f"{tag} is still a draft or has no publication timestamp")
        require_assets(missing)
        if latest:
            public_latest = json.loads(read_public(f"{root}/latest", deadline))["tag_name"]
            if stable_version(public_latest) < stable_version(tag):
                raise VisibilityPending(f"GitHub Latest still points to {public_latest}")

    wait_for_visibility(visible, f"public GitHub release {tag}", time.monotonic() + GITHUB_VISIBILITY_SECONDS)


def publish(repository, tag, packages, notes):
    match = VERSION_TAG.fullmatch(tag)
    if not match:
        raise ValueError(f"Invalid release tag: {tag}")
    version, prerelease = tag[1:], bool(match[4])
    expected = release_assets(packages, version)
    verify_nuget(packages, version)

    # Only the first successful listing may authorize creation. Once a draft
    # has been seen, a later missing result is a visibility delay.
    first_listing = True

    def asset_snapshot(deadline):
        nonlocal first_listing
        all_releases = read_releases(repository, deadline)
        release = release_for(all_releases, tag)
        can_create = first_listing
        first_listing = False
        if release is None:
            if can_create:
                return None
            raise VisibilityPending(f"No GitHub release for {tag} in the authenticated list")
        if release["prerelease"] != prerelease:
            raise RuntimeError(f"GitHub prerelease status does not match {tag}")
        return release, missing_assets(release, expected), all_releases

    snapshot = wait_for_visibility(asset_snapshot, f"authenticated GitHub release list for {tag}",
                                   time.monotonic() + GITHUB_VISIBILITY_SECONDS)
    if snapshot is None:
        notes_args = ("--notes-file", str(notes)) if notes.is_file() else ("--generate-notes",)
        gh("release", "create", tag, "-R", repository, "--verify-tag", "--draft",
           f"--prerelease={str(prerelease).lower()}", "--title", f"Xsl3 {version}", *notes_args)
        snapshot = wait_for_visibility(asset_snapshot, f"GitHub draft and asset metadata for {tag}",
                                       time.monotonic() + GITHUB_VISIBILITY_SECONDS)

    release, missing, all_releases = snapshot
    if release["draft"] and missing:
        gh("release", "upload", tag, "-R", repository, *(str(packages / name) for name in missing))

    if missing:
        def complete_assets(deadline):
            snapshot = asset_snapshot(deadline)
            require_assets(snapshot[1])
            return snapshot

        release, _, all_releases = wait_for_visibility(
            complete_assets, f"GitHub release assets for {tag}", time.monotonic() + GITHUB_VISIBILITY_SECONDS)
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
