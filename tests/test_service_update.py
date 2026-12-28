"""Offline service regressions: temporary state only; no game or real worker."""
import errno
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import MagicMock, patch

ROOT = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(ROOT), str(ROOT / "Lib/site-packages")]
import capture_diagnostics as diag
import snapshot_server as server


class ServiceUpdate(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.enterContext(patch.dict(os.environ, PP_PLAYER_UID="", OMP_NUM_THREADS="8"))
        self.enterContext(patch.multiple(
            server, STATE=str(self.root), STARS=str(self.root / "star_map.json"),
            CONFIG=str(self.root / "config.json"), LIVE=str(self.root / "live-latest.json"),
            _auto_on=False, _auto_failures=0, _auto_captures=0, _auto_stop=None, _auto_thread=None,
            _last_error="", _last_error_category="", _last_error_code=None, _last_error_kind=""))
        self.enterContext(patch.object(server, "_memory_context", return_value={}))
        self.enterContext(patch.object(server, "_assign_capture_job", return_value=False))
        self.enterContext(patch.object(server, "_game_started_recently", return_value=False))
        self.popen = self.enterContext(patch.object(server.subprocess, "Popen"))

    def fail_worker(self, msg, category, stdout="", code=None):
        def fake(args, **kwargs):
            if category:
                Path(args[args.index("--output") + 1]).write_text(json.dumps({
                    "__worker_error__": msg, "__worker_category__": category,
                    "__worker_code__": code}), encoding="utf8")
            proc = MagicMock(returncode=1)
            proc.communicate.return_value = (stdout, "")
            return proc
        self.popen.side_effect = fake
        with patch.object(sys, "frozen", True, create=True):
            return server.capture_now()

    def test_error_namespace(self):
        for exc, category in [
            (RuntimeError("[WinError 5]"), "permission"),
            (OSError(errno.EIO, "error"), "files"),
            (PermissionError(errno.EACCES, "error", "output.json"), "files"),
            (RuntimeError("[Errno 28]"), "disk"),
            (RuntimeError("[WinError 112]"), "disk"),
            (MemoryError(), "process_memory"),
            (RuntimeError("snapshot produced no state: player not ready"), "not_ready"),
            (RuntimeError("PssCaptureSnapshot"), "snapshot"),
            (RuntimeError("[WinError 1450]"), "system_resources"),
            (RuntimeError("[WinError 1455]"), "commit_limit"),
        ]:
            with self.subTest(exc=exc):
                self.assertEqual(diag.classify_error(exc)["category"], category)

    def test_worker_diagnosis_and_environment(self):
        result = self.fail_worker("[WinError 5]", "files", code=5)
        self.assertEqual((result["error_category"], result["error_kind"]), ("files", "other"))
        self.assertIn("文件读写", result["error"])
        self.assertEqual(self.popen.call_args.args[0][:3], [sys.executable, "--worker", "map"])
        for key in ("OPENBLAS_NUM_THREADS", "OMP_NUM_THREADS", "MKL_NUM_THREADS"):
            self.assertEqual(self.popen.call_args.kwargs["env"][key], "1")
        self.assertEqual(os.environ["OMP_NUM_THREADS"], "8")

    def test_terrain_diagnosis_needs_same_worker_trace(self):
        msg = "no EntityManagerCore candidate survived"
        for prefix in ("Errno", "WinError"):
            result = self.fail_worker(msg, "world_unavailable",
                                      f"terrain_probe_failed no valid TGridCtrl [{prefix} 299]")
            self.assertEqual((result["error_category"], result["error_code"]), ("world_incomplete", 299))
            self.assertIn("错误 299", result["error"])
        self.assertEqual(self.fail_worker(msg, "world_unavailable")["error_category"], "world_unavailable")

    def test_full_disk_without_worker_json(self):
        result = self.fail_worker("", None, "[WinError 5] earlier\nOSError: [Errno 28] full")
        self.assertEqual(result["error_category"], "disk")
        self.assertIn("磁盘空间不足", result["error"])

    def test_pause_only_for_hard_failures(self):
        for category in ("system_resources", "process_memory", "snapshot", "disk", "commit_limit", "not_ready"):
            server._auto_on = True
            stop = MagicMock()
            stop.is_set.return_value = False
            stop.wait.return_value = True
            result = {"ok": False, "error_kind": diag.legacy_kind(category), "error_category": category}
            with patch.object(server, "capture_now", return_value=result):
                server._auto_loop(stop)
            self.assertEqual(server._auto_on, category == "not_ready", category)

    def seed(self):
        files = {"star_map_owner.json": {"uid": 11}, "star_map_11.json": {"x": "1"},
                 "star_map_22.json": {"x": 2}, "star_map.json": {"x": 1}, "codex_objects.json": {}}
        for name, data in files.items():
            (self.root / name).write_text(json.dumps(data), encoding="utf8")
        return self.root / "star_map_owner.json"

    def test_clear_only_displayed_account(self):
        owner = self.seed()
        version = server._codex_view_version(owner)
        self.assertEqual(server.clear_codex_cache("stale")["error"], "codex_view_changed")
        self.assertTrue(server.clear_codex_cache(version)["ok"])
        self.assertEqual(sorted(p.name for p in self.root.iterdir()), ["star_map.json", "star_map_22.json"])
        self.assertEqual(json.loads(Path(server.STARS).read_text()), {})
        self.assertEqual(json.loads((self.root / "star_map_22.json").read_text()), {"x": 2})

    def test_uncertain_owner_preserves_history(self):
        self.seed()
        with patch.dict(os.environ, PP_PLAYER_UID="22"):
            self.assertEqual(server.clear_codex_cache()["error"], "codex_owner_unknown")
        for data in ("{", '{"x":2}', '{"x":true}'):
            Path(server.STARS).write_text(data)
            self.assertEqual(server.clear_codex_cache()["error"], "codex_owner_unknown")
            self.assertTrue((self.root / "star_map_11.json").exists())

    def test_failed_clear_rolls_back(self):
        self.seed()
        before = {p: p.read_bytes() for p in self.root.iterdir()}
        with patch.object(os, "replace", side_effect=PermissionError()):
            self.assertEqual(server.clear_codex_cache()["error"], "cache_clear_failed")
        self.assertEqual({p: p.read_bytes() for p in self.root.iterdir()}, before)


if __name__ == "__main__":
    unittest.main()
