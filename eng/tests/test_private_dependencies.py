"""Synthetic NuGet cache/asset graphs exercise guards; they are not native qualification proof."""
import copy
import hashlib
import importlib.util
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest import mock
import xml.etree.ElementTree as ET

ENG = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ENG))
import private_dependencies as dependencies

spec = importlib.util.spec_from_file_location('source_verify', ENG / 'verify.py')
verify = importlib.util.module_from_spec(spec)
spec.loader.exec_module(verify)


class PrivateDependencyTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        (self.root / 'eng').mkdir()
        for name in ('NuGet.Config', 'NuGet.Stable.Config', 'Directory.Build.props'):
            shutil.copyfile(ENG.parent / name, self.root / name)
        self.document = json.loads((ENG / 'zoorce-source.json').read_text())
        self.version = self.document['privateVersion']
        self.cache = self.root / 'cache'
        for package in self.document['manifest']['packages']:
            payload = b'SYNTHETIC TEST ARCHIVE:' + package['id'].encode()
            package['sha256'] = hashlib.sha256(payload).hexdigest()
            path = self.archive(package['id'])
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(payload)
        self.persist_cohort()
        self.projects = [dependencies.SHELL_PROJECT, 'src/Contracts/Contracts.csproj']
        self.inventory = {'packages': [{'project': p} for p in self.projects], 'excludedProjects': []}
        self.persist_inventory()
        required = dependencies.closure(dependencies.cohort(self.document))
        for relative in self.projects:
            project = self.root / relative
            project.parent.mkdir(parents=True, exist_ok=True)
            project.write_text('<Project />')
            names = required if relative == dependencies.SHELL_PROJECT else set()
            assets = {
                'project': {'restore': {'projectPath': str(project), 'originalTargetFrameworks': ['net9.0', 'net10.0']}},
                'packageFolders': {str(self.cache): {}},
                'libraries': {name + '/' + self.version: {'type': 'package', 'path': name.lower() + '/' + self.version}
                              for name in names},
                'targets': {framework: {name + '/' + self.version: {'type': 'package'} for name in names}
                            for framework in ('net9.0', 'net10.0')}}
            self.persist_assets(relative, assets)

    def archive(self, identity):
        return self.cache / identity.lower() / self.version / (identity.lower() + '.' + self.version + '.nupkg')

    def persist_cohort(self):
        self.document['candidateDigest'] = dependencies.digest(self.document['manifest'])
        self.document['privateConsumption']['candidateDigest'] = self.document['candidateDigest']
        self.document['privateConsumption']['packages'] = copy.deepcopy(self.document['manifest']['packages'])
        (self.root / 'eng/zoorce-source.json').write_text(json.dumps(self.document))

    def persist_inventory(self):
        (self.root / 'eng/package-inventory.json').write_text(json.dumps(self.inventory))

    def assets_path(self, relative=dependencies.SHELL_PROJECT):
        return (self.root / relative).parent / 'obj/project.assets.json'

    def persist_assets(self, relative, document):
        path = self.assets_path(relative)
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(document))

    def change_assets(self, mutation):
        path = self.assets_path()
        document = json.loads(path.read_text())
        mutation(document)
        path.write_text(json.dumps(document))

    def test_actual_record_is_bound_to_retained_manifest_and_private_proof(self):
        actual = dependencies.load(ENG.parent)
        self.assertEqual(13, len(dependencies.cohort(actual)))
        self.assertEqual(12, len(dependencies.closure(dependencies.cohort(actual))))

    def test_both_shell_frameworks_use_exact_archives_and_optional_signalr_is_not_invented(self):
        result = dependencies.verify_restore(self.root)
        self.assertEqual(['net10.0', 'net9.0'], result['shellFrameworks'])
        self.assertEqual(2, result['projects'])
        self.assertEqual(13, result['manifestPackageCount'])
        self.assertEqual(12, len(result['restoredPackages']))
        self.assertNotIn('Zoorce.Web.UI.Realtime.SignalR', result['restoredPackages'])

    def test_corrupted_actual_archive_is_rejected(self):
        self.archive('Zoorce.Web.UI.Layout').write_bytes(b'changed cached package')
        with self.assertRaisesRegex(ValueError, 'archive'):
            dependencies.verify_restore(self.root)

    def test_another_target_version_cannot_hide_behind_the_correct_cache(self):
        def change(document):
            target = document['targets']['net9.0']
            target['Zoorce.Web.UI/0.0.0-build.1.1'] = target.pop('Zoorce.Web.UI/' + self.version)
        self.change_assets(change)
        with self.assertRaisesRegex(ValueError, 'Framework target'):
            dependencies.verify_restore(self.root)

    def test_missing_shell_framework_and_missing_dependency_are_rejected(self):
        original = self.assets_path().read_text()
        for mutation in (lambda d: d['targets'].pop('net9.0'),
                         lambda d: d['targets']['net9.0'].pop('Zoorce.Web.UI.Layout/' + self.version)):
            self.assets_path().write_text(original)
            self.change_assets(mutation)
            with self.assertRaises(ValueError):
                dependencies.verify_restore(self.root)

    def test_duplicate_or_missing_source_project_scope_is_rejected(self):
        self.inventory['packages'].append(copy.deepcopy(self.inventory['packages'][0]))
        self.persist_inventory()
        with self.assertRaisesRegex(ValueError, 'scope'):
            dependencies.verify_restore(self.root)
        self.inventory['packages'] = self.inventory['packages'][1:2]
        self.persist_inventory()
        with self.assertRaisesRegex(ValueError, 'scope'):
            dependencies.verify_restore(self.root)

    def test_actual_restored_project_identity_must_match_source(self):
        self.change_assets(lambda d: d['project']['restore'].update(projectPath=str(self.root / 'other.csproj')))
        with self.assertRaisesRegex(ValueError, 'identity'):
            dependencies.verify_restore(self.root)

    def test_unknown_private_package_is_not_accepted(self):
        self.change_assets(lambda d: d['libraries'].update({'Zoorce.Unknown/' + self.version: {'type': 'package'}}))
        with self.assertRaisesRegex(ValueError, 'cohort'):
            dependencies.verify_restore(self.root)

    def test_recomputed_manifest_digest_does_not_allow_reduced_cohort(self):
        self.document['manifest']['packages'].pop()
        self.persist_cohort()
        with self.assertRaisesRegex(ValueError, 'thirteen'):
            dependencies.load(self.root)

    def test_missing_supported_assets_and_mixed_private_dependencies_are_rejected(self):
        original = copy.deepcopy(self.document)
        self.document['manifest']['packages'][0]['frameworks'] = ['net10.0']
        self.persist_cohort()
        with self.assertRaisesRegex(ValueError, 'frameworks'):
            dependencies.load(self.root)
        self.document = original
        self.document['manifest']['packages'][0]['dependencies'][0]['version'] = '1.0.0'
        self.persist_cohort()
        with self.assertRaisesRegex(ValueError, 'escapes'):
            dependencies.load(self.root)

    def test_stale_consumer_receipt_and_incomplete_consumer_flags_are_rejected(self):
        original = copy.deepcopy(self.document)
        for changes in ({'sourceSha': 'f' * 40}, {'lockedRestore': False}, {'authorizedRead': 'true'}):
            self.document = copy.deepcopy(original)
            self.document['privateConsumption'].update(changes)
            self.persist_cohort()
            with self.assertRaisesRegex(ValueError, 'consumption'):
                dependencies.load(self.root)

    def test_public_source_cannot_substitute_private_package_ids(self):
        path = self.root / 'NuGet.Config'
        config = ET.parse(path)
        public = config.find("./packageSourceMapping/packageSource[@key='nuget.org']")
        ET.SubElement(public, 'package', pattern='Zoorce.Web.UI')
        config.write(path)
        with self.assertRaisesRegex(ValueError, 'exclusively'):
            dependencies.load(self.root)

    def test_consumer_package_scope_and_hashes_cannot_differ_from_candidate(self):
        path = self.root / 'eng/zoorce-source.json'
        original = path.read_text()
        for missing in (True, False):
            document = json.loads(original)
            if missing:
                document['privateConsumption']['packages'].pop()
            else:
                document['privateConsumption']['packages'][0]['sha256'] = 'f' * 64
            path.write_text(json.dumps(document))
            with self.assertRaisesRegex(ValueError, 'scope/hashes'):
                dependencies.load(self.root)

    def test_bare_minimum_version_cannot_replace_exact_private_pin(self):
        path = self.root / 'Directory.Build.props'
        path.write_text(path.read_text().replace('[' + self.version + ']', self.version))
        with self.assertRaisesRegex(ValueError, 'exact'):
            dependencies.load(self.root)

    def test_failed_verification_removes_stale_private_receipt(self):
        output = self.root / 'artifacts/security/zoorce-dependencies.json'
        output.parent.mkdir(parents=True)
        output.write_text('{"stale":true}')
        self.archive('Zoorce.Web.UI.Layout').write_bytes(b'invalid archive')
        with self.assertRaises(ValueError):
            dependencies.retain_restore(self.root)
        self.assertFalse(output.exists())

    def test_main_pr_manual_and_reusable_contexts_select_identical_private_inputs(self):
        with mock.patch.object(verify, 'ROOT', self.root):
            results = [verify.dependency_settings({'GITHUB_EVENT_NAME': event})
                       for event in ('push', 'pull_request', 'workflow_dispatch', 'workflow_call')]
        self.assertTrue(all(value == results[0] for value in results))
        self.assertEqual(('[' + self.version + ']', self.root / 'NuGet.Config', True), results[0])

    def test_existing_stable_override_contract_is_preserved_without_private_proof(self):
        staged = self.root / 'accepted-dependencies.config'
        shutil.copyfile(self.root / 'NuGet.Stable.Config', staged)
        environment = {'PUBLIC_VERSION': '1.0.0', 'ZoorceWebUiVersion': '2.0.0', 'RestoreConfigFile': str(staged)}
        with mock.patch.object(verify, 'ROOT', self.root):
            self.assertEqual(('2.0.0', staged, False), verify.dependency_settings(environment))
            environment.pop('PUBLIC_VERSION')
            with self.assertRaises(ValueError):
                verify.dependency_settings(environment)

    def test_failed_locked_restore_cannot_retain_a_private_success_record(self):
        output = self.root / 'artifacts/security/zoorce-dependencies.json'
        output.parent.mkdir(parents=True)
        output.write_text('{"stale":true}')
        with mock.patch.object(verify, 'ROOT', self.root), mock.patch.dict('os.environ', {}, clear=True), \
                mock.patch.object(sys, 'argv', ['verify.py', 'restore']), \
                mock.patch.object(verify.private_source_inputs, 'prepare', return_value=self.root / 'NuGet.Config'), \
                mock.patch.object(verify, 'run', side_effect=[None, None, subprocess.CalledProcessError(1, 'dotnet')]):
            with self.assertRaises(subprocess.CalledProcessError):
                verify.main()
        self.assertFalse(output.exists())


if __name__ == '__main__':
    unittest.main()
