"""Offline data regression tests. Run with python -B tests/test_data_update.py."""
import base64
import errno
import io
import json
import sys
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(ROOT), str(ROOT / "Lib" / "site-packages")]

import build_terrain_height as terrain
import codex_collector as codex
import fish_shadow_info as fish
import live_collector
import snapshot_collect as snapshots


class ProgressTests(unittest.TestCase):
    def setUp(self):
        root = Path(self.enterContext(TemporaryDirectory()))
        self.view = root / "star_map.json"
        self.owner = root / "star_map_owner.json"
        self.enterContext(patch.multiple(codex, STATE=str(root), STAR_PATH=str(self.view),
                                         STAR_OWNER_PATH=str(self.owner)))
        self.history = Path(codex.star_path(1))

    def test_legacy_stars_merge_only_with_same_account(self):
        self.history.write_text('{"a":"3","b":1}', encoding="utf-8-sig")
        codex._save_progress(1, {"a": 1, "c": 2})
        self.assertEqual(codex.read_star_map(self.view), {"a": 3, "b": 1, "c": 2})
        codex._save_progress(2, {"a": 1})
        self.assertEqual(codex.read_star_map(self.view), {"a": 1})
        self.assertEqual(json.loads(self.owner.read_bytes()), {"uid": 2})
        codex._save_progress(0, {"d": 0})
        self.assertEqual(codex.read_star_map(self.view), {"d": 0})
        self.assertEqual(json.loads(self.owner.read_bytes()), {"uid": 0})
        self.assertEqual(codex.read_star_map(self.history), {"a": 3, "b": 1, "c": 2})

    def test_corrupt_history_stops_publication(self):
        for raw in [b"{", b"[]", b'{"a":true}', b'{"a":4}', b'{"a":-1}']:
            with self.subTest(raw=raw):
                self.history.write_bytes(raw)
                with self.assertRaises(OSError) as error:
                    codex._save_progress(1, {"a": 2})
                self.assertEqual(error.exception.errno, errno.EIO)
                self.assertEqual(self.history.read_bytes(), raw)
                self.assertFalse(self.view.exists())

    def test_failed_publication_clears_owner(self):
        codex._save_progress(1, {"a": 2})
        write = codex._atomic_json

        def fail_view(path, value):
            if path == str(self.view):
                raise OSError(errno.ENOSPC, "simulated full disk")
            write(path, value)

        with patch.object(codex, "_atomic_json", fail_view), self.assertRaises(OSError):
            codex._save_progress(2, {"a": 2})
        self.assertEqual(json.loads(self.owner.read_bytes()), {"uid": 0})


def shadow(guid, x=1, cfg=2):
    return {"asset_path": "3_fish/shadow", "guid": guid, "config_id": cfg,
            "world_xyz": [x, 0, 1], "grid_xy": [x, 1]}


def observation(fid, x):
    return {"fish_id": fid, "cfg": 41000 + fid, "pos": [x, 0, 1]}


class FishTests(unittest.TestCase):
    def test_separate_normal_shadows_and_split_small_schools(self):
        entities = [shadow(i, cfg=1) for i in range(1, 12)]
        entities.extend([shadow(12), shadow(13), shadow(13)])
        groups = fish._resolve_groups(entities, [])
        self.assertEqual([g["shadow_count"] for g in groups], [5, 6, 1, 1])

    def test_reassign_nearest_to_avoid_losing_second_match(self):
        groups = fish._resolve_groups([shadow(1, 5), shadow(2, 2)],
                                      [observation(1, 4), observation(2, 8)])
        self.assertEqual([g["logical_fish_id"] for g in groups], [2, 1])

    def test_ambiguous_or_conflicting_fish_stay_unknown(self):
        a = observation(1, 1)
        for candidates in [[a, observation(2, 1)], [a, dict(a, cfg=41002)],
                           [dict(a, pos=[0, 0, 0])], [observation(1, float("nan"))]]:
            with self.subTest(candidates=candidates):
                group, = fish._resolve_groups([shadow(1)], candidates)
                self.assertFalse(group["matched"])
                self.assertIsNone(group["fish_config"])


class TerrainTests(unittest.TestCase):
    def setUp(self):
        root = Path(self.enterContext(TemporaryDirectory()))
        self.live = root / "state" / "terrain-live"
        self.live.mkdir(parents=True)
        self.cache = self.live.parent / "terrain.json"
        self.enterContext(patch.multiple(terrain, STATE=str(self.live.parent), LIVE=str(self.live)))
        self.enterContext(patch.object(snapshots, "HERE", str(root)))
        self.saved = {"tile": {"width": 3, "height": 2, "stride": 9},
                      "material": {"width": 3, "height": 2, "stride": 2}}
        (self.live / "tile-array.bin").write_bytes(bytes(6 * 9))
        (self.live / "heightmap-levels.bin").write_bytes(bytes([1, 0]) * 12)
        self.material = self.live / "material-array.bin"
        self.material.write_bytes(bytes([9, 1]) * 6)

    def build(self, origin=10.5):
        probe = {"saved": self.saved, "origin_grid": [origin, 5.5]}
        (self.live / "probe.json").write_text(json.dumps(probe), encoding="utf8")
        with redirect_stdout(io.StringIO()):
            terrain.main()
        return snapshots._terrain_hash(), json.loads(self.cache.read_bytes())

    def test_material_variants_and_origin_invalidate_cache(self):
        a, initial = self.build()
        self.assertEqual(initial["grid_material_shape"], [3, 2, 2])
        self.assertEqual(base64.b64decode(initial["grid_material_b64"]), self.material.read_bytes())
        self.assertEqual(initial["height_unit"], 1.0)
        self.material.write_bytes(bytes([9, 2]) * 6)
        b, changed = self.build()
        c, moved = self.build(20.5)
        self.assertEqual(len({a, b, c}), 3)
        self.assertEqual(len({m["terrain_id"] for m in (initial, changed, moved)}), 3)
        self.assertTrue(snapshots._terrain_file_valid(self.cache))
        del moved["grid_material_b64"]
        self.cache.write_text(json.dumps(moved), encoding="utf8")
        self.assertFalse(snapshots._terrain_file_valid(self.cache))

    def test_missing_material_does_not_reuse_stale_file(self):
        before, _ = self.build()
        del self.saved["material"]
        after, rebuilt = self.build()
        self.assertNotEqual(before, after)
        self.assertEqual(base64.b64decode(rebuilt["grid_material_b64"]), bytes(12))


class SceneTests(unittest.TestCase):
    def test_incomplete_player_during_transition(self):
        player = {"transform": "0x1", "stamina_component": "0x2"}
        report = {"player_guid": "1", "player": player}
        self.assertTrue(live_collector.player_ready(report))
        for value in [None, "0", "invalid", hex(2**64)]:
            player["transform"] = value
            self.assertFalse(live_collector.player_ready(report))


if __name__ == "__main__":
    unittest.main()
