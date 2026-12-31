"""Synthetic graphs/caches test guards; these fixtures are not hosted-access receipts."""
import base64
import copy
import hashlib
import json
from pathlib import Path
import shutil
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ET

ENG = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ENG))
import private_dependencies as dependencies
import private_source_inputs as inputs


class PrivateSourceInputTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        (self.root / 'eng').mkdir()
        self.output = self.root / 'artifacts/security'
        self.output.mkdir(parents=True)
        self.graph_path = self.output / 'dependency-input-graph.json'
        self.config = self.root / 'NuGet.Config'
        shutil.copyfile(ENG.parent / 'NuGet.Config', self.config)
        self.docs, self.payloads = {}, {}
        self.cache = self.root / 'cache'
        for profile in dependencies.ADDITIONAL_COHORTS:
            doc = json.loads((ENG / (profile + '-source.json')).read_text())
            for package in doc['manifest']['packages']:
                raw = b'SYNTHETIC GUARD FIXTURE: ' + package['id'].encode()
                package['sha256'] = hashlib.sha256(raw).hexdigest()
                self.payloads[package['id']] = raw
                archive = self.cache / package['id'].lower() / package['version'] / (
                    package['id'].lower() + '.' + package['version'] + '.nupkg')
                archive.parent.mkdir(parents=True)
                archive.write_bytes(raw)
            doc['candidateDigest'] = dependencies.digest(doc['manifest'])
            doc['privateConsumption']['candidateDigest'] = doc['candidateDigest']
            doc['privateConsumption']['packages'] = copy.deepcopy(doc['manifest']['packages'])
            (self.root / 'eng' / (profile + '-source.json')).write_text(json.dumps(doc))
            self.docs[profile] = doc
        self.paths = ['src/A/A.csproj', 'src/B/B.csproj']
        inventory = {'packages': [{'project': path} for path in self.paths], 'excludedProjects': []}
        (self.root / 'eng/package-inventory.json').write_text(json.dumps(inventory))
        self.graph = {'projects': {}}
        for index, relative in enumerate(self.paths):
            path = self.root / relative
            path.parent.mkdir(parents=True)
            path.write_text('<Project />')
            direct = {}
            if index == 0:
                for profile, identities in [('wolfauth', ['WolfAuth.AspNetCore', 'WolfAuth.Microsoft.EntraId']),
                                             ('buttermorph', ['ButterMorph.Web.Razor', 'ButterMorph.Language.CSharp'])]:
                    for identity in identities:
                        direct[identity] = {'target': 'Package', 'version': '[' + self.docs[profile]['privateVersion'] + ']'}
            self.graph['projects'][str(path)] = {
                'restore': {'projectPath': str(path), 'originalTargetFrameworks': ['net9.0', 'net10.0']},
                'frameworks': {tfm: {'dependencies': copy.deepcopy(direct)} for tfm in ['net9.0', 'net10.0']}}

    def save_graph(self):
        self.graph_path.write_text(json.dumps(self.graph))

    def prepare(self, private=True):
        self.save_graph()
        return inputs.prepare(self.root, self.graph_path, self.config, private)

    def assets(self, relative=None):
        return (self.root / (relative or self.paths[0])).parent / 'obj/project.assets.json'

    def materialize_restore(self):
        packages = {p['id']: p for doc in self.docs.values() for p in doc['manifest']['packages']}
        sources = {node.get('value'): {} for node in ET.parse(self.config).findall('./packageSources/add')}
        for relative in self.paths:
            project = self.root / relative
            libraries, target, locked = {}, {}, {}
            for identity, package in packages.items():
                version = package['version']
                content = base64.b64encode(hashlib.sha512(self.payloads[identity]).digest()).decode()
                libraries[identity + '/' + version] = {
                    'type': 'package', 'path': identity.lower() + '/' + version, 'sha512': content}
                target[identity + '/' + version] = {'type': 'package'}
                locked[identity] = {'type': 'Transitive', 'resolved': version, 'contentHash': content}
            assets = {'project': {'restore': {'projectPath': str(project),
                                             'originalTargetFrameworks': ['net9.0', 'net10.0'], 'sources': sources}},
                      'libraries': libraries, 'targets': {f: copy.deepcopy(target) for f in ['net9.0', 'net10.0']},
                      'packageFolders': {str(self.cache): {}}}
            path = self.assets(relative)
            path.parent.mkdir(parents=True)
            path.write_text(json.dumps(assets))
            (project.parent / 'packages.lock.json').write_text(json.dumps({
                'dependencies': {f: copy.deepcopy(locked) for f in ['net9.0', 'net10.0']}}))

    def mutate_assets(self, mutate):
        path = self.assets()
        value = json.loads(path.read_text())
        mutate(value)
        path.write_text(json.dumps(value))

    def test_registered_original_metadata_keeps_both_complete_private_cohorts(self):
        actual = inputs.documents(ENG.parent)
        self.assertEqual({'wolfauth', 'buttermorph'}, set(actual))
        self.assertEqual(4, len(dependencies.cohort(actual['wolfauth'], 'wolfauth')))
        self.assertEqual(9, len(dependencies.cohort(actual['buttermorph'], 'buttermorph')))

    def test_declared_private_families_map_exclusively_without_changing_source_or_versions(self):
        original_config = self.config.read_bytes()
        selected = self.prepare()
        mapping = ET.parse(selected)
        rules = {node.get('key'): {p.get('pattern') for p in node.findall('package')}
                 for node in mapping.findall('./packageSourceMapping/packageSource')}
        self.assertEqual({'*'}, rules['nuget.org'])
        self.assertEqual(dependencies.PACKAGE_IDS | dependencies.ADDITIONAL_COHORTS['wolfauth'] |
                         dependencies.ADDITIONAL_COHORTS['buttermorph'], rules['elysium'])
        self.assertIsNone(mapping.find('packageSourceCredentials'))
        self.assertEqual(original_config, self.config.read_bytes())
        self.assertEqual(self.graph, json.loads(self.graph_path.read_text()))
        self.assertTrue(all((self.root / path).read_text() == '<Project />' for path in self.paths))

    def test_existing_public_provider_versions_do_not_become_private(self):
        for project in self.graph['projects'].values():
            for frame in project['frameworks'].values():
                for identity, row in frame['dependencies'].items():
                    row['version'] = '[1.0.0, )' if identity.startswith('WolfAuth') else '[2.1.6, )'
        self.assertEqual(self.config, self.prepare())
        plan = json.loads((self.output / 'additional-private-inputs.json').read_text())
        self.assertEqual({}, plan['cohorts'])

    def test_real_resolution_must_match_all_thirteen_actual_archives_and_lock_hashes(self):
        self.prepare()
        self.materialize_restore()
        result = inputs.retain_restore(self.root)
        self.assertEqual(2, result['projects'])
        self.assertEqual(4, result['frameworks'])
        self.assertEqual(13, len(result['restoredPackages']))
        self.assertEqual(52, result['privateLockBindings'])

    def test_existing_bare_minimum_selects_private_feed_but_cannot_substitute_a_public_version(self):
        for frame in self.graph['projects'][str(self.root / self.paths[0])]['frameworks'].values():
            frame['dependencies']['WolfAuth.AspNetCore']['version'] = '[' + self.docs['wolfauth']['privateVersion'] + ', )'
        self.prepare()
        self.materialize_restore()
        inputs.retain_restore(self.root)
        version = self.docs['wolfauth']['privateVersion']
        def change(assets):
            target = assets['targets']['net9.0']
            target['WolfAuth.AspNetCore/1.0.0'] = target.pop('WolfAuth.AspNetCore/' + version)
        self.mutate_assets(change)
        with self.assertRaisesRegex(ValueError, 'framework target'):
            inputs.retain_restore(self.root)

    def test_unknown_private_version_cannot_fall_back_to_public(self):
        frame = next(iter(self.graph['projects'].values()))['frameworks']['net9.0']
        frame['dependencies']['WolfAuth.AspNetCore']['version'] = '[0.0.0-build.999.1]'
        with self.assertRaisesRegex(ValueError, 'approved source cohort'):
            self.prepare()
        self.assertFalse((self.output / 'additional-private-inputs.json').exists())

    def test_stable_verification_cannot_add_a_private_provider(self):
        with self.assertRaisesRegex(ValueError, 'Stable verification'):
            self.prepare(private=False)

    def test_public_and_private_provider_graphs_cannot_be_silently_combined(self):
        frame = next(iter(self.graph['projects'].values()))['frameworks']['net9.0']
        frame['dependencies']['WolfAuth'] = {'target': 'Package', 'version': '[1.0.0]'}
        with self.assertRaisesRegex(ValueError, 'mix public and private'):
            self.prepare()

    def test_missing_project_or_framework_scope_is_rejected(self):
        original = copy.deepcopy(self.graph)
        self.graph['projects'].pop(str(self.root / self.paths[1]))
        with self.assertRaisesRegex(ValueError, 'complete source project scope'):
            self.prepare()
        self.graph = original
        next(iter(self.graph['projects'].values()))['frameworks'].pop('net9.0')
        with self.assertRaisesRegex(ValueError, 'framework identity'):
            self.prepare()

    def test_changed_source_or_configuration_cannot_reuse_an_old_plan(self):
        self.prepare()
        self.materialize_restore()
        path = self.root / self.paths[0]
        path.write_text('<Project><!--changed--></Project>')
        with self.assertRaisesRegex(ValueError, 'stale'):
            inputs.retain_restore(self.root)
        path.write_text('<Project />')
        config = self.output / 'verification.NuGet.Config'
        config.write_text(config.read_text() + '\n<!--changed-->')
        with self.assertRaisesRegex(ValueError, 'stale'):
            inputs.retain_restore(self.root)

    def test_corrupt_archive_and_lock_content_are_rejected_before_build(self):
        self.prepare()
        self.materialize_restore()
        version = self.docs['wolfauth']['privateVersion']
        archive = self.cache / 'wolfauth' / version / ('wolfauth.' + version + '.nupkg')
        original = archive.read_bytes()
        archive.write_bytes(b'corrupt')
        with self.assertRaisesRegex(ValueError, 'SHA256/SHA512'):
            inputs.retain_restore(self.root)
        archive.write_bytes(original)
        path = (self.root / self.paths[0]).parent / 'packages.lock.json'
        lock = json.loads(path.read_text())
        lock['dependencies']['net9.0']['WolfAuth']['contentHash'] = 'incorrect'
        path.write_text(json.dumps(lock))
        with self.assertRaisesRegex(ValueError, 'lock graph'):
            inputs.retain_restore(self.root)
        self.assertFalse((self.output / 'additional-private-dependencies.json').exists())

    def test_missing_declared_private_closure_is_not_hidden_by_cached_archives(self):
        self.prepare()
        self.materialize_restore()
        version = self.docs['wolfauth']['privateVersion']
        self.mutate_assets(lambda a: a['targets']['net9.0'].pop('WolfAuth.Microsoft.EntraId/' + version))
        with self.assertRaisesRegex(ValueError, 'closure'):
            inputs.retain_restore(self.root)

    def test_actual_sources_and_frameworks_must_match_the_prepared_input(self):
        self.prepare()
        self.materialize_restore()
        self.mutate_assets(lambda a: a['project']['restore']['sources'].pop('https://nuget.pkg.github.com/mape1402/index.json'))
        with self.assertRaisesRegex(ValueError, 'Restored project/framework scope'):
            inputs.retain_restore(self.root)

    def test_rid_variant_cannot_hide_a_public_provider_substitution(self):
        self.prepare()
        self.materialize_restore()
        self.mutate_assets(lambda a: a['targets'].update({
            'net9.0/linux-x64': {'WolfAuth.AspNetCore/1.0.0': {'type': 'package'}}}))
        with self.assertRaisesRegex(ValueError, 'framework target'):
            inputs.retain_restore(self.root)

    def test_clear_removes_all_stale_input_success_records(self):
        self.prepare()
        self.materialize_restore()
        inputs.retain_restore(self.root)
        inputs.clear(self.root)
        self.assertFalse((self.output / 'additional-private-inputs.json').exists())
        self.assertFalse((self.output / 'additional-private-dependencies.json').exists())
        self.assertFalse(self.graph_path.exists())


if __name__ == '__main__':
    unittest.main()
