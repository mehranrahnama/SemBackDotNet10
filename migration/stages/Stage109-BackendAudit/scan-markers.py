#!/usr/bin/env python3
"""Conservative marker inventory: direct throw and known explicit disabled workflows only."""
import collections, json, re, sys
from pathlib import Path

root, inventory, output = map(Path, sys.argv[1:])
data=json.loads(inventory.read_text())
routes=data['routes'] if isinstance(data,dict) else [dict(x,route=x['template']) for x in data if x['template']]
ns=re.compile(r'^namespace\s+([\w.]+)\s*[;{]',re.M)
cls=re.compile(r'^\s*(?:(?:public|internal|sealed|partial|abstract|static)\s+)*class\s+(\w+Controller)\b',re.M)
method=re.compile(r'^[ \t]*(?P<mods>(?:(?:public|private|internal|protected|async|static|override|virtual|new|sealed)\s+)*)(?:[\w<>,?.\[\]]+)[ \t]+(?P<name>\w+)\([^;{]*?\)\s*(?:\{|=>)',re.M)
marker=re.compile(r'\bthrow\s+new\s+NotImplementedException\s*\(|\bStatus501NotImplemented\b|\bWorkflowDisabled\s*\(\s*\)')
markers=[]
counts=collections.Counter()
for f in sorted(root.rglob('*.cs')):
    rel=f.relative_to(root)
    if set(rel.parts)&{'migration','obj','bin'}: continue
    raw=f.read_text(encoding='utf-8-sig',errors='replace')
    text=re.sub(r'/\*.*?\*/',lambda m: '\n'*m[0].count('\n'),raw,flags=re.S)
    text=re.sub(r'^[ \t]*//[^\n]*','',text,flags=re.M)
    n=len(re.findall(r'\bthrow\s+new\s+NotImplementedException\s*\(',text))
    if n: counts[rel.parts[0]]+=1
    names=cls.findall(text)
    namespace=ns.search(text)
    if not namespace or len(names)!=1: continue
    controller=namespace[1]+'.'+names[0]
    methods=list(method.finditer(text))
    for i,m in enumerate(methods):
        chunk=text[m.end():methods[i+1].start() if i+1<len(methods) else len(text)]
        hit=marker.search(chunk)
        if not hit or m['name']=='WorkflowDisabled':continue
        matches=[r for r in routes if (r.get('declaringType') or r['controller'])==controller and r['action']==m['name']]
        loc=text.count('\n',0,m.end()+hit.start())+1
        markers.append(dict(file=rel.as_posix(),line=loc,controller=controller,action=m['name'],public='public' in m['mods'].split(),marker=hit[0],routes=[dict(route=r['route'],methods=r['methods']) for r in matches]))
output.write_text(json.dumps(dict(filesWithDirectNotImplementedByDomain=dict(counts),markers=markers),ensure_ascii=False,indent=2)+'\n')
print('Files by domain:',dict(counts))
print('Mapped marker methods:',sum(bool(m['routes']) for m in markers))
print('Unmapped marker methods:',sum(not m['routes'] for m in markers))
