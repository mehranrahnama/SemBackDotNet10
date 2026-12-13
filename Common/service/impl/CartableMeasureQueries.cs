using Common.model.entity;
using Common.service.interf;
using Common.utils.cartable;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;

namespace Common.service.impl;

public sealed class CartableMeasureQueries(SemDbContext db)
{
    public async Task<IReadOnlyList<Cartable>> QueryAsync(CartableBranch branch, long tenantId, long? userId,
        long? planId, string? filter, bool? completed, CancellationToken cancellationToken)
    {
        if (branch is not (CartableBranch.Measure or CartableBranch.MeasureReplan or CartableBranch.DeletedMeasure))
            throw new ArgumentOutOfRangeException(nameof(branch));
        if (tenantId <= 0 || userId is null or <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var deleted = branch == CartableBranch.DeletedMeasure;
        var replan = branch == CartableBranch.MeasureReplan;
        var planning = branch == CartableBranch.Measure;
        var operation = deleted ? "delete" : "create";
        var outcome = replan ? "replanConfirm" : "confirm";
        var prefix = deleted ? CartableTaskPrefix.DELETE_MEASURE : replan ?
            CartableTaskPrefix.CREATE_MEASURE_REPLAN : CartableTaskPrefix.CREATE_MEASURE;
        var rows = await db.Database.SqlQuery<CartableMeasureCatalogRow>($"""
            SELECT CAST(m.MeasureId AS bigint) AS EntityId,
                   CAST(l.LevelId AS bigint) AS LevelId, l.DesLevel,
                   repo.MeasureName, facilitator.NameF AS FacilitatorName, facilitator.FamilyF AS FacilitatorFamily,
                   manager.NameF AS ManagerName, manager.FamilyF AS ManagerFamily,
                   m.modifiedDate AS SentDate, m.createdDate AS CreatedDate, m.taskUrl AS TaskUrl,
                   CAST(CASE WHEN {replan} = 1 THEN m.ReplannedStatus ELSE m.confirmStatus END AS bigint) AS ConfirmStatus,
                   role.RoleDes, CAST(COALESCE(assignment.AssigneeId, {userId}) AS bigint) AS AssigneeId
            FROM dbo.tblCartableStatus cs
            JOIN dbo.tblRoles role ON role.RoleId = cs.FromRoleId
            JOIN dbo.tblDimMeasure m ON m.IsDeleted = {deleted} AND m.taskUrl IS NOT NULL AND m.PlanId = {planId}
            JOIN dbo.tblPlanPeriod period ON period.PlanId = m.PlanId
            JOIN dbo.tblDimMeasureCatalog c ON c.DimMeasureCatalogId = m.DimMeasureCatalogId
            JOIN dbo.tblPlaningLevel l ON l.LevelId = c.LevelId AND l.TenantId = {tenantId}
            JOIN dbo.tblDimMeasureReporsitory repo ON repo.DimMeasureRepositoryId = c.DimMeasureCatalogRepositoryId
            LEFT JOIN dbo.tblUser facilitator ON facilitator.UserId = c.Tashilgar AND facilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser manager ON manager.UserId = c.Modir AND manager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser filterFacilitator ON filterFacilitator.UserId = CASE WHEN {deleted} = 1 THEN m.Tashilgar ELSE c.Tashilgar END AND filterFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser filterManager ON filterManager.UserId = CASE WHEN {deleted} = 1 THEN m.Modir ELSE c.Modir END AND filterManager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeFacilitator ON committeeFacilitator.UserId = l.Facilitator AND committeeFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeResponsible ON committeeResponsible.UserId = l.ResponsibleId AND committeeResponsible.TenantId = {tenantId}
            CROSS APPLY (SELECT CASE
                WHEN role.RoleName = 'Tashilgar' AND facilitator.UserId IS NOT NULL THEN facilitator.UserId
                WHEN role.RoleName = 'Modiriat' AND manager.UserId IS NOT NULL THEN manager.UserId
                WHEN role.RoleName = 'DabirComite' AND committeeFacilitator.UserId IS NOT NULL THEN committeeFacilitator.UserId
                WHEN role.RoleName = 'RaeesComite' AND committeeResponsible.UserId IS NOT NULL THEN committeeResponsible.UserId
                ELSE NULL END AS AssigneeId) assignment
            CROSS APPLY (SELECT CASE WHEN {replan} = 1 THEN m.ReplannedStatus ELSE m.confirmStatus END AS CurrentStatus) state
            WHERE cs.EntityName = 'Measure' AND cs.OperationType = {operation} AND cs.OutCome = {outcome}
              AND (({completed == true} = 1 AND cs.ToRoleId IS NULL
                    AND (({deleted} = 1 AND state.CurrentStatus = cs.OldStatus AND m.IsPlanned = 1)
                      OR ({deleted} = 0 AND state.CurrentStatus = cs.NewStatus)))
                OR (({completed == true} = 0 OR cs.ToRoleId IS NOT NULL)
                    AND state.CurrentStatus = cs.OldStatus AND state.CurrentStatus NOT IN (0, 20, 50)
                    AND ({planning} = 0 OR m.IsPlanned = 1)))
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

        return CartableMeasureCatalogQueries.MapRows(rows, "Measure", prefix, deleted);
    }
}
