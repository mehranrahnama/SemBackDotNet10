using System.Globalization;
using Common.model.entity;
using Common.service.interf;
using Common.utils.cartable;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;

namespace Common.service.impl;

public sealed class CartableMeasureCatalogQueries(SemDbContext db)
{
    public async Task<IReadOnlyList<Cartable>> QueryAsync(CartableBranch branch, long tenantId, long? userId,
        string? filter, bool? completed, CancellationToken cancellationToken)
    {
        if (branch is not (CartableBranch.MeasureCatalog or CartableBranch.DeletedMeasureCatalog))
            throw new ArgumentOutOfRangeException(nameof(branch));
        if (tenantId <= 0 || userId is null or <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var deleted = branch == CartableBranch.DeletedMeasureCatalog;
        var operation = deleted ? "delete" : "create";
        var prefix = deleted ? CartableTaskPrefix.DELETE_MEASURE_CATALOG : CartableTaskPrefix.CREATE_MEASURE_CATALOG;
        var rows = await db.Database.SqlQuery<CartableMeasureCatalogRow>($"""
            SELECT CAST(c.DimMeasureCatalogId AS bigint) AS EntityId,
                   CAST(l.LevelId AS bigint) AS LevelId, l.DesLevel,
                   repo.MeasureName, facilitator.NameF AS FacilitatorName, facilitator.FamilyF AS FacilitatorFamily,
                   manager.NameF AS ManagerName, manager.FamilyF AS ManagerFamily,
                   c.modifiedDate AS SentDate, c.createdDate AS CreatedDate, c.taskUrl AS TaskUrl,
                   CAST(c.confirmStatus AS bigint) AS ConfirmStatus, role.RoleDes,
                   CAST(COALESCE(assignment.AssigneeId, {userId}) AS bigint) AS AssigneeId
            FROM dbo.tblCartableStatus cs
            JOIN dbo.tblRoles role ON role.RoleId = cs.FromRoleId
            JOIN dbo.tblDimMeasureCatalog c ON c.IsDeleted = {deleted} AND c.taskUrl IS NOT NULL
            JOIN dbo.tblPlaningLevel l ON l.LevelId = c.LevelId AND l.TenantId = {tenantId}
            JOIN dbo.tblDimMeasureReporsitory repo ON repo.DimMeasureRepositoryId = c.DimMeasureCatalogRepositoryId
            LEFT JOIN dbo.tblUser facilitator ON facilitator.UserId = c.Tashilgar AND facilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser manager ON manager.UserId = c.Modir AND manager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeFacilitator ON committeeFacilitator.UserId = l.Facilitator AND committeeFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeResponsible ON committeeResponsible.UserId = l.ResponsibleId AND committeeResponsible.TenantId = {tenantId}
            CROSS APPLY (SELECT CASE
                WHEN role.RoleName = 'Tashilgar' AND facilitator.UserId IS NOT NULL THEN facilitator.UserId
                WHEN role.RoleName = 'Modiriat' AND manager.UserId IS NOT NULL THEN manager.UserId
                WHEN role.RoleName = 'DabirComite' AND committeeFacilitator.UserId IS NOT NULL THEN committeeFacilitator.UserId
                WHEN role.RoleName = 'RaeesComite' AND committeeResponsible.UserId IS NOT NULL THEN committeeResponsible.UserId
                ELSE NULL END AS AssigneeId) assignment
            WHERE cs.EntityName = 'MeasureCatalog' AND cs.OperationType = {operation} AND cs.OutCome = 'confirm'
              AND (({completed == true} = 1 AND cs.ToRoleId IS NULL AND c.confirmStatus = cs.NewStatus)
                OR (({completed == true} = 0 OR cs.ToRoleId IS NOT NULL)
                    AND c.confirmStatus = cs.OldStatus AND c.confirmStatus NOT IN (0, 20, 50)))
              AND ({filter} IS NULL OR repo.MeasureName LIKE '%' + {filter} + '%'
                OR role.RoleDes LIKE '%' + {filter} + '%' OR {prefix} LIKE '%' + {filter} + '%'
                OR CONCAT(manager.NameF, ' ', manager.FamilyF) LIKE '%' + {filter} + '%'
                OR CONCAT(facilitator.NameF, ' ', facilitator.FamilyF) LIKE '%' + {filter} + '%'
                OR l.DesLevel LIKE '%' + {filter} + '%')
              AND (role.RoleName <> 'Tashilgar' OR c.Tashilgar IS NULL OR facilitator.UserId IS NOT NULL)
              AND (role.RoleName <> 'Modiriat' OR c.Modir IS NULL OR manager.UserId IS NOT NULL)
              AND (role.RoleName <> 'DabirComite' OR l.Facilitator IS NULL OR committeeFacilitator.UserId IS NOT NULL)
              AND (role.RoleName <> 'RaeesComite' OR l.ResponsibleId IS NULL OR committeeResponsible.UserId IS NOT NULL)
              AND EXISTS (SELECT 1 FROM dbo.tblUser currentUser WHERE currentUser.UserId = {userId} AND currentUser.TenantId = {tenantId})
              AND (EXISTS (SELECT 1 FROM dbo.tblUserRoles ur JOIN dbo.tblRoles adminRole ON adminRole.RoleId = ur.RoleId
                            WHERE ur.UserId = {userId} AND adminRole.RoleName = 'Administrators')
                   OR assignment.AssigneeId = {userId}
                   OR (assignment.AssigneeId IS NULL
                       AND EXISTS (SELECT 1 FROM dbo.tblUserRoles ur WHERE ur.UserId = {userId} AND ur.RoleId = cs.FromRoleId)
                       AND EXISTS (SELECT 1 FROM dbo.tblPlaningLevelUser membership WHERE membership.UserId = {userId} AND membership.LevelId = l.LevelId)))
            """).ToListAsync(cancellationToken);

        return MapRows(rows, "MeasureCatalog", prefix, deleted);
    }

    internal static IReadOnlyList<Cartable> MapRows(IEnumerable<CartableMeasureCatalogRow> rows, string entityName, string prefix, bool deleted, bool aggregate = true)
    {
        var tasks = rows.Select(row => new Cartable
        {
            EntityId = row.EntityId, EntityName = entityName, LevelId = row.LevelId, DesLevel = row.DesLevel,
            Title = prefix + " " + row.MeasureName, IsDeleted = deleted,
            Tashilgar = Name(row.FacilitatorName, row.FacilitatorFamily), Modir = Name(row.ManagerName, row.ManagerFamily),
            SentDate = row.SentDate, CreatedDate = row.CreatedDate?.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
            TaskUrl = row.TaskUrl, AssigneeId = row.AssigneeId,
            StatusDes = row.ConfirmStatus == (deleted ? 50 : 20) ? CartableTaskPrefix.STATUS_COMPLETED :
                CartableTaskPrefix.STATUS_DESCRIPTION_PREFIX + " " + row.RoleDes
        });

        if (!aggregate) return tasks.ToList();
        return tasks.GroupBy(task => task.Title).Select(group =>
        {
            var selected = group.MaxBy(task => task.LevelId)!;
            if (group.Skip(1).Any())
                selected.DesLevel = string.Join("، ", group.Select(task => task.DesLevel).Where(name => name is not null).Distinct());
            return selected;
        }).OrderByDescending(task => task.SentDate).ToList();
    }

    private static string? Name(string? first, string? last) => first is null && last is null ? null : $"{first} {last}";
}

public sealed class CartableMeasureCatalogRow
{
    public long EntityId { get; set; }
    public long LevelId { get; set; }
    public string? DesLevel { get; set; }
    public string? MeasureName { get; set; }
    public string? FacilitatorName { get; set; }
    public string? FacilitatorFamily { get; set; }
    public string? ManagerName { get; set; }
    public string? ManagerFamily { get; set; }
    public DateTime? SentDate { get; set; }
    public DateTime? CreatedDate { get; set; }
    public string? TaskUrl { get; set; }
    public long? ConfirmStatus { get; set; }
    public string? RoleDes { get; set; }
    public long? AssigneeId { get; set; }
}
