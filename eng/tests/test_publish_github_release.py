import importlib.util
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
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


class ReleaseTests(unittest.TestCase):
    def setUp(self):
        self.tmp = TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.packages = Path(self.tmp.name)
        self.tag = "v1.3.6"
        self.repository = "owner/repo"
        self.release = None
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

    def github(self, *args):
        self.assertTrue(self.nuget.called, "GitHub cannot be modified before NuGet verification")
        if args[0] == "api":
            return json.dumps([self.other, [self.release] if self.release else []])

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
        with self.assertRaisesRegex(RuntimeError, "mismatched"):
            self.publish()
        self.assertEqual([], self.commands)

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

    def test_wait_for_public_retries_cache_miss(self):
        error = HTTPError("https://example.test/package", 404, "Not Found", {}, None)
        with patch.object(publisher.time, "sleep") as sleep:
            outcomes = iter((error, True))

            def available():
                value = next(outcomes)
                if isinstance(value, Exception):
                    raise value
                return value

            publisher.wait_for_public(available, "test package")
            sleep.assert_called_once()

    def test_public_verification_waits_for_latest_and_requires_correct_assets(self):
        artifact = dict(name="SHA256SUMS", state="uploaded", digest="sha256:expected")
        release = dict(tag_name="v1.3.6", draft=False, prerelease=False,
                       published_at="2026-11-30T16:55:53Z", assets=[artifact])
        with patch.object(publisher.time, "sleep") as sleep, patch.object(
            publisher, "read_public", side_effect=map(json.dumps, (
                release, dict(tag_name="v1.3.5"), release, dict(tag_name="v1.3.6"),
            )),
        ) as read:
            publisher.verify_github("owner/repo", "v1.3.6", False, True, {"SHA256SUMS": "expected"})
            self.assertEqual(4, read.call_count)
            sleep.assert_called_once()


if __name__ == "__main__":
    unittest.main()
