#!/usr/bin/env python3
"""Choose the smallest inclusive stable lower bound satisfying all observed parents."""
import argparse
import json
from pathlib import Path
import re


def version(text):
    if not re.fullmatch(r'(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){1,3}', text):
        raise ValueError(f'unsupported stable version: {text}')
    parts = tuple(map(int, text.split('.')))
    return parts + (0,) * (4 - len(parts))


def bounds(spec):
    spec = spec.strip()
    if spec.startswith('[') and spec.endswith(']') and ',' not in spec:
        v = version(spec[1:-1].strip())
        return v, True, v, True
    if spec[:1] in ('[', '(') and spec[-1:] in (']', ')') and spec.count(',') == 1:
        a, b = map(str.strip, spec[1:-1].split(','))
        return version(a) if a else None, spec[0] == '[', version(b) if b else None, spec[-1] == ']'
    return version(spec), True, None, False


def plan(report):
    selected, blocked, seen = [], [], set()
    for row in report['packages']:
        name = row['id']
        if not re.fullmatch(r'[A-Za-z0-9][A-Za-z0-9._-]*', name) or name.lower() in seen:
            raise ValueError('invalid or duplicate package ID')
        seen.add(name.lower())
        parents = row['requested_by']
        try:
            ranges = [bounds(p['constraint_as_reported']) for p in parents]
            lowers = [lo for lo, _, _, _ in ranges if lo is not None]
            if not lowers:
                raise ValueError('no recorded lower bound')
            v = max(lowers)
            for lo, lo_inc, hi, hi_inc in ranges:
                if lo == v and not lo_inc:
                    raise ValueError('greatest lower bound is exclusive; consult trusted version index')
                if hi is not None and (v > hi or (v == hi and not hi_inc)):
                    raise ValueError('greatest lower bound violates an upper bound')
            normalized = '.'.join(map(str, v[:3] if v[3] == 0 else v))
            selected.append(row | {'candidate_version': normalized})
        except (TypeError, AttributeError, ValueError) as exc:
            blocked.append(row | {'reason': str(exc)})
    return {'scope': 'Download candidates for the observed parent constraints only; not a NuGet resolution or lock file.',
            'selected': selected, 'blocked': blocked}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('constraints', type=Path)
    p.add_argument('--fetch-input', type=Path, help='Output adapter for the Stage 95 downloader')
    args = p.parse_args()
    result = plan(json.loads(args.constraints.read_text(encoding='utf-8')))
    if args.fetch_input is not None:
        adapter = {'packages': [{'id': r['id'], 'requested_by': [{'constraint_as_reported': r['candidate_version']}]}
                                for r in result['selected']]}
        args.fetch_input.write_text(json.dumps(adapter, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(result, indent=2))
    return int(bool(result['blocked']))


if __name__ == '__main__':
    raise SystemExit(main())
