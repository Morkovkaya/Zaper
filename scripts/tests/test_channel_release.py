import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import shutil
import tempfile
import unittest
from contextlib import redirect_stdout
from io import StringIO
from unittest.mock import patch

spec=importlib.util.spec_from_file_location('channel_release',Path(__file__).resolve().parents[1]/'channel_release.py')
channel=importlib.util.module_from_spec(spec);spec.loader.exec_module(channel)


class ChannelReleaseTests(unittest.TestCase):
    def test_publish_retries_upload_when_new_draft_is_temporarily_not_found(self):
        calls=[];uploads={}
        versions=('3.8.33-canary.269','3.8.1-linux.8-canary.269')
        names=(f'Zapret2Manager-Setup-{versions[0]}-x64.exe',f'Zaper-{versions[1]}-universal.tar.gz')
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);files={}
            for name in names:
                path=root/name;path.write_bytes(name.encode());files[name]=path
            previous=[
                dict(tag_name='v3.8.33-canary.268',draft=False,prerelease=True,
                     body='Изменения для пользователей:\n- Уже выпущенная функция.\nИзвестные проблемы:\n- Проверяется.'),
                dict(tag_name='v3.8.1-linux.8-canary.268',draft=False,prerelease=True,
                     body='Изменения для пользователей:\n- Уже выпущенная функция.\nИзвестные проблемы:\n- Проверяется.'),
            ]
            def gh(*args):
                calls.append(args)
                if args[0]=='api':return json.dumps([previous])
                if args[:2]==('release','upload'):
                    tag=args[2];uploads[tag]=uploads.get(tag,0)+1
                    if uploads[tag]==1:raise RuntimeError('release not found')
                    return ''
                if args[:2]==('release','view'):
                    tag=args[2];artifact=files[names[0] if tag.startswith('v3.8.33-') else names[1]]
                    checksum=artifact.parent/f'SHA256-{tag[1:]}.txt'
                    assets=[dict(name=item.name,size=item.stat().st_size,digest='sha256:'+hashlib.sha256(item.read_bytes()).hexdigest()) for item in (artifact,checksum)]
                    return json.dumps(dict(assets=assets))
                return ''
            with patch('pathlib.Path.read_text',return_value='# History\n\n## Не выпущено\n- Уже выпущенная функция.\n- Новая функция.\n'):
                with patch.object(channel.time,'sleep') as sleep:
                    result=channel.publish(root,'owner/repo','commit-sha','canary',269,*versions,gh,issue_20_open=True)
        self.assertEqual(result,['v3.8.33-canary.269','v3.8.1-linux.8-canary.269'])
        self.assertEqual(uploads,{'v3.8.33-canary.269':2,'v3.8.1-linux.8-canary.269':2})
        self.assertEqual(sleep.call_count,2)
        self.assertEqual(len([call for call in calls if call[:2]==('release','edit')]),2)
        creates=[call for call in calls if call[:2]==('release','create')]
        self.assertEqual(len(creates),2)
        for create in creates:
            notes=create[create.index('--notes')+1]
            self.assertIn('[issue #20](https://github.com/Morkovkaya/Zaper/issues/20)',notes)
            self.assertIn('Причина и исправление не подтверждены',notes)
            self.assertIn('Новая функция.',notes)
            self.assertNotIn('Уже выпущенная функция.',notes)

    def test_validate_canary_cli_passes_github_token_to_validator(self):
        output = StringIO()
        with patch.dict(os.environ, {'GH_TOKEN': 'fixture-token'}):
            with patch.object(channel, 'validate_canary', return_value=True) as validate:
                with redirect_stdout(output):
                    channel.main(['validate-canary', '--repo', 'owner/repo', '--tag', 'v3.8.30-canary.123'])
        validate.assert_called_once_with('owner/repo', 'v3.8.30-canary.123', 'fixture-token')
        self.assertEqual(output.getvalue().strip(), 'true')

    def test_beta_source_requires_verified_windows_and_linux_canary_assets_from_same_commit(self):
        commit = 'a' * 40
        windows_tag = 'v3.8.30-canary.123'
        linux_tag = 'v3.8.1-linux.7-canary.123'

        def make_release(tag, artifact, checksum, release_commit=commit):
            digest = 'sha256:' + 'b' * 64
            return {
                'tag_name': tag,
                'draft': False,
                'prerelease': True,
                'body': f'Канал: Canary\nКоммит: {release_commit}\n',
                'assets': [
                    {'name': artifact, 'size': 100, 'digest': digest},
                    {'name': checksum, 'size': 90, 'digest': digest},
                ],
            }

        windows = make_release(
            windows_tag,
            'Zapret2Manager-Setup-3.8.30-canary.123-x64.exe',
            'SHA256-3.8.30-canary.123.txt',
        )
        linux = make_release(
            linux_tag,
            'Zaper-3.8.1-linux.7-canary.123-universal.tar.gz',
            'SHA256-3.8.1-linux.7-canary.123.txt',
        )

        def validate(releases):
            def fetch_json(url, token):
                if f'/releases/tags/{windows_tag}' in url:
                    return windows
                if '/releases?' in url:
                    return releases
                raise AssertionError(url)
            return channel.validate_canary('owner/repo', windows_tag, 'token', fetch_json)

        self.assertTrue(validate([windows, linux]))
        with self.assertRaisesRegex(ValueError, 'both Windows and Linux'):
            validate([windows])
        mismatched_commit = make_release(
            linux_tag,
            'Zaper-3.8.1-linux.7-canary.123-universal.tar.gz',
            'SHA256-3.8.1-linux.7-canary.123.txt',
            'c' * 40,
        )
        with self.assertRaisesRegex(ValueError, 'same source commit'):
            validate([windows, mismatched_commit])

        bad_linux_asset = dict(linux)
        bad_linux_asset['assets'] = [linux['assets'][0], dict(linux['assets'][1], digest=None)]
        with self.assertRaisesRegex(ValueError, 'SHA-256'):
            validate([windows, bad_linux_asset])

    def test_prepare_marks_only_selected_channel_and_keeps_stable_identity(self):
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp)
            for name in ('src/AssemblyInfo.cs','installer/setup.iss','linux/zaper_version.py'):
                target=root/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(channel.Path(__file__).resolve().parents[2]/name,target)
            stable_windows = re.search(r'AssemblyVersion\("(\d+\.\d+\.\d+)\.0"\)',(root/'src/AssemblyInfo.cs').read_text()).group(1)
            stable_linux_text=(channel.Path(__file__).resolve().parents[2]/'linux'/'zaper_version.py').read_text()
            stable_linux_app=re.search(r"^APP_VERSION\s*=\s*'([^']+)'",stable_linux_text,re.M).group(1)
            stable_linux_suffix=re.search(r"^VERSION\s*=\s*APP_VERSION\s*\+\s*'([^']+)'",stable_linux_text,re.M).group(1)
            result=channel.prepare(root,'canary',123)
            expected_linux=stable_linux_app+stable_linux_suffix+'-canary.123'
            self.assertEqual(result,dict(windows_version=stable_windows+'-canary.123',linux_version=expected_linux,linux_bundle='Zaper-'+expected_linux))
            setup=(root/'installer/setup.iss').read_text()
            self.assertIn('AppVersion='+stable_windows+'-canary.123',setup)
            self.assertIn('OutputBaseFilename=Zapret2Manager-Setup-'+stable_windows+'-canary.123-x64',setup)
            self.assertIn('AppId={code:InstallerAppId}',setup)
            self.assertIn("else Result := '{835F617D-7E48-4C26-B268-E5E20F504AB2}'",setup)
            self.assertIn(r'DefaultDirName={commonappdata}\zapret2',setup)
            self.assertIn('AssemblyVersion("'+stable_windows+'.0")',(root/'src/AssemblyInfo.cs').read_text())
            self.assertIn("VERSION = APP_VERSION + '"+stable_linux_suffix+"-canary.123'",(root/'linux/zaper_version.py').read_text())

    def test_publish_requires_both_tested_artifacts_and_publishes_prereleases_only(self):
        calls=[]
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp); names=('Zapret2Manager-Setup-3.8.30-beta.124-x64.exe','Zaper-3.8.1-linux.7-beta.124-universal.tar.gz')
            files={}
            for name in names:
                path=root/name;path.write_bytes(name.encode());files[name]=path
            def gh(*args):
                calls.append(args)
                if args[:2]==('release','view'):
                    tag=args[2]
                    name=names[0] if tag.startswith('v3.8.30-') else names[1]
                    path=files[name]
                    checksum=path.parent/f"SHA256-{tag[1:]}.txt"
                    return json.dumps(dict(assets=[dict(name=item.name,size=item.stat().st_size,digest='sha256:'+hashlib.sha256(item.read_bytes()).hexdigest()) for item in (path,checksum)]))
                return json.dumps([[dict(tag_name='v3.8.29',draft=False,prerelease=False),dict(tag_name='v3.8.1-linux.6',draft=False,prerelease=False)]]) if args[0]=='api' else ''
            changelog='# История изменений\n\n## Не выпущено\n- Восстановление runtime теперь сначала готовит файлы.\n'
            with patch('pathlib.Path.read_text',return_value=changelog):
                result=channel.publish(root,'owner/repo','commit-sha','beta',124,'3.8.30-beta.124','3.8.1-linux.7-beta.124',gh,issue_20_open=True)
            self.assertEqual(result,['v3.8.30-beta.124','v3.8.1-linux.7-beta.124'])
            creates=[call for call in calls if call[:2]==('release','create')]
            edits=[call for call in calls if call[:2]==('release','edit')]
            self.assertEqual(len(creates),2)
            self.assertTrue(all('--prerelease' in call and '--draft' in call for call in creates))
            verification_indexes=[i for i,call in enumerate(calls) if call[:2]==('release','view')]
            edit_indexes=[i for i,call in enumerate(calls) if call[:2]==('release','edit')]
            self.assertEqual(len(verification_indexes),2)
            self.assertEqual(len(edit_indexes),2)
            self.assertLess(max(verification_indexes),min(edit_indexes),'all platform assets must be verified before either release is published')
            self.assertTrue(all('--generate-notes' in call for call in creates))
            self.assertEqual([call[call.index('--notes-start-tag')+1] for call in creates],['v3.8.29','v3.8.1-linux.6'])
            notes=creates[0][creates[0].index('--notes')+1]
            self.assertRegex(notes,r'Дата публикации \(UTC\): \d{4}-\d{2}-\d{2}T')
            self.assertNotIn('Дата сборки',notes)
            self.assertIn('Известные проблемы:',notes)
            self.assertIn('после 13–15 часов работы TCP-соединения перестают устанавливаться',notes)
            self.assertIn('Установщик: '+names[0],notes)
            self.assertIn('Контрольная сумма: SHA256-3.8.30-beta.124.txt',notes)
            self.assertIn('Изменения для пользователей:',notes)
            self.assertIn('Восстановление runtime теперь сначала готовит файлы',notes)
            self.assertNotIn('список коммитов не сформирован',notes)
            self.assertEqual([call[-1] for call in edits],['--latest=false','--latest=false'])
            for name in names: self.assertTrue((root/('SHA256-'+name.split('Setup-')[-1].split('-x64')[0]+'.txt') if 'Setup-' in name else root/('SHA256-'+name.split('Zaper-')[1].split('-universal')[0]+'.txt')).exists())

    def test_missing_preview_artifact_never_creates_a_release(self):
        calls=[]
        with tempfile.TemporaryDirectory() as temp:
            def gh(*args):calls.append(args);return '[]'
            with self.assertRaises(ValueError):channel.publish(temp,'owner/repo','commit','canary',1,'3.8.30-canary.1','3.8.1-linux.7-canary.1',gh)
        self.assertFalse(any(call[:2]==('release','create') for call in calls))

    def test_preview_requires_uploaded_checksum_asset_digest_before_publishing(self):
        calls=[];versions=('3.8.30-beta.124','3.8.1-linux.7-beta.124')
        names=(f'Zapret2Manager-Setup-{versions[0]}-x64.exe',f'Zaper-{versions[1]}-universal.tar.gz')
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);files={}
            for name in names:
                path=root/name;path.write_bytes(name.encode());files[name]=path
            def gh(*args):
                calls.append(args)
                if args[0]=='api':return json.dumps([[dict(tag_name='v3.8.29',draft=False,prerelease=False),dict(tag_name='v3.8.1-linux.6',draft=False,prerelease=False)]])
                if args[:2]==('release','view'):
                    version=args[2][1:]
                    artifact=files[next(name for name in files if version in name)]
                    checksum=artifact.parent/f'SHA256-{version}.txt'
                    checksum_digest='sha256:'+'0'*64 if version==versions[1] else 'sha256:'+hashlib.sha256(checksum.read_bytes()).hexdigest()
                    return json.dumps(dict(assets=[
                        dict(name=artifact.name,size=artifact.stat().st_size,digest='sha256:'+hashlib.sha256(artifact.read_bytes()).hexdigest()),
                        dict(name=checksum.name,size=checksum.stat().st_size,digest=checksum_digest),
                    ]))
                return ''
            with self.assertRaisesRegex(ValueError,'SHA256-'):
                channel.publish(root,'owner/repo','commit-sha','beta',124,*versions,gh)
        self.assertFalse(any(call[:2]==('release','edit') for call in calls),
                         'preview releases remain drafts unless binary and checksum assets verify')

    def test_preview_platforms_remain_drafts_until_both_assets_are_verified(self):
        calls=[]
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);names=('Zapret2Manager-Setup-3.8.30-canary.1-x64.exe','Zaper-3.8.1-linux.7-canary.1-universal.tar.gz')
            files={}
            for name in names:
                path=root/name;path.write_bytes(name.encode());files[name]=path
            def gh(*args):
                calls.append(args)
                if args[:2]==('release','view') and args[2].startswith('v3.8.1-linux.'):
                    raise RuntimeError('fixture: Linux upload could not be verified')
                if args[:2]==('release','view'):
                    path=files[names[0]]
                    checksum=path.parent/'SHA256-3.8.30-canary.1.txt'
                    return json.dumps(dict(assets=[dict(name=item.name,size=item.stat().st_size,digest='sha256:'+hashlib.sha256(item.read_bytes()).hexdigest()) for item in (path,checksum)]))
                return '[]' if args[0]=='api' else ''
            with self.assertRaisesRegex(RuntimeError,'Linux upload could not be verified'):
                channel.publish(root,'owner/repo','commit-sha','canary',1,'3.8.30-canary.1','3.8.1-linux.7-canary.1',gh)
        self.assertFalse(any(call[:2]==('release','edit') for call in calls))
        creates=[call for call in calls if call[:2]==('release','create')]
        self.assertTrue(creates)
        self.assertTrue(all('--generate-notes' not in call and '--notes-start-tag' not in call for call in creates),
                        'first preview release must not generate a misleading cross-platform changelog')

    def test_retry_finishes_second_platform_after_publish_step_interruption(self):
        calls=[];fail_linux_edit=True;state={
            'v3.8.29':dict(tag_name='v3.8.29',draft=False,prerelease=False),
            'v3.8.1-linux.6':dict(tag_name='v3.8.1-linux.6',draft=False,prerelease=False),
        }
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);names=('Zapret2Manager-Setup-3.8.30-canary.2-x64.exe','Zaper-3.8.1-linux.7-canary.2-universal.tar.gz')
            files={}
            for name in names:
                path=root/name;path.write_bytes(name.encode());files[name]=path
            def gh(*args):
                nonlocal fail_linux_edit
                calls.append(args)
                if args[0]=='api':return json.dumps([list(state.values())])
                if args[:2]==('release','create'):
                    state[args[2]]=dict(tag_name=args[2],draft=True,target_commitish='commit-sha')
                    return ''
                if args[:2]==('release','upload'):return ''
                if args[:2]==('release','view'):
                    path=files[names[0] if args[2].startswith('v3.8.30-') else names[1]]
                    checksum=path.parent/f"SHA256-{args[2][1:]}.txt"
                    return json.dumps(dict(assets=[dict(name=item.name,size=item.stat().st_size,digest='sha256:'+hashlib.sha256(item.read_bytes()).hexdigest()) for item in (path,checksum)]))
                if args[:2]==('release','edit'):
                    if args[2].startswith('v3.8.1-linux.') and fail_linux_edit:
                        fail_linux_edit=False
                        raise RuntimeError('fixture: GitHub publish endpoint interrupted')
                    state[args[2]]['draft']=False
                    return ''
                raise AssertionError(args)
            with self.assertRaisesRegex(RuntimeError,'publish endpoint interrupted'):
                channel.publish(root,'owner/repo','commit-sha','canary',2,'3.8.30-canary.2','3.8.1-linux.7-canary.2',gh)
            self.assertFalse(state['v3.8.30-canary.2']['draft'])
            self.assertTrue(state['v3.8.1-linux.7-canary.2']['draft'])
            channel.publish(root,'owner/repo','commit-sha','canary',2,'3.8.30-canary.2','3.8.1-linux.7-canary.2',gh)
        self.assertFalse(state['v3.8.30-canary.2']['draft'])
        self.assertFalse(state['v3.8.1-linux.7-canary.2']['draft'])


if __name__=='__main__': unittest.main()
