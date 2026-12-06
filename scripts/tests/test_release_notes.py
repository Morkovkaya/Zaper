import importlib.util
from pathlib import Path
import unittest

spec = importlib.util.spec_from_file_location(
    'release_notes', Path(__file__).resolve().parents[1] / 'release_notes.py')
release_notes = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release_notes)


class ReleaseNotesTests(unittest.TestCase):
    def test_windows_stable_notes_ignore_newer_linux_and_preview_releases(self):
        releases = [
            {'tag_name': 'v3.8.1-linux.7', 'draft': False, 'prerelease': False},
            {'tag_name': 'v3.8.30-canary.2', 'draft': False, 'prerelease': True},
            {'tag_name': 'v3.8.29', 'draft': False, 'prerelease': False},
            {'tag_name': 'v3.8.30', 'draft': True, 'prerelease': False},
        ]
        self.assertEqual(release_notes.find_notes_start_tag(releases, 'windows', '3.8.30'), 'v3.8.29')

    def test_linux_stable_notes_use_previous_linux_release(self):
        releases = [
            {'tag_name': 'v3.8.30', 'draft': False, 'prerelease': False},
            {'tag_name': 'v3.8.1-linux.6', 'draft': False, 'prerelease': False},
            {'tag_name': 'v3.8.1-linux.7', 'draft': True, 'prerelease': False},
        ]
        self.assertEqual(release_notes.find_notes_start_tag(releases, 'linux', '3.8.1-linux.7'), 'v3.8.1-linux.6')

    def test_preview_notes_choose_same_channel_and_fall_back_to_stable(self):
        releases = [
            {'tag_name': 'v3.8.30-canary.5', 'draft': False, 'prerelease': True},
            {'tag_name': 'v3.8.30-beta.2', 'draft': False, 'prerelease': True},
            {'tag_name': 'v3.8.29', 'draft': False, 'prerelease': False},
        ]
        self.assertEqual(release_notes.find_notes_start_tag(releases, 'windows', '3.8.30-canary.6', 'canary'), 'v3.8.30-canary.5')
        self.assertEqual(release_notes.find_notes_start_tag(releases, 'windows', '3.8.30-beta.3', 'beta'), 'v3.8.30-beta.2')
        self.assertEqual(release_notes.find_notes_start_tag(releases, 'windows', '3.8.30-beta.1', 'beta'), 'v3.8.29')

    def test_first_platform_release_has_no_cross_platform_start_tag(self):
        releases = [{'tag_name': 'v3.8.30', 'draft': False, 'prerelease': False}]
        self.assertIsNone(release_notes.find_notes_start_tag(releases, 'linux', '3.8.1-linux.1'))


if __name__ == '__main__':
    unittest.main()
