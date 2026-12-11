#!/usr/bin/env python3
"""Publish exact CI artifacts. Only the trusted-main workflow grants write access."""
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT / 'scripts') not in sys.path:
    sys.path.insert(0, str(ROOT / 'scripts'))
from release_notes import find_notes_start_tag, issue_20_is_open, known_issues_section, user_change_section


def metadata(root=ROOT):
    windows = re.search(r'AssemblyVersion\("(\d+\.\d+\.\d+)\.0"\)', (root/'src/AssemblyInfo.cs').read_text())[1]
    installer = (root/'installer/setup.iss').read_text()
    if f'AppVersion={windows}\n' not in installer or f'OutputBaseFilename=Zapret2Manager-Setup-{windows}-x64\n' not in installer:
        raise ValueError('Windows assembly and installer versions differ')
    # Import only the simple version module from the checked-out, trusted source.
    import importlib.util
    spec = importlib.util.spec_from_file_location('release_version', root/'linux/zaper_version.py')
    module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)
    if not re.fullmatch(r'\d+\.\d+\.\d+-linux\.\d+', module.VERSION):
        raise ValueError('Invalid Linux version')
    return dict(windows=windows, linux=module.VERSION, bundle=module.BUNDLE_NAME)


def gh(*args):
    result=subprocess.run(['gh', *args], capture_output=True, text=True)
    if result.returncode: raise RuntimeError(result.stderr.strip() or 'GitHub command failed')
    return result.stdout


def publish(directory, repo, commit, run=gh, issue_20_open=False):
    versions = metadata()
    pages = json.loads(run('api', '--paginate', '--slurp', f'repos/{repo}/releases?per_page=100'))
    releases = [item for page in pages for item in page]
    staged = []
    for platform in ('windows', 'linux'):
        version = versions[platform]; tag = 'v'+version
        existing = next((item for item in releases if item['tag_name']==tag), None)
        if existing and not existing['draft']:
            print(f'{tag} already published; leaving it unchanged')
            continue
        if existing and existing['target_commitish'] != commit:
            raise ValueError('Existing draft targets another commit: '+tag)
        name = f'Zapret2Manager-Setup-{version}-x64.exe' if platform=='windows' else f'Zaper-{version}-universal.tar.gz'
        matches = list(Path(directory).rglob(name))
        if len(matches)!=1 or matches[0].stat().st_size==0:
            raise ValueError('Missing or ambiguous tested artifact: '+name)
        artifact = matches[0]
        checksum = artifact.parent/f'SHA256-{version}.txt'
        checksum.write_text(hashlib.sha256(artifact.read_bytes()).hexdigest()+'  '+name+'\n')
        if not existing:
            start_tag = find_notes_start_tag(releases, platform, version)
            previous_release = next((item for item in releases if start_tag and item.get('tag_name') == start_tag), None)
            user_changes = user_change_section((ROOT/"CHANGELOG.md").read_text(encoding="utf-8"),
                                               previous_release.get('body') if previous_release else None)
            create_args = ['release', 'create', tag, '--repo', repo, '--target', commit, '--draft', '--title', 'Zaper '+version,
                           '--notes', f'Автоматический выпуск из проверенной сборки {commit}.\nWindows и Linux: все обязательные проверки CI пройдены.\nПроверяйте SHA256 перед ручной установкой.\n\n{user_changes}\n\n{known_issues_section(issue_20_open)}\n\nLinux: распакуйте архив и выполните `sudo ./install.sh install --with-deps`. Дальнейшие обновления: Обслуживание → Релизы / обновление приложения → Установить обновление. Настройки и состояние службы сохраняются.']
            if start_tag:
                create_args.extend(['--generate-notes', '--notes-start-tag', start_tag])
            run(*create_args)
        run('release', 'upload', tag, str(artifact), str(checksum), '--repo', repo, '--clobber')
        # Verify both the tested binary/package and its checksum sidecar before
        # either platform's stable release is made visible.
        assets = json.loads(run('release', 'view', tag, '--repo', repo, '--json', 'assets'))['assets']
        for expected_path in (artifact, checksum):
            received = next((item for item in assets if item['name']==expected_path.name), None)
            expected = 'sha256:'+hashlib.sha256(expected_path.read_bytes()).hexdigest()
            if (not received or received.get('digest')!=expected or
                    received.get('size')!=expected_path.stat().st_size):
                raise ValueError('Uploaded artifact digest/size mismatch: '+expected_path.name)
        staged.append((tag, platform, version))

    # Do not expose a partial stable release if the other platform failed to
    # build, upload, or verify. A retry can safely finish any existing draft.
    published = []
    for tag, platform, version in staged:
        # Older Windows versions use releases/latest; a Linux-only release must not take it over.
        latest = platform=='windows'
        if latest:
            newer = [item for item in releases if not item['draft'] and not item['prerelease'] and re.fullmatch(r'v\d+\.\d+\.\d+', item['tag_name'])]
            latest = not any(tuple(map(int, item['tag_name'][1:].split('.'))) > tuple(map(int, version.split('.'))) for item in newer)
        run('release', 'edit', tag, '--repo', repo, '--draft=false', '--latest='+str(latest).lower())
        published.append(tag)
    return published


if __name__=='__main__':
    if sys.argv[1:] == ['metadata']:
        for key,value in metadata().items(): print(f'{key}={value}')
    elif len(sys.argv)==5 and sys.argv[1]=='publish':
        issue_20_open = issue_20_is_open(sys.argv[3], gh)
        publish(sys.argv[2], sys.argv[3], sys.argv[4], issue_20_open=issue_20_open)
    else: raise SystemExit('Usage: release.py metadata | publish ARTIFACTS REPO COMMIT')
