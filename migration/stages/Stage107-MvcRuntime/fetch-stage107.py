#!/usr/bin/env python3
"""Rebuild an exact NuGet feed; verified downloads survive an interrupted run."""
import concurrent.futures as cf
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
from zipfile import ZipFile

assert len(sys.argv) in (4, 5)
zip_path, dest, output = map(Path, sys.argv[1:4])
repair_log = Path(sys.argv[4]) if len(sys.argv) == 5 else None
with ZipFile(zip_path) as z:
    rows = json.loads(z.read('SemBackDotNet10/migration/verification/Stage102.FeedManifest.json'))
assert len(rows) == len({(r['package'], r['version']) for r in rows}) == 84
for r in rows:
    assert re.fullmatch(r'[a-z0-9][a-z0-9_.-]*', r['package'])
    assert re.fullmatch(r'[0-9][a-z0-9.-]*', r['version'])
    assert re.fullmatch(r'[0-9a-f]{64}', r['sha256'])
dest.mkdir(parents=True, exist_ok=True)

def digest(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()

def ranges(url, target, expected):
    # A unique query per range prevents an upstream cache from replaying the full response.
    step = int(os.environ.get('STAGE107_RANGE_MIB', '2')) * 1024 * 1024
    assert 0 < step <= 4 * 1024 * 1024
    with tempfile.TemporaryDirectory(dir=dest) as tmp:
        work = Path(tmp)
        part, headers, combined = (work/x for x in ('part', 'headers', 'combined'))
        offset, total = 0, None
        with combined.open('wb') as out:
            while total is None or offset < total:
                end = offset + step - 1 if total is None else min(offset+step-1,total-1)
                res = subprocess.run(['curl', '-fsS', '--proto', '=https', '--connect-timeout', '8',
                                      '--max-time', '35', '-D', str(headers), '-r', f'{offset}-{end}',
                                      '-o', str(part), f'{url}?stage107range={offset}-{end}'], capture_output=True)
                if res.returncode:
                    print(f'RANGE_FAILED {target.name} offset={offset} curl={res.returncode}', flush=True)
                    return False
                found = re.findall(r'^content-range:\s*bytes (\d+)-(\d+)/(\d+)\s*$', headers.read_text(), re.I|re.M)
                if len(found) != 1:
                    return False
                start, stop, size = map(int, found[0])
                if not (start==offset and stop==min(end,size-1) and part.stat().st_size==stop-start+1 and 0<size<150_000_000):
                    return False
                if total is not None and total!=size:
                    return False
                out.write(part.read_bytes())
                total, offset = size, stop+1
        if digest(combined) != expected:
            return False
        combined.replace(target)
        return True

def fetch(r):
    p, v = r['package'], r['version']
    name = f'{p}.{v}.nupkg'
    target = dest / name
    part = dest / (name + '.part')
    if target.is_file() and digest(target) == r['sha256']:
        part.unlink(missing_ok=True)
        return True
    target.unlink(missing_ok=True)
    urls = [f'https://api.nuget.org/v3-flatcontainer/{p}/{v}/{name}',
            f'https://globalcdn.nuget.org/packages/{name}']
    if repair_log is not None:
        success = ranges(urls[0], target, r['sha256'])
        print(f'{"OK" if success else "FAILED"} {name} source=range', flush=True)
        return success
    for i, url in enumerate(urls):
        try:
            cmd = ['curl', '--http1.1', '-fsS', '--proto', '=https', '--connect-timeout', '8',
                   '--max-time', '48', '-o', str(part), url]
            res = subprocess.run(cmd, capture_output=True, text=True)
            if res.returncode == 0 and digest(part) == r['sha256']:
                part.replace(target)
                print(f'OK {name} source={i+1}', flush=True)
                return True
            status = res.stderr.partition('curl: (')[2].partition(')')[0]
            http = re.search(r'error: (\d+)', res.stderr)
            print(f'RETRY {name} source={i+1} curl={status or res.returncode} http={http[1] if http else "-"}', flush=True)
        finally:
            part.unlink(missing_ok=True)
    success = ranges(urls[0], target, r['sha256'])
    print(f'{"OK" if success else "FAILED"} {name} source=range', flush=True)
    return success

if repair_log is not None:
    candidates = set(re.findall(r'^RETRY (\S+) source=2 ', repair_log.read_text(), re.M))
    rows = [r for r in rows if f"{r['package']}.{r['version']}.nupkg" in candidates]
with cf.ThreadPoolExecutor(max_workers=5) as pool:
    results = list(pool.map(fetch, rows))
missing = [r for r, okay in zip(rows, results) if not okay]
output.write_text(json.dumps({'required':len(rows),'verified':sum(results),'missing':missing}, indent=2)+'\n')
raise SystemExit(bool(missing))
