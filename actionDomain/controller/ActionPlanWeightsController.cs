using System.Data;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.Controllers;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.actionDomain.controller;

[ApiController]
[Authorize]
[Route("api/v1/actionPlan/weights")]
public sealed class ActionPlanWeightsController(ServiceRuntime runtime, TenantContext tenant,
    PlaningLevelUserServiceImpl levels) : ControllerBase
{
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public sealed class WeightInput
    {
        public long Id { get; set; }
        public decimal? Weight { get; set; }
    }

    [HttpPut]
    [CheckAccess]
    public async Task<IActionResult> Update([FromBody] List<WeightInput?> changes, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        if (changes.Count == 0 || changes.Any(item => item is null || item.Id <= 0 ||
            item.Weight is null or <= -10000m or >= 10000m))
            return BadRequest(new { message = "شناسه و وزن معتبر برای هر اقدام الزامی است." });

        var updates = changes.Select(item => item!).GroupBy(item => item.Id).Select(group => group.Last()).ToArray();
        try
        {
            var found = await runtime.TransactionAsync(async () =>
            {
                var targetLevels = new Dictionary<long, long>();
                foreach (var entry in updates.OrderBy(item => item.Id))
                {
                    var levelId = await runtime.Db.Database.SqlQuery<long>($"""
                        SELECT CAST(levels.levelid AS bigint) AS Value
                        FROM dbo.tblactionplan actions WITH (UPDLOCK, HOLDLOCK)
                        JOIN dbo.tblplaninglevel levels ON levels.levelid = actions.levelid
                        WHERE actions.actionplanid = {entry.Id} AND levels.tenantid = {tenant.TenantId}
                        """).SingleOrDefaultAsync(ct);
                    if (levelId == 0) return false;
                    targetLevels.Add(entry.Id, levelId);
                }

                foreach (var levelId in targetLevels.Values.Distinct())
                    await levels.HasAccessInLevelIdAsync(levelId, runtime.User.Id, ct);

                foreach (var entry in updates)
                {
                    var weight = new SqlParameter("@weight", SqlDbType.Decimal)
                    {
                        Precision = 8, Scale = 4, Value = entry.Weight!.Value
                    };
                    var updated = await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE actions SET weight = {weight}
                        FROM dbo.tblactionplan actions
                        JOIN dbo.tblplaninglevel levels ON levels.levelid = actions.levelid
                        WHERE actions.actionplanid = {entry.Id} AND levels.levelid = {targetLevels[entry.Id]}
                          AND levels.tenantid = {tenant.TenantId}
                        """, ct);
                    if (updated != 1) throw new InvalidOperationException("Action plan changed during the weight update.");
                }
                return true;
            }, ct);
            return found ? Ok() : NotFound();
        }
        catch (UnAuthorizedException)
        {
            return Forbid();
        }
    }
}
