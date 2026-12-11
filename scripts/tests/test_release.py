import hashlib
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

spec=importlib.util.spec_from_file_location('release',Path(__file__).resolve().parents[1]/'release.py')
release=importlib.util.module_from_spec(spec);spec.loader.exec_module(release)


class ReleaseTests(unittest.TestCase):
    def test_publish_only_missing_linux_and_exact_digest(self):
        version=release.metadata(); calls=[]
        with tempfile.TemporaryDirectory() as temp:
            asset=Path(temp)/f"Zaper-{version['linux']}-universal.tar.gz";asset.write_bytes(b'tested CI bytes')
            def gh(*args):
                calls.append(args)
                if args[0]=='api': return json.dumps([[dict(tag_name='v'+version['windows'],draft=False,prerelease=False),dict(tag_name='v3.8.1-linux.6',draft=False,prerelease=False)]])
                if args[:2]==('release','view'):
                    checksum=asset.parent/f"SHA256-{version['linux']}.txt"
                    return json.dumps(dict(assets=[dict(name=path.name,size=path.stat().st_size,digest='sha256:'+hashlib.sha256(path.read_bytes()).hexdigest()) for path in (asset,checksum)]))
                return ''
            self.assertEqual(release.publish(temp,'owner/repo','commit',gh),['v'+version['linux']])
            self.assertEqual(calls[-1][-1],'--latest=false')
            self.assertTrue(any('--draft' in call for call in calls))
            self.assertFalse(any('v'+version['windows'] in call for call in calls if call[0]=='release'))
            create=next(call for call in calls if call[:2]==('release','create'))
            self.assertEqual(create[create.index('--notes-start-tag')+1],'v3.8.1-linux.6')

    def test_missing_artifact_never_creates_release(self):
        calls=[]
        def gh(*args):calls.append(args);return '[]'
        with tempfile.TemporaryDirectory() as temp,self.assertRaises(ValueError):release.publish(temp,'repo','commit',gh)
        self.assertTrue(all(call[0]=='api' for call in calls))

    def test_wrong_uploaded_digest_keeps_draft(self):
        versions=release.metadata();calls=[]
        with tempfile.TemporaryDirectory() as temp:
            (Path(temp)/f"Zapret2Manager-Setup-{versions['windows']}-x64.exe").write_bytes(b'exe')
            def gh(*args):
                calls.append(args)
                return '[]' if args[0]=='api' else '{"assets": []}' if args[:2]==('release','view') else ''
            with self.assertRaises(ValueError):release.publish(temp,'repo','commit',gh)
            self.assertFalse(any(call[:2]==('release','edit') for call in calls))

    def test_bad_uploaded_checksum_digest_keeps_draft(self):
        versions=release.metadata();calls=[]
        with tempfile.TemporaryDirectory() as temp:
            artifact=Path(temp)/f"Zapret2Manager-Setup-{versions['windows']}-x64.exe"
            artifact.write_bytes(b'tested installer')
            def gh(*args):
                calls.append(args)
                if args[0]=='api':return '[]'
                if args[:2]==('release','view'):
                    checksum=artifact.parent/f"SHA256-{versions['windows']}.txt"
                    return json.dumps(dict(assets=[
                        dict(name=artifact.name,size=artifact.stat().st_size,digest='sha256:'+hashlib.sha256(artifact.read_bytes()).hexdigest()),
                        dict(name=checksum.name,size=checksum.stat().st_size,digest='sha256:'+'0'*64),
                    ]))
                return ''
            with self.assertRaisesRegex(ValueError,'SHA256-'):
                release.publish(temp,'repo','commit',gh)
        self.assertFalse(any(call[:2]==('release','edit') for call in calls))

    def test_both_platforms_stay_draft_until_every_asset_is_verified(self):
        versions=release.metadata();calls=[];files={}
        with tempfile.TemporaryDirectory() as temp:
            for name in (f"Zapret2Manager-Setup-{versions['windows']}-x64.exe",f"Zaper-{versions['linux']}-universal.tar.gz"):
                path=Path(temp)/name;path.write_bytes(name.encode());files[name]=path
            def gh(*args):
                calls.append(args)
                if args[0]=='api':return json.dumps([[]])
                if args[:2]==('release','view'):
                    tag=args[2]
                    if tag=='v'+versions['linux']:
                        raise ValueError('fixture: Linux asset digest mismatch')
                    path=files[next(name for name in files if tag[1:] in name)]
                    checksum=path.parent/f"SHA256-{versions['windows']}.txt"
                    return json.dumps(dict(assets=[dict(name=item.name,size=item.stat().st_size,digest='sha256:'+hashlib.sha256(item.read_bytes()).hexdigest()) for item in (path,checksum)]))
                return ''
            with self.assertRaisesRegex(ValueError,'Linux asset digest mismatch'):
                release.publish(temp,'owner/repo','commit',gh)
        self.assertEqual(len([call for call in calls if call[:2]==('release','create')]),2)
        self.assertFalse(any(call[:2]==('release','edit') for call in calls),
                         'neither platform should be public until both platform assets verify')

    def test_draft_from_another_commit_is_not_overwritten(self):
        versions=release.metadata()
        def gh(*args):return json.dumps([[dict(tag_name='v'+versions['windows'],draft=True,target_commitish='other')]])
        with tempfile.TemporaryDirectory() as temp,self.assertRaises(ValueError):release.publish(temp,'repo','commit',gh)

    def test_installer_version_drift_is_rejected(self):
        import shutil
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);(root/'src').mkdir();(root/'installer').mkdir()
            shutil.copy2(release.ROOT/'src/AssemblyInfo.cs',root/'src')
            (root/'installer/setup.iss').write_text('AppVersion=0.0.0\n')
            with self.assertRaises(ValueError):release.metadata(root)

    def test_retry_own_draft_and_publish_both_platforms(self):
        versions=release.metadata();calls=[]
        with tempfile.TemporaryDirectory() as temp:
            assets={}
            for name in (f"Zapret2Manager-Setup-{versions['windows']}-x64.exe",f"Zaper-{versions['linux']}-universal.tar.gz"):
                path=Path(temp)/name;path.write_bytes(name.encode());assets[name]=path
            def gh(*args):
                calls.append(args)
                if args[0]=='api':return json.dumps([[dict(tag_name='v'+versions['windows'],draft=True,target_commitish='commit'),dict(tag_name='v3.8.1-linux.6',draft=False,prerelease=False,body='Изменения для пользователей:\n- Ранее опубликованная заметка.\nИзвестные проблемы:\nНет.')]])
                if args[:2]==('release','view'):
                    name=next(name for name in assets if args[2][1:] in name)
                    path=assets[name]
                    checksum=path.parent/f"SHA256-{args[2][1:]}.txt"
                    return json.dumps(dict(assets=[dict(name=item.name,size=item.stat().st_size,digest='sha256:'+hashlib.sha256(item.read_bytes()).hexdigest()) for item in (path,checksum)]))
                return ''
            changelog='# История изменений\n\n## Не выпущено\n- Ранее опубликованная заметка.\n- Восстановление runtime теперь сначала готовит файлы.\n'
            original_read_text=Path.read_text
            def read_text(path,*args,**kwargs):
                if path.name=='CHANGELOG.md':return changelog
                return original_read_text(path,*args,**kwargs)
            with patch.object(release,'ROOT',Path(temp)),patch.object(Path,'read_text',read_text):
                self.assertEqual(len(release.publish(temp,'repo','commit',gh,issue_20_open=True)),2)
            edits=[call for call in calls if call[:2]==('release','edit')]
            self.assertEqual([call[-1] for call in edits],['--latest=true','--latest=false'])
            self.assertEqual(len([call for call in calls if call[:2]==('release','create')]),1)
            create=next(call for call in calls if call[:2]==('release','create'))
            self.assertEqual(create[create.index('--notes-start-tag')+1],'v3.8.1-linux.6')
            notes=create[create.index('--notes')+1]
            self.assertIn('Изменения для пользователей:',notes)
            self.assertIn('Восстановление runtime теперь сначала готовит файлы',notes)
            self.assertNotIn('Ранее опубликованная заметка',notes)
            self.assertIn('[issue #20](https://github.com/Morkovkaya/Zaper/issues/20)',notes)
            self.assertIn('Причина и исправление не подтверждены',notes)
