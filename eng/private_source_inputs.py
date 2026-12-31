"""Route already-declared private provider inputs without changing package versions."""
import base64
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

from private_dependencies import ADDITIONAL_COHORTS, closure, cohort


def documents(root):
    result = {}
    for profile in ADDITIONAL_COHORTS:
        document = json.loads((root / 'eng' / (profile + '-source.json')).read_text())
        cohort(document, profile)
        result[profile] = document
    return result


def clear(root):
    """Never retain an earlier successful input receipt after a failed restore."""
    for name in ('additional-private-dependencies.json', 'additional-private-inputs.json',
                 'dependency-input-graph.json', 'verification.NuGet.Config'):
        (root / 'artifacts/security' / name).unlink(missing_ok=True)


def _family(identity):
    for profile, identities in ADDITIONAL_COHORTS.items():
        if identity.casefold().startswith(profile):
            canonical = next((name for name in identities if name.casefold() == identity.casefold()), None)
            return profile, canonical
    return None, None


def _selection(root, graph_path, available, private):
    raw = graph_path.read_bytes()
    graph = json.loads(raw)
    inventory = json.loads((root / 'eng/package-inventory.json').read_text())
    paths = [row['project'] for row in inventory['packages']] + inventory['excludedProjects']
    if not paths or len(paths) != len(set(paths)):
        raise ValueError('A complete unique source project inventory is required.')
    expected = {(root / name).resolve(): name for name in paths}
    if any(not path.is_relative_to(root) or not path.is_file() for path in expected):
        raise ValueError('Input projects must belong to this source checkout.')
    if len(expected) != len(paths):
        raise ValueError('Aliased input projects cannot replace source scope.')
    actual = {Path(path).resolve(): row for path, row in graph['projects'].items()}
    if len(actual) != len(graph['projects']) or set(actual) != set(expected):
        raise ValueError('Evaluated dependency graph must cover the complete source project scope.')
    selected, public, projects = set(), set(), {}
    for path, project in actual.items():
        restored = project['restore']
        frameworks = restored['originalTargetFrameworks']
        if (Path(restored['projectPath']).resolve() != path or not frameworks
                or len(frameworks) != len(set(frameworks))
                or set(frameworks) != set(project['frameworks'])):
            raise ValueError('Evaluated project/framework identity differs from its actual source graph.')
        direct = {}
        for framework, row in project['frameworks'].items():
            private_ids = []
            for identity, dependency in row.get('dependencies', {}).items():
                profile, canonical = _family(identity)
                if profile is None:
                    continue
                value = dependency['version'].replace(' ', '')
                if '0.0.0-build.' not in value:
                    public.add(profile)
                    continue
                version = available[profile]['privateVersion']
                # Keep source declarations unchanged, including an existing bare
                # minimum normalized by NuGet. Actual resolution must be exact.
                allowed = {version, '[' + version + ']', '[' + version + ',)',
                           '[' + version + ',' + version + ']'}
                if canonical is None or value not in allowed:
                    raise ValueError('Private provider reference is outside its approved source cohort: ' + identity)
                if not private:
                    raise ValueError('Stable verification cannot consume a private provider dependency.')
                selected.add(profile)
                private_ids.append(canonical)
            direct[framework] = sorted(private_ids)
        projects[expected[path]] = {'frameworks': sorted(frameworks), 'direct': direct,
                                    'sourceSha256': hashlib.sha256(path.read_bytes()).hexdigest()}
    if selected & public:
        raise ValueError('One source scope cannot mix public and private versions of a selected provider family.')
    shared = [root / 'eng/package-inventory.json', *root.glob('Directory.*.props'),
              *root.glob('Directory.*.targets'), *root.glob('*.slnx'), *root.glob('global.json')]
    return {'schemaVersion': 1, 'graphSha256': hashlib.sha256(raw).hexdigest(),
            'sharedInputs': {p.relative_to(root).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest()
                             for p in sorted(shared)},
            'projects': projects, 'cohorts': {
                profile: {'candidateDigest': available[profile]['candidateDigest'],
                          'privateVersion': available[profile]['privateVersion'],
                          'sourceCommit': available[profile]['sourceCommit'],
                          'publisherRunId': available[profile]['publisherRunId']}
                for profile in sorted(selected)}}


def prepare(root, graph_path, config_path, private=True):
    """Create a credential-free mapping only for actual evaluated private inputs."""
    root = Path(root).resolve()
    available = documents(root)
    plan = _selection(root, graph_path, available, private)
    output = root / 'artifacts/security'
    output.mkdir(parents=True, exist_ok=True)
    selected = set(plan['cohorts'])
    if selected:
        config = ET.parse(config_path)
        if config.find('packageSourceCredentials') is not None:
            raise ValueError('Provider source configuration cannot contain credentials.')
        mapping = config.find("./packageSourceMapping/packageSource[@key='elysium']")
        if mapping is None:
            raise ValueError('The existing private package source mapping is required.')
        for profile in sorted(selected):
            for identity in sorted(ADDITIONAL_COHORTS[profile]):
                ET.SubElement(mapping, 'package', pattern=identity)
        config_path = output / 'verification.NuGet.Config'
        ET.indent(config)
        config.write(config_path, encoding='utf-8', xml_declaration=True)
    plan['configuration'] = {'path': str(Path(config_path).resolve()),
                             'sha256': hashlib.sha256(Path(config_path).read_bytes()).hexdigest()}
    (output / 'additional-private-inputs.json').write_text(json.dumps(plan, indent=2) + '\n')
    return config_path


