import importlib.util
from pathlib import Path
import unittest

spec = importlib.util.spec_from_file_location(
    'release_notes', Path(__file__).resolve().parents[1] / 'release_notes.py')
release_notes = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release_notes)


class ReleaseNotesTests(unittest.TestCase):
    def test_user_change_notes_extract_only_the_unreleased_changelog_section(self):
        changelog = '''# История изменений

## Не выпущено
- Исправлен безопасный запуск службы.
- Проверка обновления ограничивает размер загрузки.

## Изменения 3.8.30
- Сохранение позиции окна.
'''
        self.assertEqual(release_notes.user_change_notes(changelog), [
            'Исправлен безопасный запуск службы.',
            'Проверка обновления ограничивает размер загрузки.',
        ])
        self.assertIn('Изменения для пользователей:\n- Исправлен безопасный запуск службы.',
                      release_notes.user_change_section(changelog))

    def test_missing_unreleased_notes_fail_closed(self):
        with self.assertRaisesRegex(ValueError, 'Не выпущено'):
            release_notes.user_change_notes('# История изменений\n\n## 3.8.30\n- Старое изменение\n')

    def test_empty_unreleased_section_is_valid_after_a_release(self):
        changelog = '# История изменений\n\n## Не выпущено\n\n## Изменения 3.8.31\n- Выпущено.\n'
        self.assertEqual(release_notes.user_change_notes(changelog), [])
        self.assertEqual(release_notes.user_change_section(changelog), '')

    def test_release_notes_never_repeat_previously_released_entries(self):
        changelog = '# История изменений\n\n## Не выпущено\n\n## Изменения 3.8.31\n- Старое изменение.\n'
        section = release_notes.user_change_section(changelog)
        self.assertNotIn('Старое изменение', section)
        self.assertNotIn('Изменения для пользователей:', section)

    def test_preview_notes_include_only_changes_not_in_previous_same_channel_release(self):
        changelog = '''# История изменений

## Не выпущено
- Уже включённое исправление.
- Новое исправление Discord.
'''
        previous = '''Канал: Canary
Изменения для пользователей:
- Уже включённое исправление.
Известные проблемы:
- Причина не подтверждена.
## What's Changed
* A previous PR
'''
        self.assertEqual(
            release_notes.user_change_section(changelog, previous),
            'Изменения для пользователей:\n- Новое исправление Discord.')

    def test_known_issue_notes_describe_open_long_run_tcp_report_without_claiming_a_cause(self):
        notes = release_notes.known_issues_section(issue_20_open=True)
        self.assertIn('[issue #20](https://github.com/Morkovkaya/Zaper/issues/20)', notes)
        self.assertIn('13–15 часов', notes)
        self.assertIn('Причина и исправление не подтверждены', notes)
        self.assertIn('диагностические данные пока не приложены', notes)

    def test_known_issue_notes_link_to_issues_when_report_is_closed(self):
        notes = release_notes.known_issues_section(issue_20_open=False)
        self.assertIn('открытые [Issues](https://github.com/Morkovkaya/Zaper/issues)', notes)
        self.assertNotIn('issue #20', notes)

    def test_issue_state_is_read_from_the_repository_and_unknown_state_fails_closed(self):
        calls = []
        def run(*args):
            calls.append(args)
            return 'open\n'
        self.assertTrue(release_notes.issue_20_is_open('owner/repo', run))
        self.assertEqual(calls, [('api', 'repos/owner/repo/issues/20', '--jq', '.state')])
        with self.assertRaisesRegex(RuntimeError, 'known issue #20'):
            release_notes.issue_20_is_open('owner/repo', lambda *_: '')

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
