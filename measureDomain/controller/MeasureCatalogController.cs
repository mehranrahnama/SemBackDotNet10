using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SemBackDotNet10.Controllers;

namespace SemBackDotNet10.measureDomain.controller;

[ApiController]
[Route("api/v1")]
public sealed class MeasureCatalogController : ControllerBase
{
    // Keep the Java-compatible route and access policy, but do not invoke the
    // pending importer: it can persist a unit before a later step fails.
    [HttpGet("measureCatalog/insertHamsooMeasure")]
    [CheckAccess]
    public IActionResult InsertHamsooMeasure() => StatusCode(StatusCodes.Status501NotImplemented,
        new { error = "HAMSOO_MEASURE_IMPORT_DISABLED" });
}
