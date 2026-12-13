#!/usr/bin/env python3
"""Summarize the exit code and structured diagnostics from a fresh NuGet assets file."""
import argparse
import json
from pathlib import Path
import re


def summarize(path, exit_code):
    result = {'restore_exit': exit_code, 'status': 'no-assets', 'errors': [],
              'missing_ids': [], 'version_issue_ids': [], 'approximation_warning_ids': [],
              'resolved_packages': []}
    if not path.exists():
        return result
    data = json.loads(path.read_text(encoding='utf-8-sig'))
    if not isinstance(data, dict) or type(data.get('version')) is not int or data['version'] not in (3, 4):
        raise ValueError('Unsupported assets format')
    logs, targets = data.get('logs', []), data.get('targets')
    if not isinstance(logs, list) or not isinstance(targets, dict):
        raise ValueError('Invalid logs or targets')
    id_pattern = re.compile(r'[A-Za-z0-9._-]+')
    missing, versions, approximations, packages = set(), set(), set(), set()
    for row in logs:
        if not isinstance(row, dict) or not isinstance(row.get('level'), str):
            raise ValueError('Invalid diagnostic')
        code = row.get('code')
        if not isinstance(code, str) or not re.fullmatch(r'NU\d{4}', code):
            code = 'unknown'
        package = row.get('libraryId')
        if not isinstance(package, str) or not id_pattern.fullmatch(package):
            package = None
        if row['level'].casefold() == 'warning' and code == 'NU1603' and package:
            approximations.add(package)
        if row['level'].casefold() != 'error':
            continue
        result['errors'].append({'code': code, 'library_id': package})
        if package and code == 'NU1101':
            missing.add(package)
        if package and code in {'NU1102', 'NU1103', 'NU1107', 'NU1605'}:
            versions.add(package)
    graph = targets.get('net10.0')
    if isinstance(graph, dict):
        for key, node in graph.items():
            if not isinstance(node, dict):
                raise ValueError('Invalid target node')
            if node.get('type') == 'package':
                packages.add(key)
    result['missing_ids'] = sorted(missing, key=str.casefold)
    result['version_issue_ids'] = sorted(versions, key=str.casefold)
    result['approximation_warning_ids'] = sorted(approximations, key=str.casefold)
    result['resolved_packages'] = sorted(packages, key=str.casefold)
    if exit_code == 0 and not result['errors'] and packages:
        result['status'] = 'resolved-net10.0'
    elif result['errors'] or exit_code != 0:
        result['status'] = 'restore-not-successful'
    else:
        result['status'] = 'inconclusive'
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('assets', type=Path)
    parser.add_argument('--restore-exit', required=True, type=int)
    args = parser.parse_args()
    if not 0 <= args.restore_exit <= 255:
        parser.error('Expected an exit code from 0 to 255')
    try:
        result = summarize(args.assets, args.restore_exit)
    except (OSError, ValueError):
        parser.exit(2, 'Could not read supported NuGet assets.\n')
    print(json.dumps(result, indent=2))
    return 0 if result['status'] == 'resolved-net10.0' else 1


if __name__ == '__main__':
    raise SystemExit(main())
