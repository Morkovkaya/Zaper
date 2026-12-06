from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2]


class DocumentationTests(unittest.TestCase):
    def test_readme_explains_how_to_reach_preview_channels_from_stable_3_8_30(self):
        readme = (ROOT / 'README.md').read_text(encoding='utf-8')
        self.assertIn('https://github.com/Morkovkaya/Zaper/releases/tag/v3.8.30-canary.177', readme)
        self.assertIn('https://github.com/Morkovkaya/Zaper/releases/tag/v3.8.30-beta.179', readme)
        self.assertNotIn('3.8.30-canary.169', readme)
        self.assertIn('сверьте контрольную сумму', readme)
        self.assertIn('После установки Canary или Beta', readme)
        self.assertIn('(Get-FileHash .\\Zapret2Manager-Setup-3.8.30-beta.179-x64.exe -Algorithm SHA256).Hash', readme)
        self.assertIn('SHA256-3.8.30-beta.179.txt', readme)

    def test_readme_support_link_uses_enabled_issue_tracker(self):
        readme = (ROOT / 'README.md').read_text(encoding='utf-8')
        self.assertIn('https://github.com/Morkovkaya/Zaper/issues', readme)
        self.assertNotIn('https://github.com/Morkovkaya/Zaper/discussions', readme)


if __name__ == '__main__':
    unittest.main()
