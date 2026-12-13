#!/usr/bin/env python3
"""Audit exact direct PackageReference archives in a trusted local NuGet feed."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET
from zipfile import BadZipFile, ZipFile


def local(tag):
    return tag.rsplit('}', 1)[-1]


def pins_from(project):
    root = ET.parse(project).getroot()
    pins = {}
    for ref in root.iter():
        if local(ref.tag) != 'PackageReference':
            continue
        name, version = ref.get('Include', ''), ref.get('Version', '')
        if (not re.fullmatch(r'[A-Za-z0-9._-]+', name) or
                not re.fullmatch(r'[0-9]+(?:\.[0-9]+){1,3}(?:-[0-9A-Za-z.-]+)?', version)):
            raise ValueError('Only literal Include and Version attributes are supported')
        key = name.casefold(), version.casefold()
        if key in pins:
            raise ValueError('Duplicate PackageReference')
        pins[key] = name, version
    if not pins:
        raise ValueError('No direct PackageReference entries')
    return pins


def read_package(path):
    with ZipFile(path) as archive:
        manifests = [entry for entry in archive.infolist() if '/' not in entry.filename
                     and '\\' not in entry.filename and entry.filename.lower().endswith('.nuspec')]
        if len(manifests) != 1 or manifests[0].file_size > 1024 * 1024:
            raise ValueError('Expected one root nuspec up to 1 MiB')
        root = ET.fromstring(archive.read(manifests[0]))
        metadata = next((node for node in root if local(node.tag) == 'metadata'), None)
        if metadata is None:
            raise ValueError('Missing metadata')
        fields = {}
        for name in ('id', 'version'):
            elems = [node.text.strip() for node in metadata if local(node.tag) == name and node.text]
            if len(elems) != 1 or not elems[0]:
                raise ValueError('Invalid ID or version')
            fields[name] = elems[0].casefold()
        if archive.testzip() is not None:
            raise ValueError('Invalid ZIP CRC')
    with path.open('rb') as package:
        digest = hashlib.file_digest(package, 'sha256').hexdigest()
    return (fields['id'], fields['version']), digest


def audit(project, feed):
    if not feed.is_dir():
        raise ValueError('Feed must be an existing local directory')
    pins = pins_from(project)
    found = {key: [] for key in pins}
    invalid = []
    for path in sorted(feed.rglob('*')):
        if path.suffix.lower() != '.nupkg' or not path.is_file():
            continue
        relative = path.relative_to(feed).as_posix()
        try:
            key, digest = read_package(path)
        except (OSError, BadZipFile, RuntimeError, NotImplementedError, ValueError, ET.ParseError):
            invalid.append(relative)
            continue
        if key in found:
            found[key].append({'file': relative, 'sha256': digest})
    rows = []
    for key, (name, version) in pins.items():
        files = found[key]
        state = ('missing' if not files else 'present' if len(files) == 1 else
                 'duplicate-identical' if len({item['sha256'] for item in files}) == 1 else 'duplicate-conflict')
        rows.append({'id': name, 'version': version, 'state': state, 'archives': files})
    ready = not invalid and all(row['state'] in ('present', 'duplicate-identical') for row in rows)
    return {'scope': 'direct structural inventory only; no transitive or signature validation',
            'direct_inventory_ok': ready, 'packages': rows, 'invalid_archives': invalid}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('project', type=Path)
    parser.add_argument('feed', type=Path)
    args = parser.parse_args()
    try:
        result = audit(args.project, args.feed)
    except (OSError, ValueError, ET.ParseError):
        print('Invalid project or local feed; see Stage92.fa.md.', file=sys.stderr)
        return 2
    print(json.dumps(result, indent=2))
    return 0 if result['direct_inventory_ok'] else 1


if __name__ == '__main__':
    raise SystemExit(main())
