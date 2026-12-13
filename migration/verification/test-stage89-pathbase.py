#!/usr/bin/env python3
"""Prove PathBase ordering with ASP.NET Core, no app dependencies or SQL."""
import os
import shutil
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
source = (ROOT / 'Program.cs').read_text(encoding='utf-8-sig')
start = source.index('var pathBase = builder.Configuration["Application:PathBase"];')
end = source.index('if (builder.Configuration.GetValue("Application:UseHttpsRedirection"', start)
block = source[start:end]
assert 'app.UseRouting();' not in block, 'Update the comparison for the new application baseline'
assert source.index('app.UsePathBase(pathBase)') < source.index('app.UseCors("SEM")') < source.index('app.UseAuthentication();') < source.index('app.UseAuthorization();')
routes = [
    ('POST', 'api/v1/measureActPlan/page', 'measureDomain/controller/MeasureActPlanPageController.cs'),
    ('POST', 'api/v1/measureActPlan/measure-progress/page', 'measureDomain/controller/MeasureProgressPageController.cs'),
    ('POST', 'api/v1/actionActPlan/page/progress', 'actionDomain/controller/ActionProgressPageController.cs'),
    ('POST', 'api/v1/actionPlan-by-object/page', 'actionDomain/controller/ActionPlanByObjectController.cs'),
    ('GET', 'api/v1/cartable/page', 'Common/controller/CartableController.cs'),
]
for method, route, path in routes:
    controller = (ROOT / path).read_text(encoding='utf-8-sig')
    verb = 'Http' + method.title()
    direct = f'[{verb}("{route}")]'
    scoped = f'[Route("{route}")]' in controller and f'[{verb}]' in controller
    first, version, leaf = route.split('/', 2)
    combined = f'[Route("{first}/{version}")]' in controller and f'[{verb}("{leaf}")]' in controller
    assert direct in controller or scoped or combined, f'Route missing from {path}: {route}'
    assert '[Authorize' in controller or '[CheckAccess]' in controller, f'Authorization marker missing from {path}'

maps = '\n'.join(
    f'app.Map{verb.title()}("/{route}", (HttpContext c) => Results.Text(c.Request.PathBase.Value ?? "")).RequireAuthorization();'
    for verb, route, _ in routes
)
cases = ',\n'.join(f'    ("{verb}", "/{route}")' for verb, route, _ in routes)
program = r'''
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Configuration["Application:PathBase"] = "/sem";
builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, ProbeAuth>("test", _ => {});
builder.Services.AddAuthorization();
await using var app = builder.Build();
@BLOCK@
app.UseAuthentication();
app.UseAuthorization();
@MAPS@
await app.StartAsync();
var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(5) };
var configured = Environment.GetEnvironmentVariable("STAGE89_VARIANT") != "unconfigured";
foreach (var (verb, route) in new (string, string)[] {
@CASES@
})
{
    await Check(verb, route, true, HttpStatusCode.OK, "");
    await Check(verb, "/sem" + route, true, configured ? HttpStatusCode.OK : HttpStatusCode.NotFound, "/sem");
    await Check(verb, "/sem" + route, false, configured ? HttpStatusCode.Unauthorized : HttpStatusCode.NotFound);
}
await Check("GET", "/sem/api/v1/nonexistent", true, HttpStatusCode.NotFound);
await Check("GET", "/semaphore/api/v1/cartable/page", true, HttpStatusCode.NotFound);
await Check("PUT", "/sem/api/v1/cartable/page", true, configured ? HttpStatusCode.MethodNotAllowed : HttpStatusCode.NotFound);
await app.StopAsync();

async Task Check(string method, string path, bool authenticated, HttpStatusCode expected, string? pathBase = null)
{
    using var request = new HttpRequestMessage(new HttpMethod(method), path);
    if (authenticated) request.Headers.Authorization = new AuthenticationHeaderValue("Probe");
    using var response = await client.SendAsync(request);
    if (response.StatusCode != expected || (expected == HttpStatusCode.OK && pathBase != await response.Content.ReadAsStringAsync()))
        throw new InvalidOperationException($"{method} {path}: expected {(int)expected}, got {(int)response.StatusCode}");
    Console.WriteLine($"{method} {path} authenticated={authenticated} -> {(int)response.StatusCode}");
}

sealed class ProbeAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(
        Request.Headers.Authorization.ToString() == "Probe"
            ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("test")), "test"))
            : AuthenticateResult.NoResult());
}
'''
with tempfile.TemporaryDirectory(prefix='stage89-routing-') as tmp:
    work = Path(tmp)
    dotnet = shutil.which('dotnet') or 'dotnet'
    sdk_version = subprocess.check_output([dotnet, '--version'], text=True, timeout=20).strip()
    root = Path(dotnet).resolve().parent
    compiler = root / 'sdk' / sdk_version / 'Roslyn/bincore/csc.dll'
    dotnet_ref, aspnet_ref = [max((root / 'packs' / pack).glob('10.*/ref/net10.0'), key=lambda p: tuple(map(int, p.parents[1].name.split('.'))))
                              for pack in ('Microsoft.NETCore.App.Ref', 'Microsoft.AspNetCore.App.Ref')]
    references = [f'-r:{p}' for directory in (dotnet_ref, aspnet_ref) for p in directory.glob('*.dll')]
    (work / 'Probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.AspNetCore.App","version":"10.0.0"}]}}', encoding='utf-8')
    for variant, snippet in [('baseline', block), ('explicit', block + '\napp.UseRouting();'),
                             ('unconfigured', 'builder.Configuration["Application:PathBase"] = null;\n' + block)]:
        print(f'=== {variant} ===', flush=True)
        (work / 'Program.cs').write_text(program.replace('@BLOCK@', snippet).replace('@MAPS@', maps).replace('@CASES@', cases), encoding='utf-8')
        subprocess.run([dotnet, str(compiler), '-nologo', '-nullable:enable', '-out:Probe.dll', *references, 'Program.cs'],
                       cwd=work, check=True, timeout=45)
        subprocess.run([dotnet, 'Probe.dll'], cwd=work, check=True, timeout=30,
                       env={**os.environ, 'STAGE89_VARIANT': variant})
print('PASS: HTTP routing regression; probe endpoints only, no application database or authorization claims.')
