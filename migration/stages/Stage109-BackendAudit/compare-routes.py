#!/usr/bin/env python3
"""Compare METHOD/path only. The supplied paths must use canonical {name} placeholders, not real IDs."""
import json, re, sys
from pathlib import Path

inventory, markers, expected, result = map(Path, sys.argv[1:])
def load(p): return json.loads(p.read_text())
def shape(s):
    s=s.strip().strip('/').casefold()
    if s.startswith('sem/'): s=s[4:]
    return re.sub(r'\{[^{}]+\}', '{}', s)
host=load(inventory)
rows=host['routes']
activation={c['controller']:c['ok'] for c in host['controllers']}
marked={(m['controller'],m['action']):m for m in load(markers)['markers'] if m['routes']}
checks=[]
for call in load(expected):
    path,method=call['path'],call['method'].upper()
    if not path.startswith('/') or re.search(r'[?#\s]',path): raise ValueError('Use paths only without query, fragments, or whitespace')
    candidates=[r for r in rows if shape(r['route'])==shape(path)]
    matches=[r for r in candidates if not r['methods'] or method in r['methods']]
    states=['mapped_stub' if (r['declaringType'],r['action']) in marked else 'mapped_only' for r in matches]
    status=('not_mapped' if not candidates else 'method_not_mapped') if not matches else ('multiple_candidates' if len(matches)>1 else states[0])
    checks.append(dict(method=method,path=path,status=status,actions=[dict(route=r['route'],methods=r['methods'],controller=r['controller'],action=r['action'],constructorActivates=activation.get(r['controller']),state=state) for r,state in zip(matches,states)]))
result.write_text(json.dumps(checks,ensure_ascii=False,indent=2)+'\n')
