using Common.model.entity;
using Common.service.interf;
using Common.utils.cartable;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;

namespace Common.service.impl;

public sealed class CartableActionPlanQueries(SemDbContext db)
{
    public async Task<IReadOnlyList<Cartable>> QueryAsync(CartableBranch branch, long tenantId, long? userId,
        long? planId, string? filter, bool? completed, CancellationToken cancellationToken)
    {
        if (branch is not (CartableBranch.ActionPlan or CartableBranch.DeletedActionPlan))
            throw new ArgumentOutOfRangeException(nameof(branch));
        if (tenantId <= 0 || userId is null or <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var deleted = branch == CartableBranch.DeletedActionPlan;
        var operation = deleted ? "delete" : "create";
        var prefix = deleted ? CartableTaskPrefix.DELETE_ACTION_PLAN : CartableTaskPrefix.CREATE_ACTION_PLAN;
        var rows = await db.Database.SqlQuery<CartableMeasureCatalogRow>($"""
            SELECT CAST(ap.ActionPlanId AS bigint) AS EntityId, CAST(l.LevelId AS bigint) AS LevelId,
                   l.DesLevel, c.Description AS MeasureName,
                   facilitator.NameF AS FacilitatorName, facilitator.FamilyF AS FacilitatorFamily,
                   manager.NameF AS ManagerName, manager.FamilyF AS ManagerFamily,
                   ap.modifiedDate AS SentDate, ap.createdDate AS CreatedDate, ap.taskUrl AS TaskUrl,
                   CAST(ap.confirmStatus AS bigint) AS ConfirmStatus, role.RoleDes,
                   CAST(COALESCE(assignment.AssigneeId, {userId}) AS bigint) AS AssigneeId
            FROM dbo.tblCartableStatus cs
            JOIN dbo.tblRoles role ON role.RoleId = cs.FromRoleId
            JOIN dbo.tblActionPlan ap ON ap.IsDeleted = {deleted} AND ap.taskUrl IS NOT NULL AND ap.PlanId = {planId}
            JOIN dbo.tblPlanPeriod period ON period.PlanId = ap.PlanId
            JOIN dbo.tblActionPlanCatalog c ON c.ActionPlanCatalogId = ap.ActionPlanCatalogId
            JOIN dbo.tblPlaningLevel catalogLevel ON catalogLevel.LevelId = c.LevelId AND catalogLevel.TenantId = {tenantId}
            JOIN dbo.tblPlaningLevel l ON l.LevelId = ap.LevelId AND l.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser facilitator ON facilitator.UserId = ap.Payeshgar AND facilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser manager ON manager.UserId = ap.Modir AND manager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeFacilitator ON committeeFacilitator.UserId = l.Facilitator AND committeeFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeResponsible ON committeeResponsible.UserId = l.ResponsibleId AND committeeResponsible.TenantId = {tenantId}
            CROSS APPLY (SELECT CASE
                WHEN role.RoleName = 'Tashilgar' AND facilitator.UserId IS NOT NULL THEN facilitator.UserId
                WHEN role.RoleName = 'Modiriat' AND manager.UserId IS NOT NULL THEN manager.UserId
                WHEN role.RoleName = 'DabirComite' AND committeeFacilitator.UserId IS NOT NULL THEN committeeFacilitator.UserId
                WHEN role.RoleName = 'RaeesComite' AND committeeResponsible.UserId IS NOT NULL THEN committeeResponsible.UserId
                ELSE NULL END AS AssigneeId) assignment
            WHERE cs.EntityName = 'ActionPlan' AND cs.OperationType = {operation} AND cs.OutCome = 'confirm'
              AND ({deleted} = 1 OR c.IsPlanned = 1)
              AND (({completed == true} = 1 AND cs.ToRoleId IS NULL
                    AND (({deleted} = 1 AND ap.confirmStatus = cs.NewStatus) OR ({deleted} = 0 AND ap.confirmStatus = cs.OldStatus)))
                OR (({completed == true} = 0 OR cs.ToRoleId IS NOT NULL)
                    AND ap.confirmStatus = cs.OldStatus AND ap.confirmStatus NOT IN (0, 20, 50)))
              AND ({filter} IS NULL OR c.Description LIKE '%' + {filter} + '%'
                OR role.RoleDes LIKE '%' + {filter} + '%' OR {prefix} LIKE '%' + {filter} + '%'
                OR CONCAT(manager.NameF, ' ', manager.FamilyF) LIKE '%' + {filter} + '%'
                OR CONCAT(facilitator.NameF, ' ', facilitator.FamilyF) LIKE '%' + {filter} + '%'
                OR l.DesLevel LIKE '%' + {filter} + '%')
              AND (role.RoleName <> 'Tashilgar' OR ap.Payeshgar IS NULL OR facilitator.UserId IS NOT NULL)
              AND (role.RoleName <> 'Modiriat' OR ap.Modir IS NULL OR manager.UserId IS NOT NULL)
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

        return CartableMeasureCatalogQueries.MapRows(rows, "ActionPlan", prefix, deleted);
    }
}
