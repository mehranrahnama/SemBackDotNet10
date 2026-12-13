#!/usr/bin/env python3
"""Populate a local feed with lower bounds from the Stage 94 missing-package report."""
import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
from pathlib import Path
import re
import runpy
import subprocess
import tempfile

VERSION = r'[0-9]+(?:\.[0-9]+){1,3}(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?'
ID = r'[A-Za-z0-9][A-Za-z0-9._-]*'
SOURCE = (
    ('nuget.org', 'https://api.nuget.org/v3-flatcontainer/{n}/{v}/{n}.{v}.nupkg'),
    ('dotnet-public', 'https://pkgs.dev.azure.com/dnceng/public/_packaging/dotnet-public/nuget/v3/flat2/{n}/{v}/{n}.{v}.nupkg'),
)


def plan(report):
    rows = []
    seen = set()
    for row in report['packages']:
        name, parents = row['id'], row['requested_by']
        if not re.fullmatch(ID, name) or len(parents) != 1 or name.casefold() in seen:
            raise ValueError('Expected a unique package ID and one parent constraint')
        seen.add(name.casefold())
        spec = parents[0]['constraint_as_reported']
        if re.fullmatch(VERSION, spec):
            version = spec
        else:
            match = re.fullmatch(rf'\[({VERSION}),\s*({VERSION})[)\]]', spec)
            if not match:
                raise ValueError('Unsupported constraint; review it with NuGet before fetching')
            version = match.group(1)
        rows.append({'id': name, 'constraint': spec, 'selected_version': version})
    if not rows:
        raise ValueError('Empty plan')
    return rows


def fetch(row, feed, read_package, seconds):
    name, version = row['id'].lower(), row['selected_version'].lower()
    key = name, version
    dest = feed / f'{name}.{version}.nupkg'
    attempts = []

    def inspect(path):
        actual, sha = read_package(path)
        if actual != key:
            raise ValueError('Package identity mismatch')
        return sha

    if dest.exists():
        try:
            return row | {'state': 'available', 'source': 'existing', 'sha256': inspect(dest), 'attempts': attempts}
        except Exception as exc:
            return row | {'state': 'invalid-existing', 'attempts': [{'failure': type(exc).__name__}]}
    with tempfile.TemporaryDirectory(dir=feed, prefix='.download-') as scratch:
        partial = Path(scratch) / 'package.partial'
        for source, template in SOURCE:
            result = subprocess.run(['curl', '--silent', '--show-error', '--fail', '--location',
                                     '--proto', '=https', '--proto-redir', '=https', '--connect-timeout', '6',
                                     '--max-time', str(seconds), '-o', str(partial), '-w', '%{http_code} %{size_download}',
                                     template.format(n=name, v=version)], capture_output=True, text=True,
                                    timeout=seconds + 5)
            http, _, downloaded = result.stdout.partition(' ')
            entry = {'source': source, 'curl_exit': result.returncode, 'http': http,
                     'bytes': int(downloaded) if downloaded.isdecimal() else None}
            attempts.append(entry)
            try:
                if result.returncode == 0:
                    sha = inspect(partial)
                    partial.replace(dest)
                    return row | {'state': 'available', 'source': source, 'sha256': sha, 'attempts': attempts}
            except Exception as exc:
                entry['failure'] = type(exc).__name__
            finally:
                partial.unlink(missing_ok=True)
    return row | {'state': 'unavailable', 'attempts': attempts}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('constraints', type=Path)
    parser.add_argument('feed', type=Path)
    parser.add_argument('--seconds', type=int, default=22, help='Maximum seconds per source per package')
    parser.add_argument('--workers', type=int, default=6)
    args = parser.parse_args()
    if not 1 <= args.workers <= 12 or not 6 <= args.seconds <= 120 or not args.feed.is_dir():
        parser.error('Expected an existing feed, 1–12 workers and 6–120 seconds')
    try:
        rows = plan(json.loads(args.constraints.read_text(encoding='utf-8')))
    except (OSError, ValueError, TypeError, KeyError):
        parser.error('Invalid or unsupported constraint report')
    read = runpy.run_path(str(Path(__file__).with_name('audit-stage92-local-feed.py')))['read_package']
    failed = False
    with ThreadPoolExecutor(max_workers=args.workers) as executor:
        futures = {executor.submit(fetch, row, args.feed, read, args.seconds): row for row in rows}
        for future in as_completed(futures):
            try:
                result = future.result()
            except (OSError, subprocess.TimeoutExpired) as exc:
                result = futures[future] | {'state': 'unavailable', 'attempts': [{'failure': type(exc).__name__}]}
            failed |= result['state'] != 'available'
            print(json.dumps(result), flush=True)
    return 1 if failed else 0


if __name__ == '__main__':
    raise SystemExit(main())
