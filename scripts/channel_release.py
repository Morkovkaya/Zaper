#!/usr/bin/env python3
"""Prepare and publish manually requested Canary/Beta builds; Release stays separate."""
import argparse
import hashlib
import json
import os
from datetime import datetime, timezone
from pathlib import Path
import re
import subprocess
import sys
import time
import urllib.request

if str(Path(__file__).resolve().parent) not in sys.path:
    sys.path.insert(0, str(Path(__file__).resolve().parent))
from release_notes import find_notes_start_tag, issue_20_is_open, known_issues_section, user_change_section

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


def _github_json(url, token):
    request = urllib.request.Request(url, headers={
        'Accept': 'application/vnd.github+json', 'User-Agent': 'Zaper-release-channel',
        'Authorization': 'Bearer ' + token,
    })
    with urllib.request.urlopen(request, timeout=20) as response:
        return json.loads(response.read(4 * 1024 * 1024))


def _validate_published_canary(release, tag):
    if release.get('draft') or not release.get('prerelease') or release.get('tag_name') != tag:
        raise ValueError('Beta source must be a published Canary release')
    body = release.get('body') or ''
    commit = re.search(r'(?m)^Коммит:\s*([0-9a-f]{40})\s*$', body)
    if not commit:
        raise ValueError('Canary release is missing its source commit identity')
    return commit.group(1)


def _validate_release_assets(release, artifact, checksum):
    assets = {asset.get('name'): asset for asset in release.get('assets', []) if isinstance(asset, dict)}
    for name in (artifact, checksum):
        asset = assets.get(name)
        if (not asset or not isinstance(asset.get('size'), int) or asset['size'] <= 0 or
                not re.fullmatch(r'sha256:[0-9a-fA-F]{64}', str(asset.get('digest') or ''))):
            raise ValueError('Canary release is missing a verified SHA-256 asset: ' + name)


def validate_canary(repo, tag, token, fetch_json=None):
    match = re.fullmatch(r'v(\d+\.\d+\.\d+)-canary\.(\d+)', tag)
    if not match: raise ValueError('Beta must use a versioned Canary tag')
    fetch_json = fetch_json or _github_json
    base_url = f'https://api.github.com/repos/{repo}'
    windows_release = fetch_json(base_url + f'/releases/tags/{tag}', token)
    windows_commit = _validate_published_canary(windows_release, tag)
    windows_version = match.group(1) + '-canary.' + match.group(2)
    _validate_release_assets(
        windows_release,
        'Zapret2Manager-Setup-' + windows_version + '-x64.exe',
        'SHA256-' + windows_version + '.txt',
    )

    sequence = match.group(2)
    linux_pattern = re.compile(rf'^v\d+\.\d+\.\d+-linux\.\d+-canary\.{sequence}$')
    releases = []
    page = 1
    while True:
        items = fetch_json(base_url + f'/releases?per_page=100&page={page}', token)
        if not isinstance(items, list): raise ValueError('GitHub returned an invalid Canary release list')
        releases.extend(items)
        if len(items) < 100: break
        page += 1
    linux_matches = [item for item in releases if linux_pattern.fullmatch(item.get('tag_name', ''))]
    if len(linux_matches) != 1:
        raise ValueError('Beta requires both Windows and Linux Canary releases from the same workflow run')
    linux_release = linux_matches[0]
    linux_tag = linux_release['tag_name']
    linux_commit = _validate_published_canary(linux_release, linux_tag)
    if linux_commit != windows_commit:
        raise ValueError('Windows and Linux Canary releases must use the same source commit')
    linux_version = linux_tag[1:]
    _validate_release_assets(
        linux_release,
        'Zaper-' + linux_version + '-universal.tar.gz',
        'SHA256-' + linux_version + '.txt',
    )
    return True


def gh(*args):
    result = subprocess.run(['gh', *args], capture_output=True, text=True)
    if result.returncode: raise RuntimeError(result.stderr.strip() or 'GitHub command failed')
    return result.stdout


def upload_preview_asset(run, tag, artifact, checksum, repo):
    args = ('release', 'upload', tag, str(artifact), str(checksum), '--repo', repo, '--clobber')
    for attempt in range(4):
        try:
            return run(*args)
        except RuntimeError as error:
            message = str(error).lower()
            missing_release = 'release not found' in message or ('404' in message and 'not found' in message)
            if not missing_release or attempt == 3:
                raise
            time.sleep(min(2 ** attempt, 4))


def publish(directory, repo, commit, channel, sequence, windows_version, linux_version, run=gh, issue_20_open=False):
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
        previous_release = next((item for item in releases if start_tag and item.get('tag_name') == start_tag), None)
        notes = (f'Канал: {channel.title()}\nВерсия: {tag[1:]}\nДата публикации (UTC): {published_at}\nКоммит: {commit}\n'
                 f'Установщик: {artifact.name}\nКонтрольная сумма: {checksum.name}\n' +
                 user_change_section((Path(__file__).resolve().parents[1] / 'CHANGELOG.md').read_text(encoding='utf-8'),
                                     previous_release.get('body') if previous_release else None) + '\n' +
                 known_issues_section(issue_20_open) + '\n' +
                 'Предварительная сборка может содержать ошибки; при сбоях вернитесь на Release.')
        if not existing:
            create_args = ['release', 'create', tag, '--repo', repo, '--target', commit, '--draft', '--prerelease',
                           '--title', title, '--notes', notes]
            if start_tag:
                create_args.extend(['--generate-notes', '--notes-start-tag', start_tag])
            run(*create_args)
        upload_preview_asset(run, tag, artifact, checksum, repo)
        assets = json.loads(run('release', 'view', tag, '--repo', repo, '--json', 'assets'))['assets']
        for expected_path in (artifact, checksum):
            expected = 'sha256:' + hashlib.sha256(expected_path.read_bytes()).hexdigest()
            received = next((item for item in assets if item['name'] == expected_path.name), None)
            if (not received or received.get('digest') != expected or
                    received.get('size') != expected_path.stat().st_size):
                raise ValueError('Uploaded preview artifact digest/size mismatch: ' + expected_path.name)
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
    else:
        issue_20_open = issue_20_is_open(args.repo, gh)
        result = publish(args.directory, args.repo, args.commit, args.channel, args.sequence, args.windows_version, args.linux_version, issue_20_open=issue_20_open)
    if isinstance(result, dict):
        for key, value in result.items(): print(key + '=' + value)
    else: print(json.dumps(result))


if __name__ == '__main__': main()
