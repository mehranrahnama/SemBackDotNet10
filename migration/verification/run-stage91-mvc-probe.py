#!/usr/bin/env python3
"""Build and inspect MVC descriptors without starting the SemBack application."""
import argparse
import json
import shutil
import subprocess
import tempfile
from pathlib import Path
import xml.etree.ElementTree as ET


def run(cmd, cwd):
    completed = subprocess.run(cmd, cwd=cwd, timeout=240)
    if completed.returncode:
        raise SystemExit(completed.returncode)


def run_fixture(dotnet, root, source):
    sdk = subprocess.check_output([dotnet, '--version'], cwd=root, text=True, timeout=20).strip()
    install = Path(dotnet).resolve().parent
    compiler = install / 'sdk' / sdk / 'Roslyn/bincore/csc.dll'
    refs = []
    frameworks = ('Microsoft.NETCore.App', 'Microsoft.AspNetCore.App')
    for framework in frameworks:
        packs = [p for p in (install / 'packs' / (framework + '.Ref')).glob('10.*/ref/net10.0')
                 if all(s.isdecimal() for s in p.parents[1].name.split('.'))]
        if not packs:
            raise SystemExit(f'Missing .NET 10 reference pack: {framework}')
        latest = max(packs, key=lambda p: tuple(map(int, p.parents[1].name.split('.'))))
        refs += ['-r:' + str(p) for p in sorted(latest.glob('*.dll'))]
    shutil.copyfile(source, root / 'Program.cs')
    (root / 'Fixture.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'net10.0', 'frameworks': [{'name': name, 'version': '10.0.0'} for name in frameworks]}}))
    print(f'== SDK {sdk}: fixture compilation, no MSBuild or NuGet ==', flush=True)
    run([dotnet, str(compiler), '-nologo', '-noconfig', '-nostdlib+', '-nullable:enable',
         '-out:Fixture.dll', *refs, 'Program.cs'], root)
    print('== Fixture MVC descriptors (no host start) ==', flush=True)
    run([dotnet, 'Fixture.dll', 'fixture'], root)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    modes = parser.add_mutually_exclusive_group(required=True)
    modes.add_argument('--fixture', action='store_true')
    modes.add_argument('--nuget-source', type=Path, help='Complete local directory of .nupkg files')
    options = parser.parse_args()
    source = options.nuget_source.resolve() if options.nuget_source else None
    if source is not None and not source.is_dir():
        parser.error('NuGet source must be an existing local directory')
    dotnet = shutil.which('dotnet')
    if not dotnet:
        parser.error('Install the .NET 10 SDK')
    here = Path(__file__).resolve().parent
    with tempfile.TemporaryDirectory(prefix='sem-stage91-') as temporary:
        root = Path(temporary)
        if options.fixture:
            run_fixture(dotnet, root, here / 'Stage91MvcProbe.cs.txt')
            return
        project = ET.Element('Project', Sdk='Microsoft.NET.Sdk')
        properties = ET.SubElement(project, 'PropertyGroup')
        for key, value in (('TargetFramework', 'net10.0'), ('OutputType', 'Exe'),
                           ('ImplicitUsings', 'enable'), ('Nullable', 'enable')):
            ET.SubElement(properties, key).text = value
        refs = ET.SubElement(project, 'ItemGroup')
        ET.SubElement(refs, 'FrameworkReference', Include='Microsoft.AspNetCore.App')
        app = root / 'SemBackDotNet10'
        shutil.copytree(here.parents[1], app, ignore=shutil.ignore_patterns(
            '.git', 'bin', 'obj', '*.sql', '*.user', 'appsettings*.json', 'launchSettings.json'))
        ET.SubElement(refs, 'ProjectReference', Include='../SemBackDotNet10/SemBackDotNet10.csproj')
        probe = root / 'probe'
        probe.mkdir()
        ET.ElementTree(project).write(probe / 'MvcProbe.csproj', encoding='utf-8')
        shutil.copyfile(here / 'Stage91MvcProbe.cs.txt', probe / 'Program.cs')
        config = root / 'NuGet.Config'
        config.write_text('<configuration><packageSources><clear /></packageSources>'
                          '<fallbackPackageFolders><clear /></fallbackPackageFolders></configuration>\n', encoding='utf-8')
        print('== SDK ==', flush=True)
        run([dotnet, '--version'], probe)
        print('== Offline restore ==', flush=True)
        restore = [dotnet, 'restore', 'MvcProbe.csproj', '--configfile', str(config),
                   '--packages', str(root / 'packages'), '-p:NuGetAudit=false']
        if source is not None:
            restore += ['--source', str(source)]
        run(restore, probe)
        print('== Build ==', flush=True)
        run([dotnet, 'build', 'MvcProbe.csproj', '--no-restore', '--disable-build-servers',
             '-c', 'Release', '-nologo', '-p:UseSharedCompilation=false'], probe)
        print('== MVC descriptors (no host start) ==', flush=True)
        run([dotnet, 'bin/Release/net10.0/MvcProbe.dll', 'project'], probe)


if __name__ == '__main__':
    try:
        main()
    except subprocess.TimeoutExpired:
        raise SystemExit('Probe timed out; no inspection result.')
