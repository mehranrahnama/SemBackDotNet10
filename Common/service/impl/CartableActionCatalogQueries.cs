using Common.model.entity;
using Common.service.interf;
using Common.utils.cartable;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;

namespace Common.service.impl;

public sealed class CartableActionCatalogQueries(SemDbContext db)
{
    public async Task<IReadOnlyList<Cartable>> QueryAsync(CartableBranch branch, long tenantId, long? userId,
        long? planId, string? filter, bool? completed, CancellationToken cancellationToken)
    {
        if (branch is not (CartableBranch.ActionPlanCatalog or CartableBranch.DeletedActionPlanCatalog or CartableBranch.ActionReplan))
            throw new ArgumentOutOfRangeException(nameof(branch));
        if (tenantId <= 0 || userId is null or <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var deleted = branch == CartableBranch.DeletedActionPlanCatalog;
        var replan = branch == CartableBranch.ActionReplan;
        var operation = deleted ? "delete" : "create";
        var outcome = replan ? "replanConfirm" : "confirm";
        var prefix = deleted ? CartableTaskPrefix.DELETE_ACTION_PLAN_CATALOG : replan ?
            CartableTaskPrefix.CREATE_ACTION_REPLAN : CartableTaskPrefix.CREATE_ACTION_PLAN_CATALOG;
        var rows = await db.Database.SqlQuery<CartableMeasureCatalogRow>($"""
            SELECT CAST(c.ActionPlanCatalogId AS bigint) AS EntityId, CAST(l.LevelId AS bigint) AS LevelId,
                   l.DesLevel, c.Description AS MeasureName,
                   CASE WHEN {deleted} = 1 THEN creator.NameF WHEN {replan} = 1 THEN catalogFacilitator.NameF END AS FacilitatorName,
                   CASE WHEN {deleted} = 1 THEN creator.FamilyF WHEN {replan} = 1 THEN catalogFacilitator.FamilyF END AS FacilitatorFamily,
                   CASE WHEN {replan} = 1 THEN catalogManager.NameF END AS ManagerName,
                   CASE WHEN {replan} = 1 THEN catalogManager.FamilyF END AS ManagerFamily,
                   c.modifiedDate AS SentDate, c.createdDate AS CreatedDate, c.taskUrl AS TaskUrl,
                   CAST(CASE WHEN {replan} = 1 THEN c.replannedStatus ELSE c.confirmStatus END AS bigint) AS ConfirmStatus, role.RoleDes,
                   CAST(assignment.AssigneeId AS bigint) AS AssigneeId
            FROM dbo.tblCartableStatus cs
            JOIN dbo.tblRoles role ON role.RoleId = cs.FromRoleId
            JOIN dbo.tblActionPlanCatalog c ON c.IsDeleted = {deleted} AND c.taskUrl IS NOT NULL
            JOIN dbo.tblPlaningLevel l ON l.LevelId = c.LevelId AND l.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser creator ON creator.UserId = c.createdBy AND creator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser catalogFacilitator ON catalogFacilitator.UserId = c.Payeshgar AND catalogFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser catalogManager ON catalogManager.UserId = c.Modir AND catalogManager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser facilitator ON facilitator.UserId = l.Facilitator AND facilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser responsible ON responsible.UserId = l.ResponsibleId AND responsible.TenantId = {tenantId}
            OUTER APPLY (
                SELECT DISTINCT member.UserId
                FROM dbo.tblPlaningLevelUser membership
                JOIN dbo.tblUser member ON member.UserId = membership.UserId AND member.TenantId = {tenantId}
                JOIN dbo.tblUserRoles memberRole ON memberRole.UserId = member.UserId AND memberRole.RoleId = cs.FromRoleId
                WHERE membership.LevelId = l.LevelId AND role.RoleName = 'Modiriat'
            ) managers
            CROSS APPLY (SELECT CASE
                WHEN role.RoleName = 'Modiriat' THEN managers.UserId
                WHEN role.RoleName = 'Tashilgar' AND creator.UserId IS NOT NULL THEN creator.UserId
                WHEN role.RoleName = 'DabirComite' AND facilitator.UserId IS NOT NULL THEN facilitator.UserId
                WHEN role.RoleName = 'RaeesComite' AND responsible.UserId IS NOT NULL THEN responsible.UserId
                ELSE NULL END AS AssigneeId) directAssignment
            CROSS APPLY (SELECT CASE WHEN role.RoleName = 'Modiriat' THEN directAssignment.AssigneeId
                ELSE COALESCE(directAssignment.AssigneeId, {userId}) END AS AssigneeId) assignment
            CROSS APPLY (SELECT CASE WHEN {replan} = 1 THEN c.replannedStatus ELSE c.confirmStatus END AS CurrentStatus) state
            WHERE cs.EntityName = 'ActionPlanCatalog' AND cs.OperationType = {operation} AND cs.OutCome = {outcome}
              AND (({completed == true} = 1 AND cs.ToRoleId IS NULL AND state.CurrentStatus = cs.NewStatus)
                OR (({completed == true} = 0 OR cs.ToRoleId IS NOT NULL)
                    AND state.CurrentStatus = cs.OldStatus AND state.CurrentStatus NOT IN (0, 20, 50)))
              AND ({replan} = 0 OR EXISTS (
                  SELECT 1 FROM dbo.tblActionPlan ap
                  JOIN dbo.tblPlanPeriod period ON period.PlanId = ap.PlanId
                  JOIN dbo.tblPlaningLevel actionLevel ON actionLevel.LevelId = ap.LevelId AND actionLevel.TenantId = {tenantId}
                  LEFT JOIN dbo.tblUser actionManager ON actionManager.UserId = ap.Modir AND actionManager.TenantId = {tenantId}
                  LEFT JOIN dbo.tblUser actionFacilitator ON actionFacilitator.UserId = ap.Payeshgar AND actionFacilitator.TenantId = {tenantId}
                  WHERE ap.ActionPlanCatalogId = c.ActionPlanCatalogId AND period.PlanId = {planId}
                    AND ({filter} IS NULL OR c.Description LIKE '%' + {filter} + '%'
                      OR role.RoleDes LIKE '%' + {filter} + '%' OR {prefix} LIKE '%' + {filter} + '%'
                      OR CONCAT(actionManager.NameF, ' ', actionManager.FamilyF) LIKE '%' + {filter} + '%'
                      OR CONCAT(actionFacilitator.NameF, ' ', actionFacilitator.FamilyF) LIKE '%' + {filter} + '%'
                      OR actionLevel.DesLevel LIKE '%' + {filter} + '%')))
              AND ({replan} = 1 OR {filter} IS NULL OR c.Description LIKE '%' + {filter} + '%'
                OR role.RoleDes LIKE '%' + {filter} + '%' OR {prefix} LIKE '%' + {filter} + '%'
                OR CONCAT(creator.NameF, ' ', creator.FamilyF) LIKE '%' + {filter} + '%'
                OR l.DesLevel LIKE '%' + {filter} + '%')
              AND (role.RoleName <> 'Tashilgar' OR c.createdBy IS NULL OR creator.UserId IS NOT NULL)
              AND (role.RoleName <> 'DabirComite' OR l.Facilitator IS NULL OR facilitator.UserId IS NOT NULL)
              AND (role.RoleName <> 'RaeesComite' OR l.ResponsibleId IS NULL OR responsible.UserId IS NOT NULL)
              AND EXISTS (SELECT 1 FROM dbo.tblUser currentUser WHERE currentUser.UserId = {userId} AND currentUser.TenantId = {tenantId})
              AND (EXISTS (SELECT 1 FROM dbo.tblUserRoles ur JOIN dbo.tblRoles adminRole ON adminRole.RoleId = ur.RoleId
                           WHERE ur.UserId = {userId} AND adminRole.RoleName = 'Administrators')
                OR directAssignment.AssigneeId = {userId}
                OR (role.RoleName <> 'Modiriat' AND directAssignment.AssigneeId IS NULL
                    AND EXISTS (SELECT 1 FROM dbo.tblUserRoles ur WHERE ur.UserId = {userId} AND ur.RoleId = cs.FromRoleId)
                    AND EXISTS (SELECT 1 FROM dbo.tblPlaningLevelUser membership WHERE membership.UserId = {userId} AND membership.LevelId = l.LevelId)))
            """).ToListAsync(cancellationToken);

        return CartableMeasureCatalogQueries.MapRows(rows, "ActionPlanCatalog", prefix, deleted, aggregate: replan);
    }
}
