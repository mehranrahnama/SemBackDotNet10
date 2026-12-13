using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Common.controller;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Options;
using SemBackDotNet10.Controllers;

var results = new List<string>();
foreach (var configured in new[] { false, true })
{
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "Development" });
    builder.Configuration.Sources.Clear();
    builder.Logging.ClearProviders();
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Services.AddAuthentication("fixture").AddScheme<AuthenticationSchemeOptions, FixtureAuth>("fixture", _ => { });
    builder.Services.AddAuthorization(o => o.AddPolicy("SemRequestUriAccess", p => p.RequireClaim("allow", "yes")));
    builder.Services.AddControllers(o => o.Filters.Add<LegacyEndpointAvailabilityFilter>())
        .ConfigureApplicationPartManager(m => { m.FeatureProviders.Clear(); m.FeatureProviders.Add(new ProbeControllers()); });
    var reports = new FixtureReports();
    var timestampsResolved = 0;
    builder.Services.AddScoped<IReportFileTimestamp>(_ => { timestampsResolved++; return new FixtureTimestamp(); });
    if (configured) builder.Services.AddSingleton<IReportControllerService>(reports);
    await using var app = builder.Build();
    app.UsePathBase("/sem");
    app.UseRouting();
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();
    await app.StartAsync();
    using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(app.Urls.Single()) };
    async Task Check(string label, string url, HttpStatusCode status, string? permission = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create("fixture") };
        if (permission != null) req.Headers.Add("X-Fixture-Authorization", permission);
        using var res = await client.SendAsync(req);
        if (res.StatusCode != status) throw new Exception($"{label}: expected {(int)status}, got {(int)res.StatusCode}");
        if (status == HttpStatusCode.ServiceUnavailable)
        {
            using var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            if (res.Headers.CacheControl?.NoStore != true || body.RootElement.EnumerateObject().Count() != 1 ||
                body.RootElement.GetProperty("error").GetString() != "FEATURE_NOT_CONFIGURED") throw new Exception(label + ": response contract");
        }
        if (label == "configured_report_executes" && await res.Content.ReadAsStringAsync() != "redirect:/fixture-result") throw new Exception(label + ": action output");
        results.Add(label);
    }
    const string Ticket = "/sem/api/v1/v1/ticketCreate";
    const string Report = "/sem/api/v1/jasperReport/report";
    const string ValidReport = Report + "?fileFormat=pdf&reportName=fixture";
    if (!configured)
    {
        await Check("challenge_preserved", Ticket, HttpStatusCode.Unauthorized);
        await Check("forbid_preserved", Ticket, HttpStatusCode.Forbidden, "no");
        await Check("ticket_missing_registration", Ticket, HttpStatusCode.ServiceUnavailable, "yes");
        await Check("report_partial_registration", ValidReport, HttpStatusCode.ServiceUnavailable);
        await Check("unknown_route_preserved", "/sem/api/v1/__no_such_route__", HttpStatusCode.NotFound);
        await Check("unrelated_controller_preserved", "/sem/api/v1/__fixture_ok__", HttpStatusCode.OK);
        if (timestampsResolved != 0) throw new Exception("Registration checks must not resolve factories");
        results.Add("no_factory_resolution_for_unavailable_report");
    }
    else
    {
        await Check("model_binding_preserved", Report, HttpStatusCode.BadRequest);
        await Check("configured_report_executes", ValidReport, HttpStatusCode.OK);
        if (reports.Calls != 1) throw new Exception("Only valid request should execute report action");
        results.Add("only_valid_report_executes");
    }
    await app.StopAsync();
}
Console.WriteLine(JsonSerializer.Serialize(new { testHost = "isolated_kestrel", passed = results.Count, results }, new JsonSerializerOptions { WriteIndented = true }));

sealed class ProbeControllers : IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        foreach (var type in new[] { typeof(TicketController), typeof(ReportController), typeof(FixtureController) })
            feature.Controllers.Add(type.GetTypeInfo());
    }
}
sealed class FixtureReports : IReportControllerService
{
    public int Calls { get; private set; }
    public string GenerateReport(string? filter, string fileFormat, string reportName) { Calls++; return "fixture-result"; }
    public byte[] GenerateReportAsByteArray(string? filter, string fileFormat, string reportName) => throw new NotSupportedException();
}
sealed class FixtureTimestamp : IReportFileTimestamp { public string GetPersianTimestamp() => "fixture"; }
sealed class FixtureAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(
        Request.Headers.TryGetValue("X-Fixture-Authorization", out var value)
            ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([new Claim("allow", value.ToString())], Scheme.Name)), Scheme.Name))
            : AuthenticateResult.NoResult());
}
public sealed class FixtureController : ControllerBase
{
    [HttpPost("api/v1/__fixture_ok__")] public IActionResult Echo() => Ok();
}
