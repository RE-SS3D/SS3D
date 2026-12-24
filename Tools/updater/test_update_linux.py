"""Run with python3 -B Tools/updater/test_update_linux.py. No network, game or real install."""

import contextlib
import copy
import fcntl
import importlib.util
import io
import json
import hashlib
import os
from pathlib import Path
import shutil
import stat
import subprocess
import tempfile
import unittest
from unittest import mock
import zipfile

spec = importlib.util.spec_from_file_location(
    "updater", Path(__file__).resolve().parents[2] / "Builds/update_ss3d.py")
updater = importlib.util.module_from_spec(spec)
spec.loader.exec_module(updater)


def digest(text):
    return hashlib.sha256(text.encode()).hexdigest()


class UpdaterTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="ss3d-linux-update-tests-")
        self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name)
        self.root = self.base / "installation with spaces"
        self.new = self.base / "payload/SS3D-Linux-Client-v0.3.0"
        for name in ("Game/SS3D-Client", "Game/UnityPlayer.so", "Game/SS3D-Client_Data/globalgamemanagers",
                     "Game/Config/permissions.txt", "Game/Config/network.json", "README.txt", "TESTERS.md",
                     "update_ss3d.py", "play_ss3d.sh", "play_ss3d_opengl.sh",
                     "Game/Data/StationTemplates/ministation.json", "Game/Data/StationTemplates/edited.json"):
            self.write(self.new, name, "new release")
        for script in ("play_ss3d.sh", "play_ss3d_opengl.sh"):
            (self.new / script).chmod(0o755)
        self.write(self.new, "Game/UnityCrashHandler64", "native helper")
        (self.new / "Game/UnityCrashHandler64").chmod(0o755)
        # The official folder: Firststation as shipped, and every revision the release knows of it and a retired map.
        self.write(self.new, "Game/Data/Maps/Official/Firststation.json", "official v3")
        self.write(self.new, "Game/Data/Maps/Official/official.json", json.dumps({"default": "firststation", "maps": [
            {"id": "firststation", "file": "Firststation.json", "class": "station", "sha256": digest("official v3"),
             "revisions": sorted(digest(v) for v in ("official v1", "official v2", "official v3"))},
            {"id": "teststation", "class": "retired", "revisions": [digest("old teststation")]}]}))
        self.archive = self.base / "release.zip"
        self.zip_release(self.new, self.archive)
        # The installed copy predates the main menu and still has the retired launch scripts.
        for name in ("Game/SS3D-Client", "start_ss3d_host.sh", "start_ss3d_client.sh", "README.txt", "TESTERS.md",
                     "update_ss3d.py", "update_ss3d.sh", "Game/Config/network.json", "Game/Data/StationTemplates/ministation.json",
                     "Game/Data/StationTemplates/edited.json", "Game/Data/StationTemplates/my station.json",
                     "Game/Data/Exports/map.zip", "Game/Data/ServerMeta/permissions.json", "Game/Logs/player.log"):
            self.write(self.root, name, "local data")
        self.metadata = {"tag": "v0.2.0", "defaults": {
            "Game/Data/StationTemplates/ministation.json": updater.sha256(
                self.root / "Game/Data/StationTemplates/ministation.json"),
            "Game/Data/StationTemplates/edited.json": "original hash"}}
        self.write(self.root, ".ss3d-release.json", json.dumps(self.metadata))
        self.release = {"tag_name": "v0.3.0", "draft": False, "prerelease": False, "assets": [{
            "name": "SS3D-Linux-Client-v0.3.0.zip", "digest": "sha256:" + updater.sha256(self.archive),
            "browser_download_url": f"https://github.com/{updater.REPO}/releases/download/v0.3.0/SS3D-Linux-Client-v0.3.0.zip"}]}
        self.latest = self.patch("latest_release", return_value=self.release)
        self.closed = self.patch("assert_closed")
        self.download = self.patch("download", side_effect=lambda url, dest: shutil.copyfile(self.archive, dest))

    @staticmethod
    def zip_release(folder, archive_path):
        with zipfile.ZipFile(archive_path, "w") as archive:
            for path in folder.rglob("*"):
                if path.is_file():
                    archive.write(path, path.relative_to(folder.parent))

    def patch(self, name, **kwargs):
        patcher = mock.patch.object(updater, name, **kwargs)
        result = patcher.start()
        self.addCleanup(patcher.stop)
        return result

    @staticmethod
    def write(root, name, value):
        path = root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(value)

    def update(self, **kwargs):
        with contextlib.redirect_stdout(io.StringIO()):
            updater.update(self.root, **kwargs)

    def assert_original(self):
        self.assertEqual((self.root / "Game/SS3D-Client").read_text(), "local data")
        self.assertEqual(updater.metadata(self.root)["tag"], "v0.2.0")

    def test_install_preserves_data_refreshes_defaults_and_keeps_runnable_backup(self):
        self.update()
        self.assertEqual((self.root / "Game/SS3D-Client").read_text(), "new release")
        self.assertEqual((self.root / "Game/Data/StationTemplates/ministation.json").read_text(), "new release")
        self.assertEqual((self.root / "Game/Data/StationTemplates/edited.json").read_text(), "new release")
        for name in ("Game/Data/StationTemplates/edited (local copy).json", "Game/Data/StationTemplates/my station.json",
                     "Game/Data/Exports/map.zip", "Game/Data/ServerMeta/permissions.json",
                     "Game/Logs/player.log", "Game/Config/network.json"):
            self.assertEqual((self.root / name).read_text(), "local data", name)
        self.assertEqual(updater.metadata(self.root)["tag"], "v0.3.0")
        for script in ("play_ss3d.sh", "play_ss3d_opengl.sh"):
            self.assertEqual((self.root / script).read_text(), "new release", script)
        for name in ("Game/SS3D-Client", "Game/UnityCrashHandler64", "play_ss3d.sh", "play_ss3d_opengl.sh"):
            self.assertTrue((self.root / name).stat().st_mode & stat.S_IXUSR, name)
        for name in updater.RETIRED:
            self.assertFalse((self.root / name).exists(), name)
        backups = list((self.root / ".ss3d-backups").iterdir())
        self.assertEqual(len(backups), 1)
        for name in ("Game/SS3D-Client", "start_ss3d_host.sh", "start_ss3d_client.sh", "update_ss3d.py"):
            self.assertEqual((backups[0] / name).read_text(), "local data")

    def test_official_folder_is_replaced_whole_and_untouched_official_copies_go(self):
        maps = self.root / "Game/Data"
        for name, text in (("Maps/Official/Firststation.json", "official v2"), ("Maps/Official/gone.json", "retired"),
                           ("StationTemplates/Firststation.json", "official v1"),
                           ("StationTemplates/Firststation (local copy).json", "my edits"),
                           ("StationTemplates/scratch.json", "my own map"),
                           ("StationTemplates/renamed.json", "official v2"),
                           ("Tilemaps/teststation.json", "old teststation"),
                           ("Tilemaps/teststation (local copy).json", "my teststation")):
            self.write(maps, name, text)
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            updater.update(self.root)
        self.assertEqual((maps / "Maps/Official/Firststation.json").read_text(), "official v3")
        self.assertFalse((maps / "Maps/Official/gone.json").exists(), "the official folder is the release's alone")
        self.assertFalse((maps / "StationTemplates/Firststation.json").exists(), "an untouched official revision goes")
        self.assertFalse((maps / "Tilemaps/teststation.json").exists(), "so does an untouched retired map")
        for name, text in (("StationTemplates/Firststation (local copy).json", "my edits"),
                           ("StationTemplates/scratch.json", "my own map"),
                           ("StationTemplates/renamed.json", "official v2"),  # a copy renamed by hand is the player's
                           ("Tilemaps/teststation (local copy).json", "my teststation")):
            self.assertEqual((maps / name).read_text(), text, name)
        self.assertIn("Removed 2 unchanged copies of official maps", output.getvalue())

    def test_an_edited_official_map_updated_twice_is_one_user_copy(self):
        # The install predates the official folder: Firststation shipped in StationTemplates, and the player edited it.
        self.write(self.root, "Game/Data/StationTemplates/Firststation.json", "my edits")
        self.metadata["defaults"]["Game/Data/StationTemplates/Firststation.json"] = digest("official v1")
        self.write(self.root, ".ss3d-release.json", json.dumps(self.metadata))
        self.update()
        later = self.base / "payload/SS3D-Linux-Client-v0.4.0"
        shutil.copytree(self.new, later)
        self.write(later, "Game/Data/Maps/Official/Firststation.json", "official v4")
        self.zip_release(later, self.archive)
        self.release.update(tag_name="v0.4.0", assets=[{
            "name": "SS3D-Linux-Client-v0.4.0.zip", "digest": "sha256:" + updater.sha256(self.archive),
            "browser_download_url": f"https://github.com/{updater.REPO}/releases/download/v0.4.0/SS3D-Linux-Client-v0.4.0.zip"}])
        self.update()
        maps = self.root / "Game/Data"
        self.assertEqual(updater.metadata(self.root)["tag"], "v0.4.0")
        self.assertEqual((maps / "StationTemplates/Firststation.json").read_text(), "my edits")
        self.assertEqual((maps / "Maps/Official/Firststation.json").read_text(), "official v4")
        self.assertEqual(list(maps.rglob("Firststation*local copy*")), [])

    def test_a_release_without_the_official_folder_is_incomplete(self):
        (self.new / "Game/Data/Maps/Official/official.json").unlink()
        self.zip_release(self.new, self.archive)
        with tempfile.TemporaryDirectory(dir=self.base) as dest:
            with self.assertRaisesRegex(RuntimeError, "missing Game/Data/Maps/Official/official.json"):
                updater.expand_release(self.archive, Path(dest), "v0.3.0")

    def test_updater_replaces_itself_but_keeps_shell_launcher(self):
        self.update()
        self.assertEqual((self.root / "update_ss3d.py").read_text(), "new release")
        self.assertEqual((self.root / "update_ss3d.sh").read_text(), "local data")

    def test_only_the_previous_installation_is_kept_as_backup(self):
        for old in ("20260101-000000-aaaaaaaa", "20260201-000000-bbbbbbbb"):
            self.write(self.root / ".ss3d-backups" / old, "Game/SS3D-Client", "older install")
        self.update()
        backups = list((self.root / ".ss3d-backups").iterdir())
        self.assertEqual(len(backups), 1)
        self.assertEqual((backups[0] / "Game/SS3D-Client").read_text(), "local data")

    def test_check_only_and_same_or_newer_version_do_not_download(self):
        self.update(check_only=True)
        self.assert_original()
        for tag in ("v0.3.0", "v9.0.0"):
            self.metadata["tag"] = tag
            self.write(self.root, ".ss3d-release.json", json.dumps(self.metadata))
            self.update()
        self.download.assert_not_called()

    def test_old_download_without_metadata_preserves_map_collisions(self):
        (self.root / ".ss3d-release.json").unlink()
        self.update()
        maps = self.root / "Game/Data/StationTemplates"
        self.assertEqual((maps / "ministation.json").read_text(), "new release")
        self.assertEqual((maps / "ministation (local copy).json").read_text(), "local data")

    def test_map_moved_aside_is_reported_and_never_overwrites_an_earlier_copy(self):
        self.write(self.root, "Game/Data/StationTemplates/edited (local copy).json", "earlier copy")
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            updater.update(self.root)
        maps = self.root / "Game/Data/StationTemplates"
        self.assertEqual((maps / "edited.json").read_text(), "new release")
        self.assertEqual((maps / "edited (local copy).json").read_text(), "earlier copy")
        self.assertEqual((maps / "edited (local copy 2).json").read_text(), "local data")
        self.assertIn("kept as Game/Data/StationTemplates/edited (local copy 2).json", output.getvalue())
        self.assertNotIn("ministation", output.getvalue())

    def test_map_that_already_matches_the_new_release_gets_no_copy(self):
        self.write(self.root, "Game/Data/StationTemplates/edited.json", "new release")
        self.update()
        self.assertEqual(list((self.root / "Game/Data").rglob("*local copy*")), [])

    def test_network_or_hash_failure_keeps_original(self):
        self.download.side_effect = OSError("Network unavailable")
        with self.assertRaisesRegex(OSError, "Network unavailable"):
            self.update()
        self.assert_original()
        self.download.side_effect = lambda url, dest: shutil.copyfile(self.archive, dest)
        self.release["assets"][0]["digest"] = "sha256:" + "0" * 64
        with self.assertRaisesRegex(RuntimeError, "SHA-256 mismatch"):
            self.update()
        self.assert_original()

    def test_missing_linux_asset_digest_or_wrong_url_keeps_original(self):
        original = copy.deepcopy(self.release["assets"])
        for asset in ([], [{**original[0], "digest": None}],
                      [{**original[0], "name": "SS3D-Linux-Server-v0.3.0.zip"}],
                      [{**original[0], "browser_download_url": "https://example.invalid/other.zip"}]):
            with self.subTest(asset=asset):
                self.release["assets"] = asset
                with self.assertRaises(RuntimeError):
                    self.update()
                self.assert_original()
        self.download.assert_not_called()

    def test_process_present_or_started_during_download_prevents_swap(self):
        for effects in ([RuntimeError("Close all SS3D")], [None, RuntimeError("Close all SS3D")]):
            self.closed.side_effect = effects
            with self.assertRaisesRegex(RuntimeError, "Close all SS3D"):
                self.update()
            self.assert_original()

    def test_concurrent_updater_is_refused(self):
        with (self.root / ".ss3d-update.lock").open("a") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            with self.assertRaisesRegex(RuntimeError, "Another updater"):
                self.update()
        self.download.assert_not_called()

    def test_failure_during_swap_restores_original_and_launchers(self):
        rename = Path.rename
        failed = False

        def fail_once(source, target):
            nonlocal failed
            if not failed and "extract" in source.parts and source.name == "README.txt":
                failed = True
                raise OSError("Simulated disk failure")
            return rename(source, target)

        with mock.patch.object(Path, "rename", fail_once):
            with self.assertRaisesRegex(OSError, "Simulated disk failure"):
                self.update()
        self.assert_original()
        self.assertEqual((self.root / "start_ss3d_host.sh").read_text(), "local data")
        self.assertTrue(list(self.root.glob(".ss3d-update-*")))  # Retain recovery payload.

    def test_symlink_in_local_data_is_refused(self):
        (self.root / "Game/Data/outside").symlink_to(self.new, target_is_directory=True)
        with self.assertRaisesRegex(RuntimeError, "Remove links"):
            self.update()
        self.assert_original()

    def test_unsafe_symlink_or_incomplete_archive_is_refused(self):
        for name, mode in (("../../escape", 0), ("/absolute", 0),
                           ("SS3D-Linux-Client-v0.3.0/Game/../../escape", 0),
                           ("SS3D-Linux-Client-v0.3.0/Game/link", stat.S_IFLNK | 0o777),
                           ("SS3D-Linux-Client-v0.3.0/Game/missing-other-files", 0)):
            with self.subTest(name=name):
                archive_path = self.base / "unsafe.zip"
                with zipfile.ZipFile(archive_path, "w") as archive:
                    entry = zipfile.ZipInfo(name)
                    entry.external_attr = mode << 16
                    archive.writestr(entry, "payload")
                with tempfile.TemporaryDirectory(dir=self.base) as dest:
                    with self.assertRaisesRegex(RuntimeError, "Unsafe|Incomplete"):
                        updater.expand_release(archive_path, Path(dest), "v0.3.0")

    def test_wait_for_exit_returns_once_the_process_is_gone_and_times_out_otherwise(self):
        with mock.patch.object(updater.Path, "exists", side_effect=[True, True, False]), \
                mock.patch.object(updater.time, "sleep") as sleep:
            updater.wait_for_exit(4242)
        self.assertEqual(sleep.call_count, 2)
        with mock.patch.object(updater.Path, "exists", return_value=True), \
                mock.patch.object(updater.time, "sleep"), \
                mock.patch.object(updater.time, "monotonic", side_effect=[0.0, 0.0, 61.0]):
            with self.assertRaisesRegex(RuntimeError, "did not close"):
                updater.wait_for_exit(4242)

    def test_restart_relaunches_the_client_without_arguments_even_after_a_failed_update(self):
        self.latest.side_effect = OSError("offline")
        with mock.patch.object(updater.subprocess, "Popen") as popen, \
                mock.patch.object(updater, "wait_for_exit") as wait, \
                mock.patch.object(updater, "__file__", str(self.root / "update_ss3d.py")), \
                mock.patch.object(updater.sys, "argv", ["update_ss3d.py", "--wait-pid", "77", "--restart"]), \
                contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(updater.main(), 1)
        wait.assert_called_once_with(77)
        args, kwargs = popen.call_args
        self.assertEqual(args[0], [str(self.root.resolve() / "Game/SS3D-Client")])
        self.assertEqual(kwargs["cwd"], self.root.resolve() / "Game")
        self.assertTrue(kwargs["start_new_session"])

    def test_restart_goes_through_the_launch_script_when_the_release_has_one(self):
        self.write(self.root, "play_ss3d.sh", "script")
        (self.root / "play_ss3d.sh").chmod(0o755)
        with mock.patch.object(updater.subprocess, "Popen") as popen:
            updater.restart(self.root)
        popen.assert_called_once()
        self.assertEqual(popen.call_args.args[0], [str(self.root / "play_ss3d.sh")])

    def test_without_restart_the_updater_never_launches_the_game(self):
        self.latest.side_effect = OSError("offline")
        with mock.patch.object(updater.subprocess, "Popen") as popen, \
                mock.patch.object(updater, "__file__", str(self.root / "update_ss3d.py")), \
                mock.patch.object(updater.sys, "argv", ["update_ss3d.py"]), \
                contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(updater.main(), 1)
        popen.assert_not_called()


