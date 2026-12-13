#!/usr/bin/env python3
"""Project package coverage and cache provenance without distributing raw assets."""
import argparse
import json
from pathlib import Path

p = argparse.ArgumentParser(description=__doc__)
p.add_argument('assets', type=Path)
p.add_argument('feed', type=Path)
p.add_argument('dedicated_cache', type=Path)
a = p.parse_args()
x = json.loads(a.assets.read_text(encoding='utf-8'))
restore = x['project']['restore']
cache = a.dedicated_cache.resolve()
feed = {f.name.lower() for f in a.feed.glob('*.nupkg') if f.is_file()}
folders = [Path(d).resolve() for d in x['packageFolders']]
missing, fallback_only = [], []
for name, data in x['libraries'].items():
    if data['type'] != 'package':
        continue
    if name.lower().replace('/', '.') + '.nupkg' in feed:
        continue
    missing.append(name)
    relative = Path(data['path'])
    if relative.is_absolute() or '..' in relative.parts:
        p.error('invalid package path')
    marker = relative / '.nupkg.metadata'
    if not (cache / marker).is_file() and any((f / marker).is_file() for f in folders if f != cache):
        fallback_only.append(name)
print(json.dumps({'listed_package_count': sum(l['type'] == 'package' for l in x['libraries'].values()),
                  'feed_archive_count': len(feed),
                  'configured_sources_match_feed_only': set(restore.get('sources', {})) == {str(a.feed.resolve())},
                  'package_folder_count': len(folders),
                  'fallback_folder_count': len(restore.get('fallbackFolders', [])),
                  'not_found_in_feed_by_archive_filename': sorted(missing),
                  'among_missing_with_metadata_marker_only_in_fallback': sorted(fallback_only),
                  'diagnostic_codes': [row['code'] for row in x.get('logs', [])]}, indent=2))
