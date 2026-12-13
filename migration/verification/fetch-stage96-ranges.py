#!/usr/bin/env python3
"""Download selected NuGet.org packages using validated HTTP byte ranges."""
import argparse
import base64
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
from pathlib import Path
import re
import runpy
import subprocess
import tempfile

CHUNK = 512 * 1024
MAX = 128 * 1024 * 1024


def metadata(headers, size, start, end, expected=None):
    blocks = re.split(r'\r?\n\r?\n', headers.strip())
    lines = blocks[-1].splitlines()
    if not re.match(r'^HTTP/\S+ 206(?: |$)', lines[0] if lines else ''):
        raise ValueError('expected HTTP 206')
    values = {}
    for line in lines[1:]:
        key, sep, value = line.partition(':')
        if sep:
            key = key.lower()
            if key in values and key in ('content-range', 'etag', 'x-ms-meta-sha512', 'content-encoding'):
                raise ValueError('duplicate response metadata')
            values[key] = value.strip()
    m = re.fullmatch(r'bytes (\d+)-(\d+)/(\d+)', values.get('content-range', ''))
    if not m:
        raise ValueError('missing or malformed Content-Range')
    first, last, total = map(int, m.groups())
    if not (0 <= first <= last < total <= MAX and first == start and last == min(end, total - 1)
            and size == last - first + 1 and values.get('content-encoding', 'identity').lower() == 'identity'):
        raise ValueError('range, encoding or body size mismatch')
    etag = values.get('etag', '')
    sha512 = values.get('x-ms-meta-sha512', '')
    if not etag or etag.startswith('W/') or not re.fullmatch(r'[A-Za-z0-9+/]{86}==', sha512):
        raise ValueError('missing strong ETag or SHA-512 metadata')
    result = total, etag, sha512
    if expected is not None and result != expected:
        raise ValueError('object identity changed across ranges')
    return result


def acquire(name, version, target, inspect, pool):
    n, v = name.lower(), version.lower()
    url = f'https://api.nuget.org/v3-flatcontainer/{n}/{v}/{n}.{v}.nupkg'
    dest = target / f'{n}.{v}.nupkg'
    if dest.exists():
        identity, sha = inspect(dest)
        if identity != (n, v):
            raise ValueError('existing package identity mismatch')
        return {'id': name, 'version': version, 'state': 'existing', 'sha256': sha}
    with tempfile.TemporaryDirectory(prefix='.chunks-', dir=target) as temp:
        scratch = Path(temp)

        def piece(offset, expected=None):
            end = offset + CHUNK - 1 if expected is None else min(offset + CHUNK - 1, expected[0] - 1)
            data = scratch / f'{offset}.part'
            head = scratch / f'{offset}.headers'
            for attempt in range(2):
                cmd = ['curl', '--silent', '--show-error', '--fail', '--proto', '=https',
                       '--connect-timeout', '5', '--max-time', '12', '--range', f'{offset}-{end}',
                       '--max-filesize', str(CHUNK), '-D', str(head), '-o', str(data)]
                if attempt:
                    cmd.extend(['-H', 'Cache-Control: no-cache'])
                result = subprocess.run(cmd + [url], capture_output=True, timeout=15)
                if result.returncode == 0:
                    return metadata(head.read_text(encoding='iso-8859-1'), data.stat().st_size, offset, end, expected)
            raise ValueError(f'range at {offset}: curl exit {result.returncode}')

        expected = piece(0)
        starts = list(range(0, expected[0], CHUNK))
        futures = [pool.submit(piece, offset, expected) for offset in starts[1:]]
        errors = []
        for future in futures:
            try:
                future.result()
            except Exception as exc:
                errors.append(str(exc))
        if errors:
            raise ValueError('; '.join(errors))
        combined = scratch / 'package.partial'
        h = hashlib.sha512()
        with combined.open('wb') as out:
            for offset in starts:
                chunk = (scratch / f'{offset}.part').read_bytes()
                h.update(chunk)
                out.write(chunk)
        if base64.b64encode(h.digest()).decode() != expected[2]:
            raise ValueError('assembled SHA-512 does not match NuGet.org response metadata')
        identity, sha = inspect(combined)
        if identity != (n, v):
            raise ValueError('package identity mismatch')
        combined.replace(dest)
        return {'id': name, 'version': version, 'state': 'available', 'bytes': expected[0],
                'ranges': len(starts), 'sha256': sha, 'sha512': expected[2], 'source': 'nuget.org'}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('feed', type=Path)
    parser.add_argument('packages', nargs='+', metavar='ID=VERSION')
    args = parser.parse_args()
    choices = [x.partition('=') for x in args.packages]
    if not args.feed.is_dir() or any(not re.fullmatch(r'[A-Za-z0-9][A-Za-z0-9._-]*', n)
        or not re.fullmatch(r'[0-9]+(?:\.[0-9]+){1,3}(?:-[A-Za-z0-9.-]+)?', v) for n, _, v in choices):
        parser.error('expected an existing feed and ID=VERSION arguments')
    inspect = runpy.run_path(str(Path(__file__).with_name('audit-stage92-local-feed.py')))['read_package']
    failed = False
    with ThreadPoolExecutor(max_workers=8) as pool:
        for n, _, v in choices:
            try:
                row = acquire(n, v, args.feed, inspect, pool)
            except (ValueError, OSError, subprocess.SubprocessError) as exc:
                row = {'id': n, 'version': v, 'state': 'unavailable', 'error': str(exc)}
                failed = True
            print(json.dumps(row), flush=True)
    return int(failed)


if __name__ == '__main__':
    raise SystemExit(main())
