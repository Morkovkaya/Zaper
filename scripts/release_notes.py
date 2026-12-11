"""Build user-facing release notes and choose a same-platform/channel baseline."""
import re


def user_change_notes(changelog):
    """Return current user-facing bullets; fail closed if Unreleased is absent."""
    match = re.search(r'(?ms)^## Не выпущено\s*\n(.*?)(?=^## |\Z)', changelog)
    if not match:
        raise ValueError('В CHANGELOG.md отсутствует раздел «Не выпущено»')
    changes = re.findall(r'(?m)^-\s+(.+?)\s*$', match.group(1))
    return changes


def previous_user_change_notes(release_body):
    """Extract the user-change bullets from a previously published release."""
    if not release_body:
        return []
    match = re.search(
        r'(?ms)^Изменения для пользователей:\s*\n(.*?)(?=^Известные проблемы:|^## |^\*\*Full Changelog\*\*|\Z)',
        release_body,
    )
    if not match:
        return []
    return re.findall(r'(?m)^-\s+(.+?)\s*$', match.group(1))


def user_change_section(changelog, previous_release_body=None):
    changes = user_change_notes(changelog)
    previously_released = set(previous_user_change_notes(previous_release_body))
    changes = [change for change in changes if change not in previously_released]
    if not changes:
        return ''
    return 'Изменения для пользователей:\n' + '\n'.join('- ' + change for change in changes)


def known_issues_section(issue_20_open):
    if issue_20_open:
        return ('Известные проблемы:\n'
                '- Открытый [issue #20](https://github.com/Morkovkaya/Zaper/issues/20): по сообщению пользователя, '
                'после 13–15 часов работы TCP-соединения перестают устанавливаться. '
                'Причина и исправление не подтверждены; диагностические данные пока не приложены.')
    return 'Известные проблемы: см. открытые [Issues](https://github.com/Morkovkaya/Zaper/issues).'


def issue_20_is_open(repo, run):
    state = run('api', f'repos/{repo}/issues/20', '--jq', '.state').strip()
    if state not in ('open', 'closed'):
        raise RuntimeError('Could not verify the state of known issue #20')
    return state == 'open'


def _version_key(tag, platform):
    if platform == 'windows':
        match = re.fullmatch(r'v(\d+)\.(\d+)\.(\d+)(?:-(canary|beta)\.(\d+))?', tag)
        if not match:
            return None
        major, minor, patch, channel, sequence = match.groups()
        return (int(major), int(minor), int(patch), 0, int(sequence or 0)), channel
    if platform == 'linux':
        match = re.fullmatch(r'v(\d+)\.(\d+)\.(\d+)-linux\.(\d+)(?:-(canary|beta)\.(\d+))?', tag)
        if not match:
            return None
        major, minor, patch, linux_sequence, channel, sequence = match.groups()
        return (int(major), int(minor), int(patch), int(linux_sequence), int(sequence or 0)), channel
    raise ValueError('Unknown release platform: ' + platform)


def find_notes_start_tag(releases, platform, version, channel=None):
    """Return the newest earlier tag for this platform/channel.

    A preview starts from the previous preview of its channel, or from the
    latest stable release for that platform when the channel has no history.
    A first platform release deliberately has no cross-platform baseline.
    """
    target_tag = 'v' + version
    target = _version_key(target_tag, platform)
    if target is None:
        raise ValueError('Invalid ' + platform + ' release tag: ' + target_tag)
    target_key, tag_channel = target
    if channel is not None and channel != tag_channel:
        raise ValueError('Release tag channel does not match requested channel')
    channel = tag_channel

    expected_channel = channel
    candidates = []
    for release in releases:
        if release.get('draft'):
            continue
        parsed = _version_key(release.get('tag_name', ''), platform)
        if parsed is None:
            continue
        key, candidate_channel = parsed
        if candidate_channel != expected_channel or key >= target_key:
            continue
        if bool(release.get('prerelease')) != (expected_channel is not None):
            continue
        candidates.append((key, release['tag_name']))

    if not candidates and channel is not None:
        stable_version = re.sub(r'-(?:canary|beta)\.\d+$', '', version)
        stable_key, _ = _version_key('v' + stable_version, platform)
        stable = []
        for release in releases:
            if release.get('draft') or release.get('prerelease'):
                continue
            parsed = _version_key(release.get('tag_name', ''), platform)
            if parsed is None:
                continue
            key, candidate_channel = parsed
            if candidate_channel is None and key <= stable_key:
                stable.append((key, release['tag_name']))
        return max(stable)[1] if stable else None
    return max(candidates)[1] if candidates else None
