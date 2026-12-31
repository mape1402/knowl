"""Bind actual restored Zoorce packages to the retained private publisher cohort."""
import hashlib
import json
import re
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PACKAGE_IDS = frozenset('Zoorce.Web.UI' + suffix for suffix in (
    '', '.Abstractions', '.Charts', '.Data', '.DataGrid', '.Diagrams', '.Forms',
    '.Foundation', '.Layout', '.Navigation', '.Realtime.SignalR', '.Theming', '.Timelines'))
SHELL_PROJECT = 'src/KnOwl.WebUI.Shell/KnOwl.WebUI.Shell.csproj'
FEED = 'https://nuget.pkg.github.com/mape1402/index.json'
ADDITIONAL_COHORTS = {
    'wolfauth': frozenset(('WolfAuth', 'WolfAuth.AspNetCore', 'WolfAuth.Microsoft.EntraId', 'WolfAuth.OpenIdConnect')),
    'buttermorph': frozenset('ButterMorph' + suffix for suffix in (
        '', '.Contracts', '.Design', '.Json', '.Json.Schema', '.Language', '.Language.CSharp', '.SchemaDesign', '.Web.Razor')),
}


def digest(document):
    return hashlib.sha256(json.dumps(document, sort_keys=True, separators=(',', ':')).encode()).hexdigest()


def cohort(document, profile='zoorce'):
    """Reject changed scope, provenance, incomplete framework assets or stale consumer proof."""
    if profile != 'zoorce' and profile not in ADDITIONAL_COHORTS:
        raise ValueError('Unregistered private dependency family.')
    package_ids = PACKAGE_IDS if profile == 'zoorce' else ADDITIONAL_COHORTS[profile]
    prefix = {'zoorce': 'Zoorce.', 'wolfauth': 'WolfAuth', 'buttermorph': 'ButterMorph'}[profile]
    manifest = document['manifest']
    version = document['privateVersion']
    publisher = document['publisherRunId']
    if document.get('schemaVersion') != 1 or not re.fullmatch(r'[1-9][0-9]*', publisher):
        raise ValueError('A retained publisher identity is required.')
    if not re.fullmatch(r'0\.0\.0-build\.' + publisher + r'\.[1-9][0-9]*', version):
        raise ValueError('The private version must belong to the retained publisher.')
    if document.get('publisherRun') != 'https://github.com/mape1402/elysium-delivery/actions/runs/' + publisher:
        raise ValueError('Publisher URL differs from its run identity.')
    for name in ('sourceCommit', 'publisherSha', 'stateSha'):
        if not re.fullmatch(r'[0-9a-f]{40}', document[name]):
            raise ValueError('Immutable source, publisher and state commits are required.')
    expected = {'schemaVersion': 1, 'repository': 'mape1402/' + profile, 'feed': FEED,
                'sourceSha': document['sourceCommit'], 'sourceRunId': document['sourceRunId'],
                'publisherRepository': 'mape1402/elysium-delivery',
                'publisherSha': document['publisherSha'], 'internalVersion': version}
    if (document['repository'] != expected['repository']
            or document['publisherRepository'] != expected['publisherRepository']
            or any(manifest.get(key) != value for key, value in expected.items())
            or digest(manifest) != document['candidateDigest']):
        raise ValueError('Candidate manifest differs from its retained provenance/digest.')
    packages = {p['id']: p for p in manifest['packages']}
    if set(packages) != package_ids or len(manifest['packages']) != len(package_ids):
        if profile == 'zoorce':
            raise ValueError('The complete thirteen-package Zoorce cohort is required.')
        raise ValueError('The complete registered ' + profile + ' package cohort is required.')
    for package in packages.values():
        frameworks = {'net10.0'} if package['id'] == 'Zoorce.Web.UI.Realtime.SignalR' else {'net9.0', 'net10.0'}
        if profile == 'wolfauth':
            frameworks.add('net8.0')
        if (package['version'] != version or set(package['frameworks']) != frameworks
                or not re.fullmatch(r'[0-9a-f]{64}', package['sha256'])):
            raise ValueError('Package version, frameworks or archive digest differs from the cohort.')
        for dependency in package['dependencies']:
            if dependency['id'].startswith(prefix) and (
                    dependency['id'] not in packages or dependency['version'] != version):
                raise ValueError('Private dependency escapes the exact retained cohort.')
    receipt = document['privateConsumption']
    identity = {'schemaVersion': 1, 'profile': profile, 'candidateDigest': document['candidateDigest'],
                'sourceSha': document['sourceCommit'], 'internalVersion': version,
                'publisherRunId': publisher, 'publisherRepository': expected['publisherRepository']}
    if (any(receipt.get(key) != value for key, value in identity.items())
            or any(receipt.get(key) is not True for key in (
                'authorizedRead', 'anonymousDenied', 'isolatedConsumerBuild', 'lockedRestore'))):
        raise ValueError('Matching successful private consumption evidence is required.')
    consumed = receipt.get('packages', [])
    bindings = lambda rows: {p['id']: (p['version'], p['sha256'], sorted(p['frameworks'])) for p in rows}
    if len(consumed) != len(packages) or bindings(consumed) != bindings(packages.values()):
        raise ValueError('Private consumer package scope/hashes differ from the candidate.')
    return packages