class LaunchScriptTests(unittest.TestCase):
    SCRIPT = Path(__file__).resolve().parents[2] / "Builds/play_ss3d.sh"

    def launch(self, vendor, visible, total, *args, perftest=None):
        """What the client is started with on a machine with one card."""
        with tempfile.TemporaryDirectory(prefix="ss3d launch-") as folder:
            root = Path(folder)
            (root / "Game").mkdir()
            shutil.copy(self.SCRIPT, root / "play_ss3d.sh")
            client = root / "Game/SS3D-Client"
            client.write_text('#!/usr/bin/env bash\necho "${RADV_PERFTEST-unset}|$*"\n')
            client.chmod(0o755)
            card = root / "drm/card1/device"
            card.mkdir(parents=True)
            (root / "drm/card1-DP-1").mkdir()
            (card / "vendor").write_text(vendor + "\n")
            if visible is not None:
                (card / "mem_info_vis_vram_total").write_text(f"{visible}\n")
                (card / "mem_info_vram_total").write_text(f"{total}\n")
            env = {k: v for k, v in os.environ.items() if k != "RADV_PERFTEST"}
            env["SS3D_DRM_PATH"] = str(root / "drm")
            if perftest is not None:
                env["RADV_PERFTEST"] = perftest
            return subprocess.run([str(root / "play_ss3d.sh"), *args], env=env, check=True, capture_output=True,
                                  text=True).stdout.strip()

    def test_only_an_amd_card_with_a_small_window_gets_nosam(self):
        mib, gib = 1 << 20, 1 << 30
        self.assertEqual(self.launch("0x1002", 256 * mib, 16 * gib), "nosam|-forceLauncher")
        self.assertEqual(self.launch("0x1002", 16 * gib, 16 * gib), "unset|-forceLauncher", "Resizable BAR on")
        self.assertEqual(self.launch("0x1002", 256 * mib, 256 * mib), "unset|-forceLauncher", "it shows all it has")
        self.assertEqual(self.launch("0x10de", None, None), "unset|-forceLauncher", "another make")

    def test_arguments_and_the_players_own_driver_setting_are_kept(self):
        mib, gib = 1 << 20, 1 << 30
        self.assertEqual(self.launch("0x1002", 256 * mib, 16 * gib, "-ip=a b", "-ckey=me", perftest="gpl"),
                         "gpl,nosam|-ip=a b -ckey=me")
        self.assertEqual(self.launch("0x1002", 256 * mib, 16 * gib, perftest="sam"), "sam|-forceLauncher")


