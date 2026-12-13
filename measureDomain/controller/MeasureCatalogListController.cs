using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Base.model.dto;
using SemBackDotNet10.Controllers;
using SemBackDotNet10.measureDomain.controller.dto.measureCatalogDtos;
using SemBackDotNet10.measureDomain.model.dto;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;
using global::Common.utils;
using global::Common.utils.userRoles;

namespace SemBackDotNet10.measureDomain.controller;

[ApiController]
[Route("api/v1/measureCatalog")]
public sealed class MeasureCatalogListController(ServiceRuntime runtime, TenantContext tenant,
    PlaningLevelUserServiceImpl levels, UserRolesHelpers roles) : ControllerBase
{
    // Java projects only Id and MeasureName, then serializes the whole DTO with its defaults.
    public sealed class ListItem : MeasureCatalogDto
    {
        public byte MeasureConfirmNahaeeStatus => 20;
    }

    public sealed record Row
    {
        public long Id { get; init; }
        public string? MeasureName { get; init; }
    }

    [HttpPost]
    [CheckAccess]
    public async Task<IActionResult> List([FromBody] MeasureCatalogRequestDto input, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        if (input.LevelId is not long levelId || levelId <= 0)
            return BadRequest(new { message = "شناسه سطح برنامه‌ریزی معتبر نیست." });

        var owner = await runtime.Db.Database.SqlQuery<string>($"""
            SELECT t.TenantName AS [Value]
            FROM dbo.tblPlaningLevel l
            JOIN dbo.tblTenant t ON t.TenantId = l.TenantId
            WHERE l.LevelId = {levelId} AND l.TenantId = {tenant.TenantId}
            """).SingleOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(owner)) return NotFound();
        try { await levels.HasAccessInLevelIdAsync(levelId, runtime.User.Id, ct); }
        catch (UnAuthorizedException) { return Forbid(); }

        var name = owner.Trim().ToUpperInvariant();
        var isHolding = name == TenantNameConstants.TENANT_HOLDING;
        byte measureType = input.MeasureType ?? 0;
        var facilitator = isHolding ? null : roles.GetUserIdIfIsFacilitator(name);
        var rows = await runtime.Db.Database.SqlQuery<Row>($"""
            SELECT CAST(c.DimMeasureCatalogId AS bigint) AS Id, r.MeasureName AS MeasureName
            FROM dbo.tblDimMeasureCatalog c
            JOIN dbo.tblPlaningLevel l ON l.LevelId = c.LevelId
            LEFT JOIN dbo.tblDimMeasureReporsitory r ON r.DimMeasureRepositoryId = c.DimMeasureCatalogRepositoryId
            WHERE c.LevelId = {levelId} AND l.TenantId = {tenant.TenantId}
              AND ({isHolding} = 0 OR r.MeasureType = {measureType})
              AND ({facilitator} IS NULL OR c.Tashilgar = {facilitator} OR c.TashilgarHamkar = {facilitator})
            """).OrderBy(row => row.Id).ToListAsync(ct);
        var content = rows.Select(row => new ListItem { Id = row.Id, MeasureName = row.MeasureName }).ToList();
        return Ok(new SearchDto.Builder()
            .content(content)
            .totalElements(content.Count)
            .totalPages(1)
            .currentPage(0)
            .pageSize(content.Count)
            .build());
    }
}
