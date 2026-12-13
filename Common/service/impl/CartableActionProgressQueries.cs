using Common.model.entity;
using Common.utils.cartable;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;

namespace Common.service.impl;

public sealed class CartableActionProgressQueries(SemDbContext db)
{
    public async Task<IReadOnlyList<Cartable>> QueryAsync(long tenantId, long? userId, long? planId,
        string? filter, bool? completed, CancellationToken cancellationToken)
    {
        if (tenantId <= 0 || userId is null or <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var prefix = CartableTaskPrefix.CREATE_ACTION_PROGRESS;
        var rows = await db.Database.SqlQuery<CartableMeasureCatalogRow>($"""
            SELECT CAST(act.ActionActPlanId AS bigint) AS EntityId, CAST(l.LevelId AS bigint) AS LevelId,
                   l.DesLevel, CONCAT(c.Description, N' ماه ', COALESCE(CONVERT(varchar(10), act.Month), 'null')) AS MeasureName,
                   catalogFacilitator.NameF AS FacilitatorName, catalogFacilitator.FamilyF AS FacilitatorFamily,
                   catalogManager.NameF AS ManagerName, catalogManager.FamilyF AS ManagerFamily,
                   act.modifiedDate AS SentDate, act.createdDate AS CreatedDate, act.taskUrl AS TaskUrl,
                   CAST(act.confirmStatus AS bigint) AS ConfirmStatus, role.RoleDes,
                   CAST(COALESCE(assignment.AssigneeId, {userId}) AS bigint) AS AssigneeId
            FROM dbo.tblCartableStatus cs
            JOIN dbo.tblRoles role ON role.RoleId = cs.FromRoleId
            JOIN dbo.tblActionActPlan act ON act.IsDeleted = 0 AND act.taskUrl IS NOT NULL
                AND act.ActualValue IS NOT NULL AND act.PlanId = {planId}
            JOIN dbo.tblPlanPeriod period ON period.PlanId = act.PlanId
            JOIN dbo.tblActionPlanCatalog c ON c.ActionPlanCatalogId = act.ActionPlanCatalogId
            JOIN dbo.tblPlaningLevel l ON l.LevelId = c.LevelId AND l.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser catalogFacilitator ON catalogFacilitator.UserId = c.Payeshgar AND catalogFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser catalogManager ON catalogManager.UserId = c.Modir AND catalogManager.TenantId = {tenantId}
            OUTER APPLY (
                SELECT TOP (1) ap.ActionPlanId, ap.LevelId, ap.Payeshgar, ap.Modir
                FROM dbo.tblActionPlan ap
                WHERE ap.ActionPlanCatalogId = c.ActionPlanCatalogId AND ap.PlanId = {planId}
                ORDER BY ap.ActionPlanId
            ) firstAction
            LEFT JOIN dbo.tblPlaningLevel actionLevel ON actionLevel.LevelId = firstAction.LevelId AND actionLevel.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser actionFacilitator ON actionFacilitator.UserId = firstAction.Payeshgar AND actionFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser actionManager ON actionManager.UserId = firstAction.Modir AND actionManager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeFacilitator ON committeeFacilitator.UserId = actionLevel.Facilitator AND committeeFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeResponsible ON committeeResponsible.UserId = actionLevel.ResponsibleId AND committeeResponsible.TenantId = {tenantId}
            CROSS APPLY (SELECT CASE
                WHEN role.RoleName = 'Tashilgar' AND actionFacilitator.UserId IS NOT NULL THEN actionFacilitator.UserId
                WHEN role.RoleName = 'Modiriat' AND actionManager.UserId IS NOT NULL THEN actionManager.UserId
                WHEN role.RoleName = 'DabirComite' AND committeeFacilitator.UserId IS NOT NULL THEN committeeFacilitator.UserId
                WHEN role.RoleName = 'RaeesComite' AND committeeResponsible.UserId IS NOT NULL THEN committeeResponsible.UserId
                ELSE NULL END AS AssigneeId) assignment
            WHERE cs.EntityName = 'ActionActPlan' AND cs.OperationType = 'create' AND cs.OutCome = 'confirm'
              AND (({completed == true} = 1 AND cs.ToRoleId IS NULL AND act.confirmStatus = cs.NewStatus)
                OR (({completed == true} = 0 OR cs.ToRoleId IS NOT NULL)
                    AND act.confirmStatus = cs.OldStatus AND act.confirmStatus NOT IN (0, 20, 50)))
              AND (firstAction.ActionPlanId IS NULL OR actionLevel.LevelId IS NOT NULL)
              AND ({filter} IS NULL OR c.Description LIKE '%' + {filter} + '%'
                OR role.RoleDes LIKE '%' + {filter} + '%' OR {prefix} LIKE '%' + {filter} + '%'
                OR l.DesLevel LIKE '%' + {filter} + '%'
                OR EXISTS (SELECT 1 FROM dbo.tblActionPlan filterAction
                    JOIN dbo.tblPlaningLevel filterLevel ON filterLevel.LevelId = filterAction.LevelId AND filterLevel.TenantId = {tenantId}
                    LEFT JOIN dbo.tblUser filterManager ON filterManager.UserId = filterAction.Modir AND filterManager.TenantId = {tenantId}
                    LEFT JOIN dbo.tblUser filterFacilitator ON filterFacilitator.UserId = filterAction.Payeshgar AND filterFacilitator.TenantId = {tenantId}
                    WHERE filterAction.ActionPlanCatalogId = c.ActionPlanCatalogId
                      AND (CONCAT(filterManager.NameF, ' ', filterManager.FamilyF) LIKE '%' + {filter} + '%'
                        OR CONCAT(filterFacilitator.NameF, ' ', filterFacilitator.FamilyF) LIKE '%' + {filter} + '%')))
              AND (role.RoleName <> 'Tashilgar' OR firstAction.Payeshgar IS NULL OR actionFacilitator.UserId IS NOT NULL)
              AND (role.RoleName <> 'Modiriat' OR firstAction.Modir IS NULL OR actionManager.UserId IS NOT NULL)
              AND (role.RoleName <> 'DabirComite' OR actionLevel.Facilitator IS NULL OR committeeFacilitator.UserId IS NOT NULL)
              AND (role.RoleName <> 'RaeesComite' OR actionLevel.ResponsibleId IS NULL OR committeeResponsible.UserId IS NOT NULL)
              AND EXISTS (SELECT 1 FROM dbo.tblUser currentUser WHERE currentUser.UserId = {userId} AND currentUser.TenantId = {tenantId})
              AND (EXISTS (SELECT 1 FROM dbo.tblUserRoles ur JOIN dbo.tblRoles adminRole ON adminRole.RoleId = ur.RoleId
                           WHERE ur.UserId = {userId} AND adminRole.RoleName = 'Administrators')
                OR assignment.AssigneeId = {userId}
                OR (assignment.AssigneeId IS NULL
                    AND EXISTS (SELECT 1 FROM dbo.tblUserRoles ur WHERE ur.UserId = {userId} AND ur.RoleId = cs.FromRoleId)
                    AND EXISTS (SELECT 1 FROM dbo.tblPlaningLevelUser membership WHERE membership.UserId = {userId} AND membership.LevelId = l.LevelId)))
            """).ToListAsync(cancellationToken);

        return CartableMeasureCatalogQueries.MapRows(rows, "ActionActPlan", prefix, false);
    }
}
