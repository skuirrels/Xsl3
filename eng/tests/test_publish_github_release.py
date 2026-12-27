import importlib.util
from hashlib import sha256
from io import BytesIO
import json
import subprocess
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import MagicMock, patch
from urllib.error import HTTPError
from zipfile import ZipFile

script = Path(__file__).resolve().parents[1] / "publish-github-release.py"
spec = importlib.util.spec_from_file_location("publisher", script)
publisher = importlib.util.module_from_spec(spec)
spec.loader.exec_module(publisher)


def package(data, signature=None):
    stream = BytesIO()
    with ZipFile(stream, "w") as archive:
        archive.writestr("lib/engine.dll", data)
        if signature:
            archive.writestr(".signature.p7s", signature)
    return stream.getvalue()


class FakeClock:
    def __init__(self, test):
        self.seconds = 0
        self.sleep = test.enterContext(patch.object(publisher.time, "sleep", side_effect=self.advance))
        test.enterContext(patch.object(publisher.time, "monotonic", side_effect=lambda: self.seconds))

    def advance(self, seconds):
        self.seconds += seconds



class ReleaseTests(unittest.TestCase):
    def setUp(self):
        self.tmp = TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.packages = Path(self.tmp.name)
        self.tag = "v1.3.6"
        self.repository = "owner/repo"
        self.release = None
        self.release_snapshot = lambda release: release
        self.clock = FakeClock(self)
        self.other = []
        self.commands = []
        self.notes = self.packages / "notes.md"
        self.notes.write_text("Release notes\n")
        for id in publisher.PACKAGE_IDS:
            (self.packages / f"{id}.1.3.6.nupkg").write_bytes(package(id.encode()))
        (self.packages / "Xsl3.1.3.6.snupkg").write_bytes(package(b"symbols"))
        self.mock_gh = patch.object(publisher, "gh", side_effect=self.github).start()
        self.nuget = patch.object(publisher, "verify_nuget").start()
        self.verify = patch.object(publisher, "verify_github").start()
        self.addCleanup(patch.stopall)

    def github(self, *args, **kwargs):
        self.assertTrue(self.nuget.called, "GitHub cannot be modified before NuGet verification")
        if args[0] == "api":
            self.assertEqual(subprocess.PIPE, kwargs["stderr"])
            self.assertGreater(kwargs["timeout"], 0)
            snapshot = self.release_snapshot(self.release)
            return json.dumps([self.other, [snapshot] if snapshot else []])

        self.commands.append(args)
        if args[:2] == ("release", "create"):
            self.release = dict(tag_name=self.tag, draft=True, prerelease="--prerelease=true" in args, assets=[])
        elif args[:2] == ("release", "upload"):
            for path in map(Path, args[5:]):
                self.release["assets"].append(dict(
                    name=path.name, state="uploaded", digest=f"sha256:{sha256(path.read_bytes()).hexdigest()}"))
        elif args[:2] == ("release", "edit"):
            self.assertEqual(("release", "edit", self.tag, "-R", self.repository, "--draft=false"), args[:6])
            self.release["draft"] = False
        else:
            self.fail(f"Unexpected command: {args}")

    def publish(self):
        publisher.publish(self.repository, self.tag, self.packages, self.notes)

    def test_create_publish_and_retry(self):
        self.publish()
        self.assertEqual(["create", "upload", "edit"], [command[1] for command in self.commands])
        self.assertIn("--verify-tag", self.commands[0])
        self.assertIn(str(self.notes), self.commands[0])
        self.assertIn("--latest=true", self.commands[-1])
        self.assertFalse(self.release["draft"])
        self.assertEqual(5, len(self.release["assets"]))
        self.assertTrue(self.verify.call_args.args[3])
        self.commands.clear()
        self.publish()
        self.assertEqual([], self.commands)
        self.assertEqual(2, self.verify.call_count)

    def test_waits_for_draft_asset_states_and_missing_digests_without_repeating_writes(self):
        delays = iter(("draft", "visible", "asset", "uploading", "digest", "visible"))

        def lag(release):
            if release is None:
                return None
            stage = next(delays)
            if stage == "draft":
                return None
            if stage == "asset":
                return dict(release, assets=release["assets"][:-1])
            if stage == "uploading":
                return dict(release, assets=[dict(release["assets"][0], state="new", digest=None), *release["assets"][1:]])
            if stage == "digest":
                return dict(release, assets=[dict(release["assets"][0], digest=None), *release["assets"][1:]])
            return release

        self.release_snapshot = lag
        self.publish()

        self.assertEqual(["create", "upload", "edit"], [command[1] for command in self.commands])
        self.assertEqual(4, self.clock.sleep.call_count)
        self.assertEqual(5, len(self.release["assets"]))

    def test_transient_authenticated_reads_before_and_after_mutations(self):
        failures = iter((
            "gh: API rate limit exceeded (HTTP 429)",
            'Get "https://api.github.com/repos/owner/repo/releases": dial tcp: i/o timeout',
            "gh: Bad Gateway (HTTP 502)",
        ))
        observed_stages = set()

        def transient(release):
            stage = self.commands[-1][1] if self.commands else "before create"
            if stage not in observed_stages:
                observed_stages.add(stage)
                raise subprocess.CalledProcessError(1, "gh api", stderr=next(failures))
            return release

        self.release_snapshot = transient
        self.publish()

        self.assertEqual({"before create", "create", "upload"}, observed_stages)
        self.assertEqual(["create", "upload", "edit"], [command[1] for command in self.commands])
        self.assertEqual(3, self.clock.sleep.call_count)

    def test_bare_authenticated_http_status(self):
        for code in (429, 502, 403):
            with self.subTest(code=code):
                self.mock_gh.reset_mock()
                self.mock_gh.side_effect = subprocess.CalledProcessError(
                    1, "gh api", stderr=f"gh: HTTP {code}\n")
                error = RuntimeError if code == 403 else publisher.VisibilityPending
                with self.assertRaisesRegex(error, f"HTTP {code}"):
                    publisher.read_releases(self.repository, self.clock.seconds + 5)
                self.mock_gh.assert_called_once()

    def test_authenticated_permission_failure_never_retries_or_creates(self):
        self.mock_gh.side_effect = subprocess.CalledProcessError(
            1, "gh api", stderr="gh: Resource not accessible by integration (HTTP 403)")
        with self.assertRaisesRegex(RuntimeError, "GitHub authenticated release list failed.*HTTP 403"):
            self.publish()
        self.mock_gh.assert_called_once()
        self.clock.sleep.assert_not_called()
        self.assertEqual([], self.commands)

    def test_write_failure_is_not_retried(self):
        def fail_create(*args, **kwargs):
            if args[0] == "api":
                return self.github(*args, **kwargs)
            self.commands.append(args)
            raise subprocess.CalledProcessError(1, "gh release create", stderr="gh: Bad Gateway (HTTP 502)")

        self.mock_gh.side_effect = fail_create
        with self.assertRaises(subprocess.CalledProcessError):
            self.publish()
        self.clock.sleep.assert_not_called()
        self.assertEqual(["create"], [command[1] for command in self.commands])

    def test_malformed_authenticated_payload_never_retries_or_creates(self):
        self.mock_gh.side_effect = None
        self.mock_gh.return_value = "{}"
        with self.assertRaisesRegex(RuntimeError, "Malformed authenticated GitHub release list"):
            self.publish()
        self.mock_gh.assert_called_once()
        self.clock.sleep.assert_not_called()
        self.assertEqual([], self.commands)

    def test_authenticated_read_timeout_uses_remaining_budget(self):
        with patch.object(publisher, "GITHUB_VISIBILITY_SECONDS", 5):
            def timed_out(*args, **kwargs):
                self.clock.advance(kwargs["timeout"])
                raise subprocess.TimeoutExpired("gh api", kwargs["timeout"])

            self.mock_gh.side_effect = timed_out
            with self.assertRaisesRegex(RuntimeError, "authenticated GitHub release list.*timed out after 5 seconds"):
                self.publish()
        self.mock_gh.assert_called_once()
        self.assertEqual(5, self.mock_gh.call_args.kwargs["timeout"])

    def test_asset_timeout_names_missing_asset_and_never_publishes(self):
        self.release_snapshot = lambda release: (dict(release, assets=release["assets"][:-1])
                                                  if release and release["assets"] else release)
        with patch.object(publisher, "GITHUB_VISIBILITY_SECONDS", 25):
            with self.assertRaisesRegex(RuntimeError, "Timed out verifying GitHub release assets.*Last observation: Missing assets:"):
                self.publish()

        self.assertEqual(["create", "upload"], [command[1] for command in self.commands])
        self.assertEqual(25, self.clock.seconds)
        self.verify.assert_not_called()

    def test_wrong_digest_after_upload_fails_without_retry(self):
        def mismatch(release):
            if release and release["assets"]:
                return dict(release, assets=[dict(release["assets"][0], state="new", digest="sha256:wrong")])
            return release

        self.release_snapshot = mismatch
        with self.assertRaisesRegex(RuntimeError, "Mismatched GitHub release asset digest"):
            self.publish()

        self.clock.sleep.assert_not_called()
        self.assertEqual(["create", "upload"], [command[1] for command in self.commands])
        self.verify.assert_not_called()

    def test_fill_existing_draft_without_reuploading_good_assets(self):
        expected = publisher.release_assets(self.packages, self.tag[1:])
        name = "Xsl3.1.3.6.nupkg"
        self.release = dict(tag_name=self.tag, draft=True, prerelease=False, assets=[
            dict(name=name, state="uploaded", digest=f"sha256:{expected[name]}")])
        self.publish()
        self.assertEqual(["upload", "edit"], [command[1] for command in self.commands])
        self.assertNotIn(str(self.packages / name), self.commands[0])
        self.assertEqual(5, len(self.release["assets"]))

    def test_nuget_failure_stops_before_github(self):
        self.nuget.side_effect = RuntimeError("NuGet unavailable")
        with self.assertRaisesRegex(RuntimeError, "NuGet unavailable"):
            self.publish()
        self.mock_gh.assert_not_called()
        self.verify.assert_not_called()

    def test_refuse_to_overwrite_wrong_asset(self):
        self.release = dict(tag_name=self.tag, draft=True, prerelease=False, assets=[
            dict(name="Xsl3.1.3.6.nupkg", state="uploaded", digest="sha256:wrong")])
        with self.assertRaisesRegex(RuntimeError, "Mismatched"):
            self.publish()
        self.assertEqual([], self.commands)

    def test_existing_draft_disappearing_during_digest_retry_is_not_recreated(self):
        expected = publisher.release_assets(self.packages, self.tag[1:])
        self.release = dict(tag_name=self.tag, draft=True, prerelease=False, assets=[
            dict(name=name, state="uploaded", digest=f"sha256:{digest}") for name, digest in expected.items()])
        pending = dict(self.release, assets=[dict(self.release["assets"][0], digest=None)])
        snapshots = iter((pending, None, self.release))
        self.release_snapshot = lambda _: next(snapshots)
        self.publish()
        self.assertEqual(["edit"], [command[1] for command in self.commands])
        self.assertEqual(2, self.clock.sleep.call_count)

    def test_first_existing_draft_digest_mismatch_is_fatal(self):
        expected = publisher.release_assets(self.packages, self.tag[1:])
        good = dict(tag_name=self.tag, draft=True, prerelease=False, assets=[
            dict(name=name, state="uploaded", digest=f"sha256:{digest}") for name, digest in expected.items()])
        bad = dict(good, assets=[dict(good["assets"][0], digest="sha256:wrong"), *good["assets"][1:]])
        self.release = good
        snapshots = iter((bad, good))
        self.release_snapshot = lambda _: next(snapshots)
        with self.assertRaisesRegex(RuntimeError, "Mismatched GitHub release asset digest"):
            self.publish()
        self.mock_gh.assert_called_once()
        self.clock.sleep.assert_not_called()
        self.assertEqual([], self.commands)
        self.verify.assert_not_called()

    def test_prerelease_does_not_become_latest(self):
        self.tag = "v1.3.6-beta.1"
        self.notes.unlink()
        for path in self.packages.glob("*.n*upkg"):
            path.rename(path.with_name(path.name.replace("1.3.6", self.tag[1:])))
        (self.packages / "Xsl3.1.3.6.snupkg").rename(self.packages / f"Xsl3.{self.tag[1:]}.snupkg")
        self.publish()
        self.assertIn("--generate-notes", self.commands[0])
        self.assertIn("--prerelease=true", self.commands[0])
        self.assertIn("--latest=false", self.commands[-1])

    def test_retrying_an_older_version_keeps_the_newer_release_latest(self):
        self.other = [dict(tag_name="v1.3.10", draft=False, prerelease=False, assets=[])]
        self.publish()
        self.assertIn("--latest=false", self.commands[-1])
        self.assertFalse(self.verify.call_args.args[3])


