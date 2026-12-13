#!/usr/bin/env python3
"""Summarize Stage 98 Build diagnostics and check archived package coverage offline."""
import argparse
from collections import Counter
import json
from pathlib import Path
import re

WARNING = re.compile(r'^(?P<path>.*?): warning (?P<code>[A-Z]+\d+):')
TOTAL = re.compile(r'^\s*(\d+) Warning\(s\)\s*$', re.MULTILINE)
PACKAGE_ARCHIVE = re.compile(r'[a-z0-9_.+\-]+\.nupkg', re.ASCII)
LIBRARY = re.compile(r'[A-Za-z0-9_.+\-]+/[A-Za-z0-9_.+\-]+', re.ASCII)


def inventory(feed, app, probe):
    def package_libs(path):
        libs = json.loads(path.read_text(encoding='utf-8'))['libraries']
        return sorted(k for k, v in libs.items() if v.get('type') == 'package')
    return {'feed_archives': sorted(p.name.lower() for p in feed.glob('*.nupkg') if p.is_file()),
            'app': package_libs(app), 'probe': package_libs(probe)}


def report(text, inv):
    primary, marker, summary = text.partition('\nBuild succeeded.')
    if not marker or not re.search(r'^\s*0 Error\(s\)\s*$', summary, re.MULTILINE):
        raise ValueError('expected successful Build log with zero errors')
    total = TOTAL.findall(summary)
    primary = [m['code'] for line in primary.splitlines() if (m := WARNING.match(line))]
    repeated = [m['code'] for line in summary.splitlines() if (m := WARNING.match(line))]
    count = Counter(primary)
    if len(total) != 1 or len(primary) != int(total[0]) or count != Counter(repeated):
        raise ValueError('warning counts disagree with the MSBuild summary')
    archives = inv['feed_archives']
    if (not isinstance(archives, list) or not archives or not all(PACKAGE_ARCHIVE.fullmatch(x) for x in archives)
            or len(archives) != len(set(archives))):
        raise ValueError('invalid archive inventory')
    result = {'build_warning_count': len(primary), 'build_error_count': 0,
              'warnings_by_code': dict(sorted(count.items(), key=lambda x: (-x[1], x[0]))),
              'compiler_warning_count': sum(n for code, n in count.items() if code.startswith('CS')),
              'nuget_warning_count': sum(n for code, n in count.items() if code.startswith('NU')),
              'reported_in_build_output_and_repeated_in_summary': True,
              'local_feed_archive_count': len(archives), 'runtime_inventory_comparison': {}}
    names = set(archives)
    for scope in ('app', 'probe'):
        libs = inv[scope]
        if (not isinstance(libs, list) or not libs or not all(LIBRARY.fullmatch(x) for x in libs)
                or len(libs) != len(set(x.lower() for x in libs))):
            raise ValueError('invalid runtime library inventory')
        result['runtime_inventory_comparison'][scope] = {
            'library_count': len(libs),
            'not_found_in_feed_by_archive_filename': sorted(x for x in libs if x.lower().replace('/', '.')+'.nupkg' not in names),
        }
    return result


def main():
    p = argparse.ArgumentParser(description=__doc__)
    s = p.add_subparsers(dest='action', required=True)
    i = s.add_parser('snapshot')
    for name in ('feed','app_deps','probe_deps'):
        i.add_argument(name, type=Path)
    r = s.add_parser('report')
    r.add_argument('build_log', type=Path)
    r.add_argument('inventory_json', type=Path)
    opts = p.parse_args()
    try:
        data = (inventory(opts.feed, opts.app_deps, opts.probe_deps) if opts.action == 'snapshot' else
                report(opts.build_log.read_text(encoding='utf-8'), json.loads(opts.inventory_json.read_text(encoding='utf-8'))))
    except (OSError, ValueError, TypeError, KeyError, AttributeError):
        p.exit(2, 'Unexpected Build log or package inventory; see Stage100.fa.md.\n')
    print(json.dumps(data, indent=2))


if __name__ == '__main__':
    main()
