from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2]


class DocumentationTests(unittest.TestCase):
    def test_readme_support_link_uses_enabled_issue_tracker(self):
        readme = (ROOT / 'README.md').read_text(encoding='utf-8')
        self.assertIn('https://github.com/Morkovkaya/Zaper/issues', readme)
        self.assertNotIn('https://github.com/Morkovkaya/Zaper/discussions', readme)


if __name__ == '__main__':
    unittest.main()
