"""Checks for the installer build and package-manager metadata."""
import importlib.util
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch


def load_module(name, filename):
    spec = importlib.util.spec_from_file_location(name, Path("packaging") / filename)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


build = load_module("gladius_build", "build.py")
manifests = load_module("gladius_manifests", "render_manifests.py")


class InstallerBuildTests(unittest.TestCase):
    def test_build_ignores_unrelated_native_tools_on_path(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            bundle = root / "dist" / "gladius"
            bundle.mkdir(parents=True)
            (bundle / "gladius.exe").write_bytes(b"MZ")
            with patch.object(build, "DIST", root / "dist"), \
                    patch.object(build, "BUILD", root / "build"), \
                    patch.dict(build.os.environ, {"PATH": "unrelated-native-tools"}), \
                    patch.object(build.subprocess, "run") as run:
                build.run_pyinstaller("1.0.0")
            environment = run.call_args_list[0].kwargs["env"]
            self.assertNotIn("unrelated-native-tools", environment["PATH"])
            self.assertIn("System32", environment["PATH"])

    def test_build_installer_compiles_versioned_setup(self):
        with tempfile.TemporaryDirectory() as directory:
            dist = Path(directory)
            output = dist / "Gladius-1.0.0-Setup.exe"
            with patch.object(build, "DIST", dist), \
                    patch.object(build, "find_iscc", return_value="ISCC.exe"), \
                    patch.object(build.subprocess, "run",
                                 side_effect=lambda *a, **k: output.write_bytes(b"MZ")) as run:
                self.assertEqual(build.build_installer("1.0.0"), output)
            command = run.call_args.args[0]
            self.assertIn("/DAppVersion=1.0.0", command)
            self.assertEqual(Path(command[-1]).name, "gladius.iss")

    def test_missing_compiler_fails_before_build(self):
        with patch.object(build.shutil, "which", return_value=None), \
                patch.object(build.Path, "is_file", return_value=False):
            with self.assertRaises(SystemExit):
                build.find_iscc()

    def test_render_targets_setup_installer(self):
        with tempfile.TemporaryDirectory() as directory:
            with patch.object(manifests, "OUT", Path(directory) / "manifests"):
                paths = manifests.render("1.0.0", "a" * 64)
                installer = next(p for p in paths if p.name.endswith("installer.yaml"))
                text = installer.read_text(encoding="utf-8")
                self.assertIn("InstallerType: inno", text)
                self.assertIn("Gladius-1.0.0-Setup.exe", text)
                self.assertIn("InstallerSha256: " + "a" * 64, text)
                self.assertNotIn("NestedInstallerType", text)


if __name__ == "__main__":
    unittest.main()
