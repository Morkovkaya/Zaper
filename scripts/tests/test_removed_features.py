from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]


class RemovedFeatureTests(unittest.TestCase):
    def test_faceit_domain_is_not_in_the_shipped_user_hostlist(self):
        path = ROOT / 'vendor/runtime/lists/list-general-user.txt'
        domains = {
            line.split('#', 1)[0].strip().lower()
            for line in path.read_text(encoding='utf-8').splitlines()
            if line.split('#', 1)[0].strip()
        }
        self.assertNotIn('faceit.com', domains)


if __name__ == '__main__':
    unittest.main()
