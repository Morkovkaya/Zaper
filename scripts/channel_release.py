#!/usr/bin/env python3
"""Prepare and publish manually requested Canary/Beta builds; Release stays separate."""
import argparse
import hashlib
import json
from datetime import datetime, timezone
from pathlib import Path
import re
import subprocess
import sys
import urllib.request

if str(Path(__file__).resolve().parent) not in sys.path:
    sys.path.insert(0, str(Path(__file__).resolve().parent))
from release_notes import find_notes_start_tag

WINDOWS_VERSION = re.compile(r'AssemblyVersion\("(\d+\.\d+\.\d+)\.0"\)')
LINUX_VERSION = re.compile(r"VERSION\s*=\s*APP_VERSION\s*\+\s*'(-linux\.\d+)'\s*$", re.M)
LINUX_APP_VERSION = re.compile(r"^APP_VERSION\s*=\s*'(\d+\.\d+\.\d+)'\s*$", re.M)
CHANNELS = ('canary', 'beta')


def prepare(root, channel, sequence):
    if channel not in CHANNELS: raise ValueError('Preview channel must be Canary or Beta')
    if not re.fullmatch(r'[1-9]\d{0,7}', str(sequence)): raise ValueError('Invalid preview sequence')
    root = Path(root)
    assembly = root / 'src/AssemblyInfo.cs'
    setup = root / 'installer/setup.iss'
    linux = root / 'linux/zaper_version.py'
    win_text = assembly.read_text(encoding='utf-8')
    match = WINDOWS_VERSION.search(win_text)
    if not match: raise ValueError('Cannot read stable Windows version')
    win_base = match.group(1)
    setup_text = setup.read_text(encoding='utf-8')
    replacements = ((r'(?m)^AppVersion=\d+\.\d+\.\d+(?:-(?:canary|beta)\.\d+)?$', f'AppVersion={win_base}-{channel}.{sequence}'),
                    (r'(?m)^OutputBaseFilename=Zapret2Manager-Setup-\d+\.\d+\.\d+(?:-(?:canary|beta)\.\d+)?-x64$', f'OutputBaseFilename=Zapret2Manager-Setup-{win_base}-{channel}.{sequence}-x64'))
    for pattern, replacement in replacements:
        setup_text, count = re.subn(pattern, replacement, setup_text)
        if count != 1: raise ValueError('Windows installer version metadata is missing or ambiguous')
    linux_text = linux.read_text(encoding='utf-8')
    lm = LINUX_VERSION.search(linux_text)
    app_match = LINUX_APP_VERSION.search(linux_text)
    if not lm or not app_match: raise ValueError('Cannot read stable Linux version')
    linux_version = app_match.group(1) + lm.group(1) + '-' + channel + '.' + str(sequence)
    linux_text, count = LINUX_VERSION.subn("VERSION = APP_VERSION + '" + lm.group(1) + '-' + channel + '.' + str(sequence) + "'", linux_text)
    if count != 1: raise ValueError('Linux version declaration is missing or ambiguous')
    setup.write_text(setup_text, encoding='utf-8')
    linux.write_text(linux_text, encoding='utf-8')
    return {'windows_version': win_base + '-' + channel + '.' + str(sequence),
            'linux_version': linux_version, 'linux_bundle': 'Zaper-' + linux_version}


def validate_canary(repo, tag, token):
    if not re.fullmatch(r'v\d+\.\d+\.\d+-canary\.\d+', tag): raise ValueError('Beta must use a versioned Canary tag')
    request = urllib.request.Request(f'https://api.github.com/repos/{repo}/releases/tags/{tag}', headers={
        'Accept': 'application/vnd.github+json', 'User-Agent': 'Zaper-release-channel',
        'Authorization': 'Bearer ' + token,
    })
    with urllib.request.urlopen(request, timeout=20) as response: release = json.loads(response.read(1024 * 1024))
    if release.get('draft') or not release.get('prerelease') or release.get('tag_name') != tag:
        raise ValueError('Beta source must be a published Canary release')
    return True


def gh(*args):
    result = subprocess.run(['gh', *args], capture_output=True, text=True)
    if result.returncode: raise RuntimeError(result.stderr.strip() or 'GitHub command failed')
    return result.stdout


