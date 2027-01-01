"""Guard the Apple silicon package, including helpers copied from plug-ins."""
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase, mock
import runpy

UNITY = Path(__file__).resolve().parents[1]
tools = runpy.run_path(str(UNITY / "Tools/package-macos.py"))


class MacTarget(TestCase):
    def test_apple_silicon_build(self):
        flow = (UNITY.parent / ".github/workflows/unity-macos.yml").read_text()
        self.assertEqual(flow.count("runs-on: macos-26"), 2)
        self.assertNotIn("-intel", flow)
        self.assertNotIn("x86_64", flow)
        self.assertIn("Zhulu-macOS-arm64.zip.sha256", flow)
        self.assertIn("mac-evidence-arm64", flow)
        self.assertEqual(tools["SLICES"], {"arm64"})

    def test_launcher_is_arm_only(self):
        check = tools["check_slices"]
        for wrong in ("x86_64", "arm64 x86_64", "arm64 arm64e", ""):
            with self.subTest(archs=wrong), mock.patch.dict(check.__globals__, output=lambda *args: wrong):
                with self.assertRaises(ValueError):
                    check(Path("Zhulu"))

    def test_embedded_library(self):
        prepare = tools["prepare_library"]
        with TemporaryDirectory() as d:
            item = Path(d) / "test.dylib"
            item.write_text("x86_64")
            item.chmod(0o755)

            def archs(*args):
                return args[-1].read_text()

            def thin(args, check):
                self.assertTrue(check)
                self.assertEqual(args[:5], ["lipo", item, "-thin", "arm64", "-output"])
                args[-1].write_text("arm64")

            with mock.patch.dict(prepare.__globals__, output=archs), mock.patch("subprocess.run", side_effect=thin) as call:
                with self.assertRaises(ValueError):
                    prepare(item)
                item.write_text("x86_64 arm64")
                prepare(item)
                prepare(item)
                call.assert_called_once()
                self.assertTrue(item.stat().st_mode & 0o100)
                self.assertEqual(archs(item), "arm64")
