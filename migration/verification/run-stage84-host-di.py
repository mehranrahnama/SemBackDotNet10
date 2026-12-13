#!/usr/bin/env python3
"""Build an isolated copy of SemBack and run only its unstarted-host DI probe."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile


def replace_once(text, old, new):
    if text.count(old) != 1:
        raise SystemExit(f"Probe anchor must occur exactly once: {old}")
    return text.replace(old, new, 1)


def run(argv, cwd, env=None):
    completed = subprocess.run(argv, cwd=cwd, env=env, timeout=240)
    if completed.returncode != 0:
        raise SystemExit(completed.returncode)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--nuget-source', required=True, type=Path,
                        help='Local NuGet directory; no remote package source is used')
    args = parser.parse_args()
    source = args.nuget_source.resolve(strict=True)
    if not source.is_dir():
        parser.error('NuGet source must be a local directory')
    here = Path(__file__).resolve().parent
    app = here.parents[1]
    dotnet = shutil.which('dotnet')
    if not dotnet:
        parser.error('Install the .NET 10 SDK and put dotnet on PATH')
    modes = ('strict', 'missing-default-tenant', 'strict-no-db')
    with tempfile.TemporaryDirectory(prefix='sem-stage84-') as scratch:
        project = Path(scratch) / 'SemBackDotNet10'
        shutil.copytree(app, project, ignore=shutil.ignore_patterns(
            '.git', 'bin', 'obj', 'migration', 'appsettings*.json', '*.sql', '*.user', 'launchSettings.json'))
        # Keep committed migration C# sources; do not copy SQL, logs or reference data.
        for original in (app / 'migration').rglob('*.cs'):
            relative = original.relative_to(app)
            if not {'obj', 'bin'}.intersection(relative.parts):
                destination = project / relative
                destination.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(original, destination)
        prj = 'SemBackDotNet10.csproj'
        program = project / 'Program.cs'
        text = program.read_text(encoding='utf-8-sig')
        instrumented = replace_once(text, 'var builder = WebApplication.CreateBuilder(args);',
            'var mode = Stage84HostProbe.ParseMode(args);\n'
            'var builder = WebApplication.CreateBuilder(new WebApplicationOptions {\n'
            '    Args = [], EnvironmentName = Environments.Development });')
        instrumented = replace_once(instrumented, 'var deferDevelopmentServiceValidation =',
            'Stage84HostProbe.Configure(builder, mode);\nvar deferDevelopmentServiceValidation =')
        instrumented = replace_once(instrumented, 'var app = builder.Build();',
            'Stage84HostProbe.Guard(builder, mode);\n'
            'if (mode == "strict-no-db") return Stage84HostProbe.VerifyMissingDb(builder);\n'
            'await using var app = builder.Build();')
        instrumented = replace_once(instrumented, 'app.Run();',
            'return Stage84HostProbe.Verify(app, mode);')
        if any(marker in instrumented for marker in ('app.Run(', 'app.RunAsync(', 'app.Start(', 'app.StartAsync(')):
            raise SystemExit('Unexpected startup call in the disposable source')

        print('== SDK ==', flush=True)
        run([dotnet, '--version'], project)
        print('== Restore from local NuGet source ==', flush=True)
        cfg = Path(scratch) / 'NuGet.Config'
        cfg.write_text('<configuration><packageSources><clear /></packageSources></configuration>', encoding='utf-8')
        run([dotnet, 'restore', prj, '--configfile', str(cfg), '--source', str(source),
             '-p:NuGetAudit=false'], project)
        build = [dotnet, 'build', prj, '--no-restore', '-c', 'Release', '-t:Rebuild', '-clp:ErrorsOnly;Summary']
        print('== Build original Program.cs in disposable copy ==', flush=True)
        run(build, project)
        program.write_text(instrumented, encoding='utf-8')
        shutil.copy2(here / 'Stage84HostProbe.cs.txt', project / 'Stage84HostProbe.cs')
        print('== Build instrumented, non-startable Program.cs ==', flush=True)
        run(build, project)
        env = {k: os.environ[k] for k in ('PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_ROOT_X64', 'TMPDIR', 'LANG') if k in os.environ}
        for mode in modes:
            print(f'== Probe: {mode} ==', flush=True)
            run([dotnet, 'bin/Release/net10.0/SemBackDotNet10.dll', mode], project, env)


if __name__ == '__main__':
    main()
