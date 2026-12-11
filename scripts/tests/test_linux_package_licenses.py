import hashlib
import importlib.util
import io
from pathlib import Path
import shutil
import tarfile
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('package_linux', ROOT / 'scripts/package-linux.py')
package_linux = importlib.util.module_from_spec(spec)
spec.loader.exec_module(package_linux)


class LinuxPackageLicenseTests(unittest.TestCase):
    def test_built_archive_contains_project_component_and_engine_source_licenses(self):
        with tempfile.TemporaryDirectory() as temp:
            temp = Path(temp)
            source_root = temp / 'source'
            shutil.copytree(ROOT / 'linux', source_root / 'linux')
            shutil.copytree(ROOT / 'vendor/runtime', source_root / 'vendor/runtime')
            shutil.copy2(ROOT / 'LICENSE', source_root / 'LICENSE')
            shutil.copy2(ROOT / 'THIRD_PARTY_NOTICES.md', source_root / 'THIRD_PARTY_NOTICES.md')

            source_archive = temp / 'upstream.tar.gz'
            binaries = {'x86_64': b'fixture x86_64 engine', 'arm64': b'fixture arm64 engine'}
            with tarfile.open(source_archive, 'w:gz') as archive:
                license_info = tarfile.TarInfo('zapret2-v1.0.8/docs/LICENSE.txt')
                license_info.size = len(b'upstream license')
                archive.addfile(license_info, io.BytesIO(b'upstream license'))
                for arch, data in binaries.items():
                    info = tarfile.TarInfo(f'zapret2-v1.0.8/binaries/linux-{arch}/nfqws2')
                    info.size = len(data)
                    archive.addfile(info, io.BytesIO(data))

            package_linux.ROOT = source_root
            package_linux.ARCHIVE_SHA256 = hashlib.sha256(source_archive.read_bytes()).hexdigest()
            package_linux.HASHES = {arch: hashlib.sha256(data).hexdigest() for arch, data in binaries.items()}
            package_dir = package_linux.package(source_archive, temp / 'dist')
            bundle = temp / 'dist' / (package_dir.name + '-universal.tar.gz')

            with tarfile.open(bundle, 'r:gz') as archive:
                names = {member.name for member in archive.getmembers() if member.isfile() and member.size > 0}

            base = package_dir.name
            required = {
                f'{base}/LICENSE',
                f'{base}/THIRD_PARTY_NOTICES.md',
                f'{base}/zapret2-v1.0.8-source.tar.gz',
                f'{base}/runtime/licenses/curl.txt',
                f'{base}/runtime/licenses/Cygwin.html',
                f'{base}/runtime/licenses/Cygwin-COPYING.txt',
                f'{base}/runtime/licenses/Cygwin-COPYING.LIB.txt',
                f'{base}/runtime/licenses/Flowseal-wssize-MIT.txt',
                f'{base}/runtime/licenses/nghttp2.txt',
                f'{base}/runtime/licenses/nghttp3.txt',
                f'{base}/runtime/licenses/OpenSSL.txt',
                f'{base}/runtime/licenses/SOURCES.txt',
                f'{base}/runtime/licenses/WinDivert.txt',
                f'{base}/runtime/licenses/zapret2.txt',
            }
            self.assertTrue(required.issubset(names), f'missing from package: {sorted(required - names)}')

    def test_archive_validator_rejects_missing_component_license(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / 'incomplete.tar.gz'
            base = package_linux.BUNDLE_NAME
            with tarfile.open(path, 'w:gz') as archive:
                payload = b'license content'
                for relative in package_linux.REQUIRED_LICENSES:
                    if relative.endswith('/WinDivert.txt'):
                        continue
                    info = tarfile.TarInfo(f'{base}/{relative}')
                    info.size = len(payload)
                    archive.addfile(info, io.BytesIO(payload))
            with self.assertRaisesRegex(ValueError, 'WinDivert.txt'):
                package_linux.validate_bundle_archive(path)


if __name__ == '__main__':
    unittest.main()
