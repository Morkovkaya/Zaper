from pathlib import Path
import re
import unittest


class WorkflowActionTests(unittest.TestCase):
    def test_windows_ci_runs_real_application_exclusion_regressions(self):
        script=(Path(__file__).resolve().parents[1]/'test-windows.ps1').read_text()
        for switch,report in (
            ('--test-exclusions','exclusions.txt'),
            ('--test-save-exclusions','save-exclusions.txt'),
        ):
            self.assertIn(switch,script, f'Windows CI must execute {switch}')
            self.assertIn(report,script, f'Windows CI must retain {report} evidence')

    def test_windows_ci_runs_engine_health_regression(self):
        script=(Path(__file__).resolve().parents[1]/'test-windows.ps1').read_text()
        self.assertIn("Run-Suite $app '--test-engine-health'",script)
        self.assertIn("'engine-health-test.txt'",script)
        self.assertIn("Run-Suite $app '--test-diagnostic-log-reader'",script)
        self.assertIn("'diagnostic-log-reader-test.txt'",script)
        self.assertIn("Run-Suite $app '--test-bounded-log'",script)
        self.assertIn("'bounded-log-test.txt'",script)
        self.assertIn("Run-Suite $app '--test-udp-diagnostics'",script)
        self.assertIn("'udp-diagnostics-test.txt'",script)

    def test_windows_installer_ci_checks_installed_runtime_manifest(self):
        script=(Path(__file__).resolve().parents[1]/'test-windows.ps1').read_text()
        self.assertIn("Run-App \"$target\\app\\Zapret2Manager.exe\" '--check-runtime'",script)
        self.assertIn('runtime-package-test.txt',script)

    def test_windows_ci_retries_only_known_transient_engine_dll_initialization_failure(self):
        script=(Path(__file__).resolve().parents[1]/'test-windows.ps1').read_text()
        self.assertRegex(script,r"\$knownTransient\s*=.*(?:ошибка инициализации DLL|C0000142)")

    def test_windows_ci_installs_canary_over_the_latest_stable_package(self):
        root=Path(__file__).resolve().parents[2]
        script=(root/'scripts'/'test-windows.ps1').read_text()
        workflow=(root/'.github'/'workflows'/'build.yml').read_text()
        self.assertIn('[string]$BaselineInstaller',script)
        self.assertIn('Install-TestPackage $BaselineInstaller $target',script)
        self.assertIn('Install-TestPackage $installer $target',script)
        self.assertIn('Download latest stable Windows installer for upgrade regression',workflow)
        self.assertIn('-BaselineInstaller "${{ steps.stable.outputs.path }}"',workflow)

    def test_artifact_and_checkout_actions_use_current_node_runtimes(self):
        workflow=(Path(__file__).resolve().parents[2]/'.github'/'workflows'/'build.yml').read_text()
        minimum_major={'checkout':7,'upload-artifact':7,'download-artifact':8}
        for action,major in minimum_major.items():
            refs=re.findall(rf'uses:\s+actions/{re.escape(action)}@([0-9a-f]{{40}})\s+#\s+v(\d+)\.\d+\.\d+',workflow)
            self.assertTrue(refs, f'{action} must be pinned to an immutable commit SHA')
            self.assertTrue(all(int(tag)>=major for _,tag in refs), f'{action} must not use a Node 20-era release')

    def test_dependabot_updates_github_actions_monthly(self):
        config=(Path(__file__).resolve().parents[2]/'.github'/'dependabot.yml').read_text()
        self.assertIn('package-ecosystem: github-actions',config)
        self.assertIn('directory: /',config)
        self.assertIn('interval: monthly',config)

    def test_release_publication_is_gated_to_main(self):
        root=Path(__file__).resolve().parents[2]
        workflow=(root/'.github'/'workflows'/'build.yml').read_text()
        self.assertRegex(workflow,r"(?m)^  publish-preview:\n    if: github\.event_name == 'workflow_dispatch' && github\.ref == 'refs/heads/main' && \(inputs\.release_channel == 'canary' \|\| inputs\.release_channel == 'beta'\)$")
        self.assertRegex(workflow,r"(?m)^  publish:\n    if: github\.event_name == 'push' && github\.ref == 'refs/heads/main'$")
        self.assertRegex(workflow,r'(?ms)^  publish-preview:.*?^    permissions:\n      contents: write\n      issues: read$')
        self.assertRegex(workflow,r'(?ms)^  publish:.*?^    permissions:\n      contents: write\n      issues: read$')
        self.assertRegex(workflow,r'(?m)^      release_channel:\n(?:.*\n){0,4}        options: \[verify, canary, beta\]$')
        readme=(root/'README.md').read_text(encoding='utf-8')
        self.assertIn('Запуск workflow с другой ветки может собрать артефакты, но не публикует релиз.',readme)

    def test_documentation_only_changes_skip_packaging_workflow_and_run_docs_checks(self):
        root=Path(__file__).resolve().parents[2]
        build=(root/'.github'/'workflows'/'build.yml').read_text(encoding='utf-8')
        docs=(root/'.github'/'workflows'/'docs.yml').read_text(encoding='utf-8')
        paths=('README.md','CHANGELOG.md','linux/README.md','docs/**','.github/ISSUE_TEMPLATE/**','scripts/tests/test_documentation.py')
        self.assertRegex(build,r'(?ms)^  push:\n(?:.*\n){0,4}    paths-ignore:')
        self.assertRegex(build,r'(?ms)^  pull_request:\n    paths-ignore:')
        for path in paths:
            self.assertIn(path,build)
            self.assertIn(path,docs)
        self.assertIn('python3 -m unittest scripts.tests.test_documentation -v',docs)
        self.assertIn('permissions:\n  contents: read',docs)
        self.assertRegex(docs,r'uses:\s+actions/checkout@[0-9a-f]{40}\s+#\s+v7\.0\.1')


if __name__=='__main__': unittest.main()
