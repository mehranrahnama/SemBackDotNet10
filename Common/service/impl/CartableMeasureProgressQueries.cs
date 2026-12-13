using Common.model.entity;
using Common.utils.cartable;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;

namespace Common.service.impl;

public sealed class CartableMeasureProgressQueries(SemDbContext db)
{
    public async Task<IReadOnlyList<Cartable>> QueryAsync(long tenantId, long? userId, long? planId,
        string? filter, bool? completed, CancellationToken cancellationToken)
    {
        if (tenantId <= 0 || userId is null or <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var prefix = CartableTaskPrefix.CREATE_MEASURE_PROGRESS;
        var rows = await db.Database.SqlQuery<CartableMeasureCatalogRow>($"""
            SELECT CAST(act.DimMeasureActPlanId AS bigint) AS EntityId,
                   CAST(l.LevelId AS bigint) AS LevelId, l.DesLevel,
                   CONCAT(repo.MeasureName, N' ماه ', COALESCE(CONVERT(varchar(10), act.Month), 'null')) AS MeasureName,
                   facilitator.NameF AS FacilitatorName, facilitator.FamilyF AS FacilitatorFamily,
                   manager.NameF AS ManagerName, manager.FamilyF AS ManagerFamily,
                   act.modifiedDate AS SentDate, act.createdDate AS CreatedDate, act.taskUrl AS TaskUrl,
                   CAST(act.confirmStatus AS bigint) AS ConfirmStatus, role.RoleDes,
                   CAST(COALESCE(assignment.AssigneeId, {userId}) AS bigint) AS AssigneeId
            FROM dbo.tblCartableStatus cs
            JOIN dbo.tblRoles role ON role.RoleId = cs.FromRoleId
            JOIN dbo.tblDimMeasureActPlan act ON act.IsDeleted = 0 AND act.taskUrl IS NOT NULL
                AND act.DailyValue IS NOT NULL AND act.ActualValue IS NOT NULL
            JOIN dbo.tblDimMeasure m ON m.MeasureId = act.DimMeasureId AND m.PlanId = {planId}
            JOIN dbo.tblPlanPeriod period ON period.PlanId = m.PlanId
            JOIN dbo.tblDimMeasureCatalog c ON c.DimMeasureCatalogId = m.DimMeasureCatalogId
            JOIN dbo.tblPlaningLevel l ON l.LevelId = c.LevelId AND l.TenantId = {tenantId}
            JOIN dbo.tblDimMeasureReporsitory repo ON repo.DimMeasureRepositoryId = c.DimMeasureCatalogRepositoryId
            LEFT JOIN dbo.tblUser facilitator ON facilitator.UserId = c.Tashilgar AND facilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser manager ON manager.UserId = c.Modir AND manager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser filterFacilitator ON filterFacilitator.UserId = m.Tashilgar AND filterFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser filterManager ON filterManager.UserId = m.Modir AND filterManager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeFacilitator ON committeeFacilitator.UserId = l.Facilitator AND committeeFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeResponsible ON committeeResponsible.UserId = l.ResponsibleId AND committeeResponsible.TenantId = {tenantId}
            CROSS APPLY (SELECT CASE
                WHEN role.RoleName = 'Tashilgar' AND facilitator.UserId IS NOT NULL THEN facilitator.UserId
                WHEN role.RoleName = 'Modiriat' AND manager.UserId IS NOT NULL THEN manager.UserId
                WHEN role.RoleName = 'DabirComite' AND committeeFacilitator.UserId IS NOT NULL THEN committeeFacilitator.UserId
                WHEN role.RoleName = 'RaeesComite' AND committeeResponsible.UserId IS NOT NULL THEN committeeResponsible.UserId
                ELSE NULL END AS AssigneeId) assignment
            WHERE cs.EntityName = 'MeasureActPlan' AND cs.OperationType = 'create' AND cs.OutCome = 'confirm'
              AND (({completed == true} = 1 AND cs.ToRoleId IS NULL AND act.confirmStatus = cs.NewStatus)
                OR (({completed == true} = 0 OR cs.ToRoleId IS NOT NULL)
                    AND act.confirmStatus = cs.OldStatus AND act.confirmStatus NOT IN (0, 20, 50)))
              AND ({filter} IS NULL OR repo.MeasureName LIKE '%' + {filter} + '%'
                OR role.RoleDes LIKE '%' + {filter} + '%' OR {prefix} LIKE '%' + {filter} + '%'
                OR CONCAT(filterManager.NameF, ' ', filterManager.FamilyF) LIKE '%' + {filter} + '%'
                OR CONCAT(filterFacilitator.NameF, ' ', filterFacilitator.FamilyF) LIKE '%' + {filter} + '%'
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

        return CartableMeasureCatalogQueries.MapRows(rows, "MeasureActPlan", prefix, false);
    }
}
