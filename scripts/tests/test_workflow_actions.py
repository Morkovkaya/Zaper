from pathlib import Path
import re
import unittest


class WorkflowActionTests(unittest.TestCase):
    def test_artifact_and_checkout_actions_use_current_node_runtimes(self):
        workflow=(Path(__file__).resolve().parents[2]/'.github'/'workflows'/'build.yml').read_text()
        expected={'checkout':'v7','upload-artifact':'v7','download-artifact':'v8'}
        for action,version in expected.items():
            refs=re.findall(rf'uses:\s+actions/{re.escape(action)}@(v\d+)',workflow)
            self.assertTrue(refs, f'{action} must be present in the build workflow')
            self.assertEqual(set(refs),{version}, f'{action} must use {version}, avoiding the deprecated Node 20 runtime')


if __name__=='__main__': unittest.main()