class PublicVerificationTests(unittest.TestCase):
    def test_nuget_repository_signature_does_not_change_the_payload(self):
        self.assertEqual(publisher.package_payload(package(b"engine")),
                         publisher.package_payload(package(b"engine", b"signature")))
        self.assertNotEqual(publisher.package_payload(package(b"engine")),
                            publisher.package_payload(package(b"different", b"signature")))

    def test_nuget_visibility_can_exceed_the_old_three_minute_limit(self):
        clock = FakeClock(self)
        with TemporaryDirectory() as tmp:
            packages = Path(tmp)
            payload = package(b"engine")
            for name in publisher.PACKAGE_IDS:
                (packages / f"{name}.1.3.6.nupkg").write_bytes(payload)

            def download(url, deadline):
                if clock.seconds < 240:
                    raise HTTPError(url, 404, "Not Found", {}, None)
                return payload

            with patch.object(publisher, "read_public", side_effect=download) as read:
                publisher.verify_nuget(packages, "1.3.6")
            self.assertEqual(240, clock.seconds)
            self.assertEqual(27, read.call_count)

    def test_long_nuget_visibility_delay_recovers_without_continuous_polling(self):
        clock = FakeClock(self)
        with TemporaryDirectory() as tmp:
            packages = Path(tmp)
            payload = package(b"engine")
            for name in publisher.PACKAGE_IDS:
                (packages / f"{name}.1.3.19.nupkg").write_bytes(payload)

            def download(url, deadline):
                if clock.seconds < 55 * 60:
                    raise HTTPError(url, 404, "The specified blob does not exist.", {}, None)
                return payload

            with patch.object(publisher, "read_public", side_effect=download) as read:
                publisher.verify_nuget(packages, "1.3.19")
            self.assertEqual(55 * 60, clock.seconds)
            self.assertEqual(30 + 50 + len(publisher.PACKAGE_IDS), read.call_count)

    def test_persistent_404_stops_at_the_shared_nuget_deadline(self):
        clock = FakeClock(self)
        with TemporaryDirectory() as tmp:
            packages = Path(tmp)
            (packages / "Xsl3.1.3.19.nupkg").write_bytes(package(b"engine"))
            with patch.object(publisher, "read_public", side_effect=HTTPError(
                "https://example.test/package", 404, "Not Found", {}, None
            )):
                with self.assertRaisesRegex(RuntimeError, "Xsl3 1.3.19.*HTTP 404 Not Found"):
                    publisher.verify_nuget(packages, "1.3.19")
            self.assertEqual(60 * 60, clock.seconds)

    def test_nuget_visibility_budget_is_shared_across_packages(self):
        clock = FakeClock(self)
        with TemporaryDirectory() as tmp:
            packages = Path(tmp)
            payload = package(b"engine")
            for name in publisher.PACKAGE_IDS:
                (packages / f"{name}.1.3.6.nupkg").write_bytes(payload)

            def download(url, deadline):
                if "/xsl3/" in url and clock.seconds >= 10:
                    return payload
                raise HTTPError(url, 404, "Not Found", {}, None)

            with patch.object(publisher, "NUGET_VISIBILITY_SECONDS", 25), patch.object(
                publisher, "read_public", side_effect=download
            ):
                with self.assertRaisesRegex(RuntimeError, "NuGet package Xsl3.Build 1.3.6.*HTTP 404 Not Found"):
                    publisher.verify_nuget(packages, "1.3.6")
            self.assertEqual(25, clock.seconds)

    def test_nuget_payload_mismatch_is_permanent(self):
        clock = FakeClock(self)
        with TemporaryDirectory() as tmp:
            packages = Path(tmp)
            (packages / "Xsl3.1.3.6.nupkg").write_bytes(package(b"tagged"))
            with patch.object(publisher, "read_public", return_value=package(b"wrong")) as read:
                with self.assertRaisesRegex(RuntimeError, "payload differs from the tagged build"):
                    publisher.verify_nuget(packages, "1.3.6")
            read.assert_called_once()
        clock.sleep.assert_not_called()

    def test_visibility_timeout_reports_last_observation_without_zero_budget_read(self):
        clock = FakeClock(self)
        url = "https://example.test/package"
        failures = iter(((2, 404, "Not Found"), (3, 503, "Service Unavailable")))

        def download(deadline):
            seconds, code, reason = next(failures)
            clock.advance(seconds)
            raise HTTPError(url, code, reason, {}, None)

        with self.assertRaisesRegex(RuntimeError, "test package after 2 checks.*HTTP 503 Service Unavailable"):
            publisher.wait_for_visibility(download, "test package", 20)
        self.assertEqual(20, clock.seconds)

    def test_nuget_late_success_cannot_start_the_next_package(self):
        clock = FakeClock(self)
        response = MagicMock()
        response.__enter__.return_value = response
        payload = package(b"engine")

        def read():
            clock.advance(6)
            return payload

        response.read.side_effect = read
        with TemporaryDirectory() as tmp:
            packages = Path(tmp)
            for name in publisher.PACKAGE_IDS:
                (packages / f"{name}.1.3.6.nupkg").write_bytes(payload)
            with patch.object(publisher, "NUGET_VISIBILITY_SECONDS", 5), patch.object(
                publisher, "urlopen", return_value=response
            ) as open_url:
                with self.assertRaisesRegex(RuntimeError, "NuGet package Xsl3 1.3.6.*completed after the visibility deadline"):
                    publisher.verify_nuget(packages, "1.3.6")

        open_url.assert_called_once()
        self.assertEqual(5, open_url.call_args.kwargs["timeout"])
        clock.sleep.assert_not_called()

    def test_public_latest_read_uses_time_left_after_release_read(self):
        clock = FakeClock(self)
        response = MagicMock()
        response.__enter__.return_value = response
        visible = dict(tag_name="v1.3.6", draft=False, prerelease=False, published_at="2026-11-30T16:55:53Z", assets=[])

        def read():
            clock.advance(4 if clock.seconds == 0 else 0.5)
            return json.dumps(visible)

        response.read.side_effect = read
        with patch.object(publisher, "urlopen", return_value=response) as open_url, patch.object(
            publisher, "GITHUB_VISIBILITY_SECONDS", 5
        ):
            publisher.verify_github("owner/repo", "v1.3.6", False, True, {})

        self.assertEqual([5, 1], [call.kwargs["timeout"] for call in open_url.call_args_list])

    def test_permanent_http_error_is_not_retried(self):
        clock = FakeClock(self)
        url = "https://example.test/package"
        with patch.object(publisher, "read_public", side_effect=HTTPError(url, 401, "Unauthorized", {}, None)):
            with self.assertRaises(HTTPError):
                publisher.wait_for_visibility(lambda deadline: publisher.read_public(url, deadline), "test package", 10)
        clock.sleep.assert_not_called()

    def test_public_verification_waits_for_latest_and_requires_correct_assets(self):
        artifact = dict(name="SHA256SUMS", state="uploaded", digest="sha256:expected")
        release = dict(tag_name="v1.3.6", draft=False, prerelease=False,
                       published_at="2026-11-30T16:55:53Z", assets=[artifact])
        clock = FakeClock(self)
        with patch.object(
            publisher, "read_public", side_effect=map(json.dumps, (
                release, dict(tag_name="v1.3.5"), release, dict(tag_name="v1.3.6"),
            )),
        ) as read:
            publisher.verify_github("owner/repo", "v1.3.6", False, True, {"SHA256SUMS": "expected"})
            self.assertEqual(4, read.call_count)
            clock.sleep.assert_called_once()


if __name__ == "__main__":
    unittest.main()
