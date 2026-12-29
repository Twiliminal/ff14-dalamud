"""Exercise the startup order with isolated, non-game manifests."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import navigation_boot as boot


class BootOrderTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.files = {}
        for name, version in [boot.SONAR, *[(k, v[0]) for k, v in boot.ORDER.items()]]:
            p = self.root / "installedPlugins" / name / version / (name + ".json")
            p.parent.mkdir(parents=True)
            p.write_text(json.dumps({"InternalName": name, "AssemblyVersion": version, "LoadPriority": 0,
                                     "LoadSync": False, "LoadRequiredState": 0, "WorkingPluginId": name,
                                     "Disabled": False, "Other": ["保留", {"值": 1}]}), encoding="utf-8")
            self.files[name] = p

    def snapshot(self):
        return {n: p.read_bytes() for n, p in self.files.items()}

    def change(self, name, **fields):
        path = self.files[name]
        data = json.loads(path.read_bytes())
        path.write_text(json.dumps(dict(data, **fields)), encoding="utf-8")

    def check_rejected(self):
        before = self.snapshot()
        with self.assertRaises(ValueError):
            boot.configure(self.root, "apply")
        self.assertEqual(self.snapshot(), before)

    def test_order_and_restore(self):
        before = self.snapshot()
        self.assertEqual(boot.configure(self.root, "show"), dict.fromkeys(before, 0))
        self.assertEqual(self.snapshot(), before)
        expected = {"SonarPlugin": 0, "MappingTheRealm": -100, "BOCCHI": -110}
        self.assertEqual(boot.configure(self.root, "apply"), expected)
        after = self.snapshot()
        for name, raw in after.items():
            self.assertEqual(json.loads(raw), dict(json.loads(before[name]), LoadPriority=expected[name]))
        self.assertEqual(after["SonarPlugin"], before["SonarPlugin"])
        with patch.object(boot, "replace", side_effect=AssertionError("unnecessary rewrite")):
            self.assertEqual(boot.configure(self.root, "apply"), expected)
        self.change("BOCCHI", Disabled=True)
        boot.configure(self.root, "restore")
        for name, raw in self.snapshot().items():
            self.assertEqual(json.loads(raw), dict(json.loads(before[name]), Disabled=name == "BOCCHI"))

    def test_navigation_206(self):
        old = self.files["MappingTheRealm"]
        new = old.parent.parent / "2.0.0.6" / old.name
        new.parent.mkdir()
        self.files["MappingTheRealm"] = new
        new.write_bytes(old.read_bytes())
        self.change("MappingTheRealm", AssemblyVersion="2.0.0.6")
        self.check_rejected()  # Both supported versions are present.
        old.unlink()
        before = self.snapshot()
        self.assertEqual(boot.configure(self.root, "apply")["MappingTheRealm"], -100)
        self.assertEqual(json.loads(new.read_bytes()), dict(json.loads(before["MappingTheRealm"]), LoadPriority=-100))
        self.assertEqual(boot.configure(self.root, "restore")["MappingTheRealm"], 0)

    def test_custom_priority(self):
        for name in self.files:
            with self.subTest(name=name):
                self.change(name, LoadPriority=12)
                self.check_rejected()
                self.change(name, LoadPriority=0)

    def test_wrong_assembly(self):
        self.change("BOCCHI", AssemblyVersion="5.1.0.3")
        self.check_rejected()

    def test_wrong_stage(self):
        self.change("BOCCHI", LoadSync=True)
        self.check_rejected()
        self.change("BOCCHI", LoadSync=False, LoadRequiredState=1)
        self.check_rejected()

    def test_mixed_versions(self):
        old = self.files["MappingTheRealm"]
        new = old.parent.parent / "2.0.0.5" / old.name
        new.parent.mkdir()
        new.write_bytes(old.read_bytes())
        self.check_rejected()

    def test_symlink(self):
        path = self.files["BOCCHI"]
        other = path.rename(self.root / path.name)
        path.symlink_to(other)
        self.check_rejected()

    def test_failed_second_write_restores_first(self):
        before = self.snapshot()
        replace = boot.replace

        def fail_second(path, old, new):
            if path == self.files["BOCCHI"]:
                raise OSError("simulated write error")
            replace(path, old, new)

        with patch.object(boot, "replace", side_effect=fail_second), self.assertRaises(OSError):
            boot.configure(self.root, "apply")
        self.assertEqual(self.snapshot(), before)

    def test_other_writer_wins(self):
        path = self.files["MappingTheRealm"]
        initial = path.read_bytes()
        self.change("MappingTheRealm", Disabled=True)
        with self.assertRaises(ValueError):
            boot.replace(path, initial, b"{}")
        self.assertTrue(json.loads(path.read_bytes())["Disabled"])
        self.assertEqual(list(path.parent.iterdir()), [path])

    def setup_prefs(self):
        ids = {n: str(boot.UUID(int=i)) for i, n in enumerate(self.files, start=1)}
        for name, ident in ids.items():
            self.change(name, WorkingPluginId=ident)
        config = self.root / "dalamudConfig.json"
        config.write_bytes(json.dumps({
            "AutoUpdateBehavior": 3,
            "PluginAutoUpdatePreferences": {"$type": "list", "$values": [
                {"WorkingPluginId": ids["SonarPlugin"], "Kind": 1}
            ]}, "AutoUpdatePlugins": False, "Other": ["保留"]
        }, indent=2).replace("\n", "\r\n").encode())
        return config, ids

    def test_protect_and_release_only_the_pair(self):
        config, ids = self.setup_prefs()
        before = config.read_bytes()
        boot.configure(self.root, "apply", updates=True)
        pinned = json.loads(config.read_bytes())
        self.assertEqual(pinned["AutoUpdateBehavior"], 3)
        self.assertEqual([(p["WorkingPluginId"], p["Kind"]) for p in pinned["PluginAutoUpdatePreferences"]["$values"]],
                         [(ids["SonarPlugin"], 1), (ids["MappingTheRealm"], 0), (ids["BOCCHI"], 0)])
        with patch.object(boot, "replace", side_effect=AssertionError("unnecessary rewrite")):
            boot.configure(self.root, "apply", updates=True)
        boot.configure(self.root, "restore", updates=True)
        self.assertEqual(config.read_bytes(), before)

    def test_never_change_an_explicit_opt_in(self):
        config, ids = self.setup_prefs()
        original = config.read_bytes().replace(ids["SonarPlugin"].encode(), ids["BOCCHI"].encode())
        config.write_bytes(original)
        before = self.snapshot()
        with self.assertRaises(ValueError):
            boot.configure(self.root, "apply", updates=True)
        self.assertEqual(self.snapshot(), before)
        self.assertEqual(config.read_bytes(), original)

    def test_reject_duplicate_ids(self):
        config, ids = self.setup_prefs()
        self.change("BOCCHI", WorkingPluginId=ids["MappingTheRealm"])
        original = config.read_bytes()
        with self.assertRaises(ValueError):
            boot.configure(self.root, "apply", updates=True)
        self.assertEqual(config.read_bytes(), original)
