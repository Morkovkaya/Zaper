from pathlib import Path
import importlib.util
import re
import unittest


ROOT = Path(__file__).resolve().parents[2]


class DocumentationTests(unittest.TestCase):
    def test_published_versions_have_archived_changelog_sections(self):
        changelog = (ROOT / 'CHANGELOG.md').read_text(encoding='utf-8')
        self.assertRegex(changelog, r'(?m)^## Изменения 3\.8\.34 / Linux 3\.8\.1-linux\.9$')
        unreleased = changelog.split('## Не выпущено', 1)[1].split('## ', 1)[0].strip()
        self.assertEqual(unreleased, '')

    def test_platform_readmes_match_published_artifact_versions(self):
        assembly = (ROOT / 'src' / 'AssemblyInfo.cs').read_text(encoding='utf-8')
        windows_version = re.search(r'AssemblyVersion\("(\d+\.\d+\.\d+)\.0"\)', assembly).group(1)
        linux_spec = importlib.util.spec_from_file_location('zaper_version', ROOT / 'linux' / 'zaper_version.py')
        linux_version = importlib.util.module_from_spec(linux_spec)
        linux_spec.loader.exec_module(linux_version)
        readme = (ROOT / 'README.md').read_text(encoding='utf-8')
        linux_readme = (ROOT / 'linux' / 'README.md').read_text(encoding='utf-8')
        self.assertIn(f'Версия **{windows_version}**', readme)
        self.assertIn(f'**{linux_version.VERSION}**', readme)
        self.assertIn(linux_version.VERSION, linux_readme.splitlines()[0])
        self.assertIn(f'Zaper-{linux_version.VERSION}-universal.tar.gz', linux_readme)

    def test_cygwin_license_page_has_its_linked_license_texts_offline(self):
        licenses = ROOT / 'vendor' / 'runtime' / 'licenses'
        page = (licenses / 'Cygwin.html').read_text(encoding='utf-8')
        for href, filename, heading in (
            ('Cygwin-COPYING.txt', 'Cygwin-COPYING.txt', 'GNU GENERAL PUBLIC LICENSE'),
            ('Cygwin-COPYING.LIB.txt', 'Cygwin-COPYING.LIB.txt', 'GNU LESSER GENERAL PUBLIC LICENSE'),
        ):
            self.assertIn(f'href="{href}"', page)
            text = (licenses / filename).read_text(encoding='utf-8')
            self.assertIn(heading, text)
            self.assertIn('Version 3, 29 June 2007', text)

    def test_bug_report_template_collects_reproduction_context_and_safe_diagnostics(self):
        template = (ROOT / '.github' / 'ISSUE_TEMPLATE' / 'bug_report.md').read_text(encoding='utf-8')
        for expected in ('Версия Zaper', 'Windows или Linux', 'Шаги воспроизведения', 'Сколько времени работала служба', 'протокол (TCP или UDP)', 'адрес и порт назначения', 'перед перезапуском службы', 'Экспорт диагностики', 'проверьте его содержимое на личные данные', 'пароли, токены'):
            self.assertIn(expected, template)

    def test_readme_describes_channels_as_part_of_released_stable_3_8_31(self):
        readme = (ROOT / 'README.md').read_text(encoding='utf-8')
        update = readme.split('## Обновление', 1)[1].split('## Диагностика', 1)[0]
        self.assertIn('https://github.com/Morkovkaya/Zaper/releases', update)
        self.assertIn('В стабильном Windows-релизе **3.8.31** и новее доступен выбор каналов обновления.', update)
        self.assertNotIn('Чтобы включить выбор каналов', update)
        self.assertNotRegex(update, r'v?\d+\.\d+\.\d+-(?:canary|beta)\.\d+')
        self.assertIn('Сравните полученное значение с первой строкой соответствующего файла', update)
        self.assertIn('SHA256-<версия>.txt', update)
        self.assertIn('Get-FileHash $installer.FullName -Algorithm SHA256', update)
        self.assertIn('После обновления можно выбрать Canary или Beta', update)

    def test_readme_explains_manual_recovery_when_old_updater_cannot_use_tls(self):
        readme = (ROOT / 'README.md').read_text(encoding='utf-8')
        update = readme.split('## Обновление', 1)[1].split('## Диагностика', 1)[0]
        self.assertIn('TLS', update)
        self.assertIn('3.8.32', update)
        self.assertIn('3.8.34', update)
        self.assertIn('HTTP/HTTPS proxy', update)
        self.assertIn('запустите его поверх текущей установки', update)
        self.assertIn('SHA-256', update)

    def test_readme_support_link_uses_enabled_issue_tracker(self):
        readme = (ROOT / 'README.md').read_text(encoding='utf-8')
        self.assertIn('https://github.com/Morkovkaya/Zaper/issues', readme)
        self.assertNotIn('https://github.com/Morkovkaya/Zaper/discussions', readme)

    def test_readme_explains_engine_health_telemetry_for_long_running_failures(self):
        readme = (ROOT / 'README.md').read_text(encoding='utf-8')
        self.assertIn('Каждые 5 минут', readme)
        self.assertIn('рабочую и частную память', readme)
        self.assertIn('количество дескрипторов и потоков', readme)
        self.assertIn('engine-health-history.txt', readme)
        self.assertIn('до 2016 health-снимков (до 7 дней)', readme)
        self.assertIn('Сводка отмечает паузы более 10 минут', readme)
        self.assertIn('Общий журнал службы ограничен 4 МиБ и хранит два предыдущих ротационных файла', readme)
        self.assertIn('отдельный ограниченный журнал сохраняет', readme)
        self.assertIn('Экспорт объединяет обе истории без дублей', readme)
        self.assertIn('версию/сборку Windows, архитектуру и CLR', readme)
        self.assertIn('UDP-счётчики IPv4/IPv6', readme)
        self.assertIn('счётчики ошибок/отброшенных IP-пакетов активных сетевых интерфейсов', readme)
        self.assertIn('имена сетевых интерфейсов не сохраняются', readme)
        self.assertIn('сравнению TCP/UDP/IP-счётчиков за период', readme)
        self.assertIn('могут включать трафик других приложений', readme)
        self.assertIn('максимумами TCP-состояний с временными отметками', readme)
        self.assertIn('Адреса и порты соединений и имена сетевых интерфейсов не сохраняются', readme)

    def test_readme_explains_optional_discord_and_youtube_modes(self):
        readme = (ROOT / 'README.md').read_text(encoding='utf-8')
        self.assertIn('EXP (Flowseal 2.0.0)', readme)
        self.assertIn('по умолчанию', readme)
        self.assertIn('исходящий UDP', readme)
        self.assertIn('YouTube WS', readme)
        self.assertIn('снизить скорость', readme)


if __name__ == '__main__':
    unittest.main()
