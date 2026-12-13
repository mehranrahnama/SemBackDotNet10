using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using SemBackDotNet10.service.impl;
using SortDirection = SemBackDotNet10.Common.enums.SortDirection;
using ServiceSortDirection = SemBackDotNet10.service.impl.SortDirection;

namespace SemBackDotNet10.Controllers;

[ApiController]
[Route("api/v1")]
public class UserController(UserDetailsReader details, UserPageReader pages, IUserDirectory directory) : ControllerBase
{
    // The Java-compatible routes remain discoverable, but the unverified service is not invoked.
    private IActionResult WorkflowDisabled() => StatusCode(StatusCodes.Status501NotImplemented,
        new { error = "USER_WORKFLOW_DISABLED" });
    private const int MaxPageSize = 200;
    private static bool IsInvalidPage(int page, int size) =>
        page < 0 || size <= 0 || (long)page * Math.Min(size, MaxPageSize) > int.MaxValue;

    private static ServicePageRequest Page(int page, int size, string? orderBy, SortDirection? direction)
        => new(page, Math.Min(size, MaxPageSize), direction is null || string.IsNullOrWhiteSpace(orderBy) ? "Id" : orderBy,
            direction == SortDirection.Desc && !string.IsNullOrWhiteSpace(orderBy) ? ServiceSortDirection.Descending : ServiceSortDirection.Ascending);

    [HttpPost("user/page/{levelId:long}")]
    [HttpPost("user/page/forMenu/{levelId:long}")]
    [CheckAccess]
    public async Task<IActionResult> GetAll(long levelId, [FromQuery] int page, [FromQuery] int size,
        [FromQuery] string? orderBy, [FromQuery] SortDirection? direction, CancellationToken ct,
        [FromBody] JsonElement? body = null)
    {
        if (IsInvalidPage(page, size)) return BadRequest("Invalid page or size.");
        string? filter = null;
        if (body is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty("filter", out var property))
        {
            if (property.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) return BadRequest("Invalid filter.");
            filter = property.ValueKind == JsonValueKind.String ? property.GetString() : null;
        }
        else if (body is { ValueKind: JsonValueKind.String } stringValue) filter = stringValue.GetString();
        else if (body is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Object) }) return BadRequest("Invalid request body.");
        return Ok(await pages.FindAllAsync(filter, levelId, Page(page, size, orderBy, direction), ct));
    }

    [HttpPut("user")]
    [CheckAccess]
    public IActionResult Update([FromBody] UserDto dto) => WorkflowDisabled();

    [HttpGet("user/CountActiveUsers/{planId:long}")]
    [CheckAccess]
    public IActionResult CountActiveUsers(long planId) => WorkflowDisabled();

    [HttpGet("user/details/{accountName}")]
    [CheckAccess]
    public async Task<IActionResult> GetDetails(string accountName, CancellationToken ct)
    {
        var user = await details.GetAsync(accountName, ct);
        return user is null ? Forbid() : Ok(user);
    }

    [HttpPost("user/create")]
    [CheckAccess]
    public IActionResult Create([FromBody] UserDto dto) => WorkflowDisabled();

    [HttpDelete("user/{id:long}")]
    [CheckAccess]
    public IActionResult Delete(long id) => WorkflowDisabled();

    [HttpPost("user/tashilgar")]
    [CheckAccess]
    public async Task<IActionResult> GetTashilgar([FromQuery] int page, [FromQuery] int size,
        [FromQuery] string? orderBy, [FromQuery] SortDirection? direction, CancellationToken ct,
        [FromBody] JsonElement? body = null)
        => await PageByRole("Tashilgar", body, page, size, orderBy, direction, ct);

    [HttpPost("user/modir")]
    [CheckAccess]
    public async Task<IActionResult> GetModir([FromQuery] int page, [FromQuery] int size,
        [FromQuery] string? orderBy, [FromQuery] SortDirection? direction, CancellationToken ct,
        [FromBody] JsonElement? body = null)
        => await PageByRole("Modiriat", body, page, size, orderBy, direction, ct);

    private async Task<IActionResult> PageByRole(string role, JsonElement? body, int page, int size,
        string? orderBy, SortDirection? direction, CancellationToken ct)
    {
        if (IsInvalidPage(page, size))
            return BadRequest("Invalid page or size.");
        if (!string.IsNullOrWhiteSpace(orderBy) && orderBy.ToLowerInvariant() is not ("id" or "userid" or "namef" or "familyf" or "username"))
            return BadRequest("Unknown sort property.");
        var value = body.GetValueOrDefault();
        if (value.ValueKind == JsonValueKind.Object)
            value = value.TryGetProperty("filter", out var filter) ? filter : default;
        if (value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.String))
            return BadRequest("Invalid filter.");
        return Ok(await directory.PageByRoleAsync(role, value.ValueKind == JsonValueKind.String ? value.GetString() : null,
            Page(page, size, orderBy, direction), ct));
    }

    public sealed record UnlockRequest(long? UserId);

    [HttpPost("user/unlock")]
    [CheckAccess]
    public IActionResult Unlock([FromBody] UnlockRequest request) =>
        request.UserId is null ? BadRequest("UserId is required.") : WorkflowDisabled();

    [HttpPost("synchronize/active")]
    [CheckAccess]
    public IActionResult SynchronizeActiveUsers() => WorkflowDisabled();
}