def configuration(root, packages, version):
    """Use the same private sources for main, PR, release verification and the controller."""
    config = ET.parse(root / 'NuGet.Config').getroot()
    sources = config.find('packageSources')
    mapping = config.find('packageSourceMapping')
    if (sources is None or sources.find('clear') is None or mapping is None
            or mapping.find('clear') is None or config.find('packageSourceCredentials') is not None):
        raise ValueError('Explicit credential-free source mapping is required.')
    if len(sources.findall('add')) != 2 or {n.get('key'): n.get('value') for n in sources.findall('add')} != {
            'nuget.org': 'https://api.nuget.org/v3/index.json', 'elysium': FEED}:
        raise ValueError('Unexpected package feed configuration.')
    rules = {n.get('key'): [p.get('pattern') for p in n.findall('package')]
             for n in mapping.findall('packageSource')}
    if (len(mapping.findall('packageSource')) != 2 or set(rules) != {'nuget.org', 'elysium'} or rules['nuget.org'] != ['*']
            or set(rules['elysium']) != set(packages) or len(rules['elysium']) != len(packages)):
        raise ValueError('Private package IDs must map exclusively to the existing private feed.')
    props = ET.parse(root / 'Directory.Build.props').getroot()
    pins = props.findall('.//ZoorceWebUiVersion')
    if len(pins) != 1 or pins[0].text != '[' + version + ']':
        raise ValueError('Default source dependency must match the exact retained version.')


def load(root=ROOT):
    document = json.loads((root / 'eng/zoorce-source.json').read_text())
    packages = cohort(document)
    configuration(root, packages, document['privateVersion'])
    return document


def closure(packages, identity='Zoorce.Web.UI'):
    required = {identity}
    pending = [identity]
    while pending:
        for dependency in packages[pending.pop()]['dependencies']:
            name = dependency['id']
            if name in packages and name not in required:
                required.add(name)
                pending.append(name)
    return required


def verify_restore(root=ROOT):
    """Read real project.assets graphs and hash the archives actually restored by NuGet."""
    document = load(root)
    packages = cohort(document)
    version = document['privateVersion']
    expected = {name.casefold(): name for name in packages}
    inventory = json.loads((root / 'eng/package-inventory.json').read_text())
    projects = [p['project'] for p in inventory['packages']] + inventory['excludedProjects']
    if not projects or len(set(projects)) != len(projects) or SHELL_PROJECT not in projects:
        raise ValueError('Complete source project scope including the shell is required.')
    checked = {}
    shell_frameworks = set()
    for relative in projects:
        project = (root / relative).resolve()
        if not project.is_relative_to(root.resolve()) or not project.is_file():
            raise ValueError('Source projects must belong to this checkout.')
        assets = json.loads((project.parent / 'obj/project.assets.json').read_text())
        restore = assets['project']['restore']
        if Path(restore['projectPath']).resolve() != project:
            raise ValueError('Restored project identity differs from source.')
        if not restore['originalTargetFrameworks'] or not assets['targets']:
            raise ValueError('Restored framework graphs are required.')
        found = set()
        for identity, library in assets['libraries'].items():
            name, resolved = identity.rsplit('/', 1)
            if not name.casefold().startswith('zoorce.'):
                continue
            if name.casefold() not in expected or resolved != version or library['type'] != 'package':
                raise ValueError('Restored Zoorce dependency differs from the exact private cohort.')
            canonical = expected[name.casefold()]
            relative_package = name.lower() + '/' + version
            if library['path'] != relative_package:
                raise ValueError('Unexpected package-cache identity/path.')
            candidates = [Path(folder) / relative_package / (name.lower() + '.' + version + '.nupkg')
                          for folder in assets['packageFolders']]
            archive = next((p for p in candidates if p.is_file()), None)
            if archive is None or hashlib.sha256(archive.read_bytes()).hexdigest() != packages[canonical]['sha256']:
                raise ValueError('Actual restored archive differs from the retained publisher hash.')
            checked[canonical] = packages[canonical]['sha256']
            found.add(canonical)
        for target in assets['targets'].values():
            for identity, library in target.items():
                name, resolved = identity.rsplit('/', 1)
                if name.casefold().startswith('zoorce.') and (
                        name.casefold() not in expected or resolved != version
                        or library['type'] != 'package' or expected[name.casefold()] not in found):
                    raise ValueError('Framework target differs from its restored private archive.')
        if relative == SHELL_PROJECT:
            if set(restore['originalTargetFrameworks']) != {'net9.0', 'net10.0'}:
                raise ValueError('Both supported shell frameworks must be restored.')
            required = closure(packages)
            for framework in ('net9.0', 'net10.0'):
                long_name = '.NETCoreApp,Version=v' + framework.removeprefix('net')
                target = assets['targets'].get(framework, assets['targets'].get(long_name))
                if target is None:
                    raise ValueError('Missing supported shell framework graph.')
                names = {expected[key.rsplit('/', 1)[0].casefold()] for key in target
                         if key.rsplit('/', 1)[0].casefold() in expected}
                if not required.issubset(names) or not required.issubset(found):
                    raise ValueError('Shell framework graph omits required private dependencies.')
                shell_frameworks.add(framework)
    return {'schemaVersion': 1, 'candidateDigest': document['candidateDigest'],
            'sourceCommit': document['sourceCommit'], 'privateVersion': version,
            'projects': len(projects), 'shellFrameworks': sorted(shell_frameworks),
            'manifestPackageCount': len(packages), 'restoredPackages': checked}


def retain_restore(root=ROOT):
    output = root / 'artifacts/security/zoorce-dependencies.json'
    output.unlink(missing_ok=True)
    receipt = verify_restore(root)
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(receipt, indent=2) + '\n')
    return receipt