def publish(directory, repo, commit, channel, sequence, windows_version, linux_version, run=gh):
    if channel not in CHANNELS: raise ValueError('Only Canary and Beta are preview channels')
    if not re.fullmatch(r'[1-9]\d{0,7}', str(sequence)): raise ValueError('Invalid preview sequence')
    windows_tag, linux_tag = 'v' + windows_version, 'v' + linux_version
    windows_name = 'Zapret2Manager-Setup-' + windows_version + '-x64.exe'
    linux_name = 'Zaper-' + linux_version + '-universal.tar.gz'
    root = Path(directory)
    artifacts = []
    for platform, tag, name in (('Windows', windows_tag, windows_name), ('Linux', linux_tag, linux_name)):
        matches = list(root.rglob(name))
        if len(matches) != 1 or matches[0].stat().st_size == 0: raise ValueError('Missing or ambiguous tested artifact: ' + name)
        artifact = matches[0]
        checksum = artifact.parent / ('SHA256-' + tag[1:] + '.txt')
        checksum.write_text(hashlib.sha256(artifact.read_bytes()).hexdigest() + '  ' + name + '\n', encoding='ascii')
        artifacts.append((platform, tag, artifact, checksum))
    releases = json.loads(run('api', '--paginate', '--slurp', f'repos/{repo}/releases?per_page=100'))
    releases = [item for page in releases for item in page]
    staged = []
    for platform, tag, artifact, checksum in artifacts:
        existing = next((item for item in releases if item['tag_name'] == tag), None)
        if existing and not existing['draft']:
            print(tag + ' already published; leaving it unchanged')
            continue
        if existing and existing.get('target_commitish') != commit: raise ValueError('Existing draft targets another commit: ' + tag)
        title = f'Zaper {platform} {channel.title()} {tag[1:]}'
        published_at = datetime.now(timezone.utc).isoformat(timespec='seconds').replace('+00:00', 'Z')
        start_tag = find_notes_start_tag(releases, platform.lower(), tag[1:], channel)
        notes = (f'Канал: {channel.title()}\nВерсия: {tag[1:]}\nДата публикации (UTC): {published_at}\nКоммит: {commit}\n'
                 f'Установщик: {artifact.name}\nКонтрольная сумма: {checksum.name}\n' +
                 ('Изменения: ниже приведён список коммитов от предыдущего выпуска этой платформы.\n' if start_tag else
                  'Изменения: первый выпуск этой платформы; список коммитов не сформирован.\n') +
                 'Известные проблемы: предварительная сборка может содержать ошибки; при сбоях вернитесь на Release.')
        if not existing:
            create_args = ['release', 'create', tag, '--repo', repo, '--target', commit, '--draft', '--prerelease',
                           '--title', title, '--notes', notes]
            if start_tag:
                create_args.extend(['--generate-notes', '--notes-start-tag', start_tag])
            run(*create_args)
        run('release', 'upload', tag, str(artifact), str(checksum), '--repo', repo, '--clobber')
        assets = json.loads(run('release', 'view', tag, '--repo', repo, '--json', 'assets'))['assets']
        expected = 'sha256:' + hashlib.sha256(artifact.read_bytes()).hexdigest()
        received = next((item for item in assets if item['name'] == artifact.name), None)
        if not received or received.get('digest') != expected or received.get('size') != artifact.stat().st_size:
            raise ValueError('Uploaded preview artifact digest/size mismatch: ' + artifact.name)
        staged.append((platform, tag))
    # Keep both platform releases as drafts until every artifact has uploaded
    # and its server-side digest/size has been checked.
    for _, tag in staged:
        run('release', 'edit', tag, '--repo', repo, '--draft=false', '--prerelease=true', '--latest=false')
    return [windows_tag, linux_tag]


def main(argv=None):
    parser = argparse.ArgumentParser()
    sub = parser.add_subparsers(dest='command', required=True)
    prep = sub.add_parser('prepare'); prep.add_argument('--root', required=True); prep.add_argument('--channel', choices=CHANNELS, required=True); prep.add_argument('--sequence', required=True)
    validate = sub.add_parser('validate-canary'); validate.add_argument('--repo', required=True); validate.add_argument('--tag', required=True)
    publish_parser = sub.add_parser('publish'); publish_parser.add_argument('--directory', required=True); publish_parser.add_argument('--repo', required=True); publish_parser.add_argument('--commit', required=True); publish_parser.add_argument('--channel', choices=CHANNELS, required=True); publish_parser.add_argument('--sequence', required=True); publish_parser.add_argument('--windows-version', required=True); publish_parser.add_argument('--linux-version', required=True)
    args = parser.parse_args(argv)
    if args.command == 'prepare': result = prepare(args.root, args.channel, args.sequence)
    elif args.command == 'validate-canary': result = validate_canary(args.repo, args.tag, os.environ.get('GH_TOKEN', ''))
    else: result = publish(args.directory, args.repo, args.commit, args.channel, args.sequence, args.windows_version, args.linux_version)
    if isinstance(result, dict):
        for key, value in result.items(): print(key + '=' + value)
    else: print(json.dumps(result))


if __name__ == '__main__': main()
