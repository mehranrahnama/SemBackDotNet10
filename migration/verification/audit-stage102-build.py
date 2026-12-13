#!/usr/bin/env python3
"""Parse and cross-check the standalone Stage 102 MSBuild result."""
import argparse
from collections import Counter
import json
from pathlib import Path
import re

DIAGNOSTIC = re.compile(r'(?:^|:\s+)(warning|error)\s+([A-Z][A-Z0-9]*\d+):', re.IGNORECASE)
SUMMARY = re.compile(r'^Build (succeeded|FAILED)\.\s*$', re.MULTILINE)


def audit(text, exit_code):
    matches = list(SUMMARY.finditer(text))
    result = {'exit_code': exit_code, 'status': 'inconclusive', 'final_summary_found': bool(matches)}
    if not matches:
        return result
    if len(matches) != 1:
        raise ValueError('Ambiguous build summary')
    m = matches[0]
    tail = text[m.end():]
    totals = re.findall(r'^\s*(\d+) (Warning|Error)\(s\)\s*$', tail, flags=re.MULTILINE)
    if sorted(k for _, k in totals) != ['Error', 'Warning']:
        raise ValueError('Missing or ambiguous diagnostic totals')
    totals = {k.lower(): int(n) for n, k in totals}
    initial = Counter((kind.lower(), code.upper()) for kind, code in DIAGNOSTIC.findall(text[:m.start()]))
    repeated = Counter((kind.lower(), code.upper()) for kind, code in DIAGNOSTIC.findall(tail))
    counts_match = initial == repeated and all(sum(n for (kind, _), n in initial.items() if kind == k) == total for k, total in totals.items())
    status = m[1].lower()
    if (exit_code == 0) != (status == 'succeeded') or not counts_match or ((totals['error'] == 0) != (status == 'succeeded')):
        raise ValueError('Exit, Build summary, or warning/error counts disagree')
    result.update(status=status, **{f'{k}_count': n for k, n in totals.items()}, diagnostic_counts_cross_checked=True)
    for kind in ('warning', 'error'):
        result[f'{kind}s_by_code'] = {code: n for (k, code), n in sorted(initial.items()) if k == kind}
    warnings = result['warnings_by_code']
    result['warning_class_counts'] = {key: sum(n for code, n in warnings.items() if code.startswith(prefix)) for key, prefix in [('compiler', 'CS'), ('nuget', 'NU')]}
    result['warning_class_counts']['other'] = totals['warning'] - sum(result['warning_class_counts'].values())
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('log', type=Path)
    parser.add_argument('exit_file', type=Path)
    opts = parser.parse_args()
    print(json.dumps(audit(opts.log.read_text(), int(opts.exit_file.read_text())), indent=2))


if __name__ == '__main__':
    main()
