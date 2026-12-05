import hashlib
import importlib.util
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
LUA_HASHES = {
    "zapret-antidpi.lua": "ff6165a12d37915a98caef6462fe5bdd0138e567e447d1f65e33b5bb4e398424",
    "zapret-auto.lua": "030eb5e592438f47bc22d8f425f000f193649f80078aaebeb4e2f91622e9f4c6",
    "zapret-lib.lua": "79046853613128d8fcba19921a90ec91187f877ead6b893b155c1d7f7804e74e",
    "zapret-obfs.lua": "f91caa877499d949edeeb2695b996a96644f148c13682321a9b3d26749d9edea",
    "zapret-pcap.lua": "6866c37c92fbc62075accf94228da48af618c7f416edc682eba99b2196e05f45",
    "zapret-tests.lua": "82664cb50a751a531b63dce094ac03de5045b16b489e726ff32a9a1034811459",
}


class UpstreamEnginePins(unittest.TestCase):
    def test_linux_engine_is_pinned_to_official_108_release(self):
        spec = importlib.util.spec_from_file_location("package_linux", ROOT / "scripts/package-linux.py")
        package = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(package)

        self.assertEqual(package.VERSION, "v1.0.8")
        self.assertEqual(package.ARCHIVE_SHA256, "fbd2c39941eea436dce5df4ab51fd19163f31d6b6b49131195400cc552fe77ff")
        self.assertEqual(package.HASHES["x86_64"], "64e15c01f1c0d29f4f42f3a069dff635d08d53dde59cf64aaf551672e2749e32")
        self.assertEqual(package.HASHES["arm64"], "46d2dc2ddb20d103a3675727531068e7c98f637ae69add5ff4d9b0df04915fea")
        for name, expected in LUA_HASHES.items():
            contents = (ROOT / "vendor/runtime/lua" / name).read_bytes().replace(b"\r\n", b"\n")
            self.assertEqual(hashlib.sha256(contents).hexdigest(), expected, name)

    def test_windows_engine_matches_pinned_official_bundle(self):
        binary = ROOT / "vendor/runtime/winws2.exe"
        digest = hashlib.sha256(binary.read_bytes()).hexdigest().upper()
        expected = "9118B6B67C9F666F22C86F79323937B8F0D79F4358F1EEC96F6C00CBDD61BED6"
        self.assertEqual(digest, expected)

        installer = (ROOT / "installer/setup.iss").read_text()
        self.assertRegex(installer, re.compile(r"RuntimeDifferent\('winws2\.exe',\s*'" + expected + r"'\)", re.IGNORECASE))
        sources = (ROOT / "vendor/runtime/licenses/SOURCES.txt").read_text()
        self.assertIn("zapret2 / winws2 1.0.8", sources)
        self.assertIn("caf11b2d799325453e7eb9faa7217f771a268bfb", sources)


if __name__ == "__main__":
    unittest.main()
