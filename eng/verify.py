"""Run the read-only KnOwl verification stages."""
import argparse
import os
import re
import shutil
import subprocess
from pathlib import Path

from private_dependencies import load, retain_restore
import private_source_inputs

ROOT = Path(__file__).resolve().parents[1]
SOLUTION = 'KnOwl.slnx'


def run(command):
    subprocess.run(command, cwd=ROOT, check=True)


def version_arguments():
    versions = {os.environ[name] for name in ('INTERNAL_VERSION', 'PUBLIC_VERSION', 'PACKAGE_VERSION')
                if os.environ.get(name)}
    if not versions:
        return []
    if len(versions) != 1:
        raise ValueError('Conflicting verification versions.')
    version = versions.pop()
    if not re.fullmatch(r'(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?', version):
        raise ValueError('Invalid verification version.')
    return [f'-p:Version={version}', f'-p:PackageVersion={version}',
            f'-p:MinVerVersionOverride={version}', '-p:ContinuousIntegrationBuild=true']


def dependency_settings(environment):
    """Preserve the controller's existing read-only stable dependency override contract."""
    document = load(ROOT)
    selected = environment.get('ZoorceWebUiVersion')
    private = document['privateVersion']
    if selected in (None, private, '[' + private + ']'):
        return '[' + private + ']', ROOT / 'NuGet.Config', True
    stable = r'(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)'
    if not re.fullmatch(stable, selected) or not re.fullmatch(stable, environment.get('PUBLIC_VERSION', '')):
        raise ValueError('A different dependency requires an explicit stable verification input.')
    # FinalPackageBuilder validates this allowed property and the accepted bundle.
    # This source helper supplies no human acceptance or publication authority.
    config = Path(environment['RestoreConfigFile']) if environment.get('RestoreConfigFile') else ROOT / 'NuGet.Stable.Config'
    if not config.is_file():
        raise ValueError('Stable dependency source configuration is missing.')
    return selected, config, False


def test(version):
    if not os.environ.get('KNOWL_SQLSERVER'):
        raise ValueError('KNOWL_SQLSERVER is required for the existing SQL Server tests.')
    javascript = sorted((ROOT / 'tests/js').glob('*.cjs'))
    if not javascript:
        raise ValueError('The existing JavaScript regression suites are required.')
    run(['node', '--test', *[str(path.relative_to(ROOT)) for path in javascript]])
    results = ROOT / 'artifacts/test-results'
    results.mkdir(parents=True, exist_ok=False)
    run(['dotnet', 'test', SOLUTION, '--no-build', '-c', 'Release', '--verbosity', 'normal',
         '--collect:XPlat Code Coverage', '--results-directory', str(results), *version])
    reports = sorted(results.rglob('coverage.cobertura.xml'))
    if not reports:
        raise ValueError('The test run produced no Cobertura evidence.')
    output = ROOT / 'artifacts/coverage/coverage.cobertura.xml'
    output.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(reports[0], output)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage', choices=['provider-input', 'restore', 'build', 'test', 'analyzers'])
    stage = parser.parse_args().stage
    selected, config, private = dependency_settings(os.environ)
    version = [*version_arguments(), '-p:ZoorceWebUiVersion=' + selected]
    qualification_audit = ['-p:NuGetAudit=true', '-p:NuGetAuditMode=all',
                           '-p:NuGetAuditLevel=low', '-warnaserror:NU1900;NU1901;NU1902;NU1903;NU1904;NU1905']
    if stage == 'provider-input':
        # This existing console/provider project has no Zoorce/UI dependency.
        # Its focused build never substitutes for complete solution verification.
        project = 'tests/KnOwl.ReviewProviderChecks/KnOwl.ReviewProviderChecks.csproj'
        command = ['dotnet', 'restore', project, '--configfile', str(ROOT / 'NuGet.Stable.Config'),
                   '-p:RestorePackagesWithLockFile=true', *qualification_audit, *version]
        run(command)
        run([*command, '--locked-mode'])
        run(['dotnet', 'build', project, '--no-restore', '-c', 'Release', *version])
    elif stage == 'restore':
        (ROOT / 'artifacts/security/zoorce-dependencies.json').unlink(missing_ok=True)
        private_source_inputs.clear(ROOT)
        graph = ROOT / 'artifacts/security/dependency-input-graph.json'
        graph.parent.mkdir(parents=True, exist_ok=True)
        run(['dotnet', 'msbuild', SOLUTION, '-nologo', '-t:GenerateRestoreGraphFile',
             '-p:RestoreGraphOutputPath=' + str(graph), *version])
        config = private_source_inputs.prepare(ROOT, graph, config, private)
        command = ['dotnet', 'restore', SOLUTION, '--configfile', str(config),
                   '-p:RestorePackagesWithLockFile=true', *qualification_audit, *version]
        run(command)
        run([*command, '--locked-mode'])
        if private:
            retain_restore(ROOT)
        private_source_inputs.retain_restore(ROOT, private)
    elif stage == 'test':
        test(version)
    else:
        analyzers = ['--no-incremental', '-p:RunAnalyzers=true', '-p:RunAnalyzersDuringBuild=true'] if stage == 'analyzers' else []
        run(['dotnet', 'build', SOLUTION, '-c', 'Release', '--no-restore', *analyzers, *version])


if __name__ == '__main__':
    main()