def _framework_target(targets, framework):
    alias = '.NETCoreApp,Version=v' + framework.removeprefix('net')
    target = targets.get(framework, targets.get(alias))
    if target is None:
        raise ValueError('The restored provider framework graph is missing.')
    return target


def _provider_targets(targets, selected, available, private_libraries):
    """Check every target, including RID variants outside the base framework node."""
    result = {}
    for target_name, target in targets.items():
        rows = []
        for identity, library in target.items():
            name, version = identity.rsplit('/', 1)
            profile, canonical = _family(name)
            if profile is None or profile not in selected:
                if profile and version.startswith('0.0.0-build.'):
                    raise ValueError('An undeclared private provider entered a framework graph.')
                continue
            if (canonical not in private_libraries or version != available[profile]['privateVersion']
                    or library['type'] != 'package'):
                raise ValueError('Provider framework target differs from its exact restored archive.')
            rows.append((name, canonical, version))
        result[target_name] = rows
    return result


def retain_restore(root, private=True):
    """Bind actual provider archives, targets and locked content before any build."""
    root = Path(root).resolve()
    output = root / 'artifacts/security'
    receipt_path = output / 'additional-private-dependencies.json'
    receipt_path.unlink(missing_ok=True)
    available = documents(root)
    plan = json.loads((output / 'additional-private-inputs.json').read_text())
    configuration = plan.pop('configuration')
    config_path = Path(configuration['path'])
    if (hashlib.sha256(config_path.read_bytes()).hexdigest() != configuration['sha256']
            or plan != _selection(root, output / 'dependency-input-graph.json', available, private)):
        raise ValueError('Provider input plan is stale or differs from evaluated source.')
    sources = {node.get('value') for node in ET.parse(config_path).findall('./packageSources/add')}
    packages = {name: package for profile in plan['cohorts']
                for name, package in cohort(available[profile], profile).items()}
    checked, bindings, target_graphs = {}, 0, 0
    for relative, source in plan['projects'].items():
        project = root / relative
        assets = json.loads((project.parent / 'obj/project.assets.json').read_text())
        restored = assets['project']['restore']
        if (Path(restored['projectPath']).resolve() != project.resolve()
                or sorted(restored['originalTargetFrameworks']) != source['frameworks']
                or set(restored.get('sources', {})) != sources):
            raise ValueError('Restored project/framework scope differs from the evaluated source input.')
        lock = json.loads((project.parent / 'packages.lock.json').read_text())
        private_libraries = {}
        for identity, library in assets['libraries'].items():
            name, version = identity.rsplit('/', 1)
            profile, canonical = _family(name)
            if profile is None:
                continue
            if profile not in plan['cohorts']:
                if version.startswith('0.0.0-build.'):
                    raise ValueError('An undeclared private provider entered the restored graph.')
                continue
            if canonical not in packages or version != available[profile]['privateVersion'] or library['type'] != 'package':
                raise ValueError('Restored provider is not the approved exact private package.')
            package_path = name.lower() + '/' + version
            if library['path'] != package_path:
                raise ValueError('Unexpected provider archive cache path.')
            candidates = [Path(folder) / package_path / (name.lower() + '.' + version + '.nupkg')
                          for folder in assets['packageFolders']]
            archive = next((path for path in candidates if path.is_file()), None)
            if archive is None:
                raise ValueError('The actual restored provider archive is missing.')
            raw = archive.read_bytes()
            content_hash = base64.b64encode(hashlib.sha512(raw).digest()).decode()
            if (hashlib.sha256(raw).hexdigest() != packages[canonical]['sha256']
                    or library.get('sha512', '').removeprefix('sha512-') != content_hash):
                raise ValueError('Actual provider archive differs from the retained SHA256/SHA512 binding.')
            checked[canonical] = packages[canonical]['sha256']
            private_libraries[canonical] = content_hash
        checked_targets = _provider_targets(assets['targets'], plan['cohorts'], available, private_libraries)
        target_graphs += len(checked_targets)
        for framework in source['frameworks']:
            target = _framework_target(checked_targets, framework)
            actual_ids = set()
            for name, canonical, version in target:
                locked = lock['dependencies'][framework][name]
                if (locked['resolved'] != version or locked.get('type', '').lower() == 'project'
                        or locked.get('contentHash') != private_libraries[canonical]):
                    raise ValueError('Provider lock graph differs from the exact archive content.')
                actual_ids.add(canonical)
                bindings += 1
            required = set()
            for identity in source['direct'][framework]:
                profile, canonical = _family(identity)
                required.update(closure(cohort(available[profile], profile), canonical))
            if not required.issubset(actual_ids):
                raise ValueError('A restored provider framework omits its declared private dependency closure.')
    receipt = {'schemaVersion': 1, 'graphSha256': plan['graphSha256'], 'projects': len(plan['projects']),
               'frameworks': sum(len(row['frameworks']) for row in plan['projects'].values()),
               'targetGraphs': target_graphs, 'configurationSha256': configuration['sha256'],
               'cohorts': plan['cohorts'], 'restoredPackages': checked, 'privateLockBindings': bindings}
    receipt_path.write_text(json.dumps(receipt, indent=2) + '\n')
    return receipt
