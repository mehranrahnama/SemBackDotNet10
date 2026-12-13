#!/usr/bin/env python3
"""Cross-check archived NU1603 messages, feed inventory, and resolved graphs."""
import json
import re
import sys
from zipfile import ZipFile

ROOT = 'SemBackDotNet10/migration/verification/'
WARNING = re.compile(
    r'^.*?/(?P<project>[^/]+)\.csproj : warning NU1603: (?P<parent>\S+) (?P<parent_version>\S+)'
    r' depends on (?P<dependency>\S+) \(>= (?P<minimum>[^)]+)\) but (?P=dependency) (?P=minimum)'
    r' was not found\. (?P=dependency) (?P<resolved>\S+) was resolved instead\.(?: \[.*\])?\s*$'
)


def require(value, reason):
    if not value:
        raise ValueError(reason)


def main(path):
    with ZipFile(path) as z:
        def text(name):
            return z.read(ROOT + name).decode('utf-8-sig')

        def obj(name):
            return json.loads(text(name))

        feed = {}
        for package in obj('Stage102.FeedManifest.json'):
            feed.setdefault(package['package'].lower(), set()).add(package['version'])

        def scan(name):
            found = set()
            matches = []
            for line in text(name).splitlines():
                if 'warning NU1603:' not in line:
                    continue
                match = WARNING.fullmatch(line)
                require(match, 'Unrecognized NU1603 line in ' + name)
                if match.groups() not in found:
                    found.add(match.groups())
                    matches.append(match.groupdict())
            return sorted(matches, key=lambda x: (x['project'], x['dependency']))

        output = {'scope': 'archived evidence only; no restore, build, HTTP or SQL executed', 'builds': {}}
        stages = (
            ('application', 'Stage102.Build', 'Stage101.app.Restore.log', 'Stage101.app.Assets.json'),
            ('mvc_probe', 'Stage102.probe.Build', 'Stage102.probe.Restore.log', 'Stage102.probe.Assets.json'),
        )
        for label, build, restore, asset in stages:
            audit = obj(build + 'Audit.json')
            rows = scan(build + '.log')
            require(rows == scan(restore), label + ': restore/build mismatch')
            require(audit['diagnostic_counts_cross_checked'] and len(rows) == audit['warnings_by_code']['NU1603'], label + ': audited count mismatch')
            graphs = obj(asset)
            selections = {}
            for key, graph in sorted(graphs.items()):
                versions = dict(p.rsplit('/', 1) for p in graph['packages'])
                selections[key] = {p: versions[p] for p in ('MiNET', 'Microsoft.TestPlatform.ObjectModel', 'Newtonsoft.Json')}
                for p, v in selections[key].items():
                    require(v in feed[p.lower()], label + ': graph version missing from feed')
            for r in rows:
                key = {'SemBackDotNet10': 'SemBackDotNet10', 'Stage98MvcProbe': 'Probe'}[r['project']]
                require(selections[key][r['dependency']] == r['resolved'], label + ': resolved version mismatch')
                require(selections[key][r['parent']] == r['parent_version'], label + ': parent version mismatch')
                available = feed[r['dependency'].lower()]
                require(r['minimum'] not in available and r['resolved'] in available, label + ': inconsistent feed inventory')
                r['feed_versions'] = sorted(available)
            output['builds'][label] = {
                'unique_nu1603': len(rows), 'graph_selections': selections, 'diagnostics': rows,
                'build_log': build + '.log', 'restore_log': restore, 'graph_summary': asset,
            }
    print(json.dumps(output, indent=2))


if __name__ == '__main__':
    main(sys.argv[1])
