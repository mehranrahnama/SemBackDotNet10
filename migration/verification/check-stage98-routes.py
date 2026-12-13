#!/usr/bin/env python3
"""Check the five Stage 89 method/template pairs in local MVC descriptors only."""
import argparse
import json
from pathlib import Path

CASES = (
    ('POST', 'api/v1/measureActPlan/page'),
    ('POST', 'api/v1/measureActPlan/measure-progress/page'),
    ('POST', 'api/v1/actionActPlan/page/progress'),
    ('POST', 'api/v1/actionPlan-by-object/page'),
    ('GET', 'api/v1/cartable/page'),
)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('descriptors', type=Path)
    rows = json.loads(p.parse_args().descriptors.read_text(encoding='utf-8'))
    if not isinstance(rows, list) or not rows:
        p.error('expected a non-empty MVC descriptor array')
    checks = []
    for method, template in CASES:
        matches = [r for r in rows if isinstance(r['template'], str)
                   and r['template'].strip('/').casefold() == template.casefold()
                   and method in r['methods']]
        checks.append({'method': method, 'template': template, 'matches': matches})
    report = {'scope': 'Local MVC attribute descriptors, not live routing. No PathBase, proxy or request execution.',
              'descriptor_count': len(rows), 'checks': checks}
    print(json.dumps(report, indent=2))
    return int(any(len(c['matches']) != 1 for c in checks))


if __name__ == '__main__':
    raise SystemExit(main())