class ReleaseSelectionTests(unittest.TestCase):
    def test_process_detection_reads_names_without_signalling_processes(self):
        with tempfile.TemporaryDirectory(prefix="ss3d-process-fixture-") as folder:
            comm = Path(folder) / "comm"
            with mock.patch.object(updater.Path, "glob", return_value=[comm]):
                for name in ("SS3D-Client", "SS3D.x86_64"):
                    comm.write_text(name + "\n")
                    with self.assertRaisesRegex(RuntimeError, "Close all SS3D"):
                        updater.assert_closed()
                comm.write_text("unrelated-process\n")
                updater.assert_closed()

    def test_pagination_stable_only_numeric_sort_and_promotion(self):
        stable = {"draft": False, "prerelease": False, "tag_name": "v0.9.0"}
        candidate = {"draft": False, "prerelease": True, "tag_name": "v0.10.0"}
        page = [dict(stable, tag_name="develop-nightly") for _ in range(100)]
        rest = [stable, candidate, dict(stable, draft=True, tag_name="v9.0.0")]
        responses = [io.BytesIO(json.dumps(p).encode()) for p in (page, rest)]
        with mock.patch.object(updater.urllib.request, "urlopen", side_effect=responses) as get:
            self.assertEqual(updater.latest_release()["tag_name"], "v0.9.0")
            self.assertIn("page=2", get.call_args.args[0].full_url)
        candidate["prerelease"] = False
        with mock.patch.object(updater.urllib.request, "urlopen", return_value=io.BytesIO(json.dumps(rest).encode())):
            self.assertEqual(updater.latest_release()["tag_name"], "v0.10.0")
        candidate["prerelease"] = True
        with mock.patch.object(updater.urllib.request, "urlopen", return_value=io.BytesIO(json.dumps([candidate]).encode())):
            with self.assertRaisesRegex(RuntimeError, "No stable numbered"):
                updater.latest_release()


if __name__ == "__main__":
    unittest.main()
