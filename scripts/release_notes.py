"""Build user-facing release notes and choose a same-platform/channel baseline."""
import re


def user_change_notes(changelog):
    """Return current user-facing bullets; fail closed if Unreleased is absent."""
    match = re.search(r'(?ms)^## Не выпущено\s*\n(.*?)(?=^## |\Z)', changelog)
    if not match:
        raise ValueError('В CHANGELOG.md отсутствует раздел «Не выпущено»')
    changes = re.findall(r'(?m)^-\s+(.+?)\s*$', match.group(1))
    if not changes:
        raise ValueError('В CHANGELOG.md раздел «Не выпущено» не содержит изменений')
    return changes


def user_change_section(changelog):
    return 'Изменения для пользователей:\n' + '\n'.join(
        '- ' + change for change in user_change_notes(changelog))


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
