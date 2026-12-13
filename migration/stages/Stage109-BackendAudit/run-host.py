#!/usr/bin/env python3
"""Run the Stage108 app locally with synthetic settings only; no domain action is invoked."""
import json, os, re, subprocess, sys, tempfile, time
from pathlib import Path
from urllib.request import Request, ProxyHandler, build_opener
from urllib.error import HTTPError

assembly, hook, out = (Path(x).resolve() for x in sys.argv[1:])
out.mkdir(parents=True, exist_ok=True)
http = build_opener(ProxyHandler({}))
with tempfile.TemporaryDirectory(prefix='sem109-content-') as root:
    env = {'PATH': os.environ['PATH'], 'HOME': root, 'DOTNET_CLI_HOME': root,
           'DOTNET_CLI_TELEMETRY_OPTOUT':'1', 'DOTNET_STARTUP_HOOKS':str(hook),
           'ASPNETCORE_ENVIRONMENT':'Development', 'DOTNET_ENVIRONMENT':'Development',
           'SEM_AUDIT_OUT':str(out/'HostInventory.json'),
           'ConnectionStrings__DefaultConnection':'Server=tcp:127.0.0.1,1;Database=AuditNeverConnect;Integrated Security=true;Encrypt=true',
           'Database__ApplyEfMigrationsOnStartup':'false','DependencyInjection__DeferValidationInDevelopment':'false',
           'Security__DefaultTenantName':'audit-fixture','Cors__Origins__0':'https://sem-front.invalid',
           'Application__PathBase':'/sem','Application__UseHttpsRedirection':'false'}
    dest = out/'HostInventory.json'
    dest.unlink(missing_ok=True)
    log = Path(root)/'host.log'
    with log.open('w') as stream:
        p=subprocess.Popen(['dotnet', str(assembly), '--contentRoot',root,'--urls','http://127.0.0.1:0'], cwd=root, env=env, stdout=stream, stderr=stream)
        try:
            for _ in range(1500):
                text=log.read_text()
                match=re.search(r'Now listening on: (http://127\.0\.0\.1:\d+)',text)
                if p.poll() is not None:
                    raise RuntimeError('Strict host exited: '+text[:1100])
                if match and dest.is_file(): break
                time.sleep(.1)
            else: raise RuntimeError('Timed out: '+text[-700:])
            base=match[1]
            def request(path, method, headers=None):
                try: resp=http.open(Request(base+path, method=method, headers=headers or {}),timeout=45)
                except HTTPError as ex: resp=ex
                with resp:
                    return resp.status,resp.headers,resp.read()
            checks=[]
            for path in ['/sem/api/v1/auth/login','/api/v1/auth/login','/sem/api/v1/__audit_non_route__']:
                s,h,_=request(path,'OPTIONS',{'Origin':'https://sem-front.invalid','Access-Control-Request-Method':'POST','Access-Control-Request-Headers':'content-type'})
                checks.append(dict(path=path, method='OPTIONS',requestedMethod='POST',status=s,allowOrigin=h.get('Access-Control-Allow-Origin'),allowMethods=h.get('Access-Control-Allow-Methods')))
            (out/'HostChecks.json').write_text(json.dumps(dict(strictStartup='passed',openApi='not_requested_in_final_run: tenant middleware can access the database',cors=checks),indent=2)+'\n')
        finally:
            p.terminate()
            try: p.wait(timeout=6)
            except subprocess.TimeoutExpired: p.kill(); p.wait()
