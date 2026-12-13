using Common.model.entity;
using Common.utils.cartable;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;

namespace Common.service.impl;

public sealed class CartableEvaluationMeasureQueries(SemDbContext db)
{
    public async Task<IReadOnlyList<Cartable>> QueryAsync(long tenantId, long? userId, long? planId,
        string? filter, bool? completed, CancellationToken cancellationToken)
    {
        if (tenantId <= 0 || userId is null or <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var prefix = CartableTaskPrefix.CREATE_MEASURE_EVALUATION;
        var rows = await db.Database.SqlQuery<CartableMeasureCatalogRow>($"""
            SELECT CAST(em.EvaluationMeasureId AS bigint) AS EntityId,
                   CAST(level.LevelId AS bigint) AS LevelId, level.DesLevel,
                   CONCAT(repo.MeasureName, N' ماه ', COALESCE(CONVERT(varchar(10), act.Month), 'null')) AS MeasureName,
                   facilitator.NameF AS FacilitatorName, facilitator.FamilyF AS FacilitatorFamily,
                   manager.NameF AS ManagerName, manager.FamilyF AS ManagerFamily,
                   em.modifiedDate AS SentDate, act.createdDate AS CreatedDate, em.taskUrl AS TaskUrl,
                   CAST(em.confirmStatus AS bigint) AS ConfirmStatus, role.RoleDes,
                   CAST(COALESCE(assignment.AssigneeId, {userId}) AS bigint) AS AssigneeId
            FROM dbo.tblCartableStatus cs
            JOIN dbo.tblRoles role ON role.RoleId = cs.FromRoleId
            JOIN eval.tblEvaluationMeasure em ON em.taskUrl IS NOT NULL
            JOIN dbo.tblDimMeasureActPlan act ON act.DimMeasureActPlanId = em.DimMeasureActId AND act.IsDeleted = 0
            JOIN dbo.tblDimMeasure m ON m.MeasureId = act.DimMeasureId AND m.PlanId = {planId}
            JOIN dbo.tblPlanPeriod period ON period.PlanId = m.PlanId
            JOIN dbo.tblDimMeasureCatalog c ON c.DimMeasureCatalogId = m.DimMeasureCatalogId
            JOIN dbo.tblPlaningLevel level ON level.LevelId = c.LevelId AND level.TenantId = {tenantId}
            JOIN dbo.tblDimMeasureReporsitory repo ON repo.DimMeasureRepositoryId = c.DimMeasureCatalogRepositoryId
            JOIN eval.tblEvaluationTeamHeaderLevel teamLevel ON teamLevel.EvaluationTeamHeaderLevelId = em.EvaluationTeamHeaderLevelId
            JOIN dbo.tblPlaningLevel evaluationLevel ON evaluationLevel.LevelId = teamLevel.LevelId AND evaluationLevel.TenantId = {tenantId}
            JOIN eval.tblEvaluationTeamHeader header ON header.EvaluationTeamHeaderId = teamLevel.EvaluationTeamHeaderId
            LEFT JOIN eval.tblEvaluationTeam team ON team.EvaluationTeamHeaderLevelId = teamLevel.EvaluationTeamHeaderLevelId
                AND EXISTS (SELECT 1 FROM dbo.tblUser teamRater WHERE teamRater.UserId = team.Rater AND teamRater.TenantId = {tenantId})
            LEFT JOIN dbo.tblUser rater ON rater.UserId = team.Rater AND rater.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser masterRater ON masterRater.UserId = header.MasterRater AND masterRater.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser facilitator ON facilitator.UserId = c.Tashilgar AND facilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser manager ON manager.UserId = c.Modir AND manager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser filterFacilitator ON filterFacilitator.UserId = m.Tashilgar AND filterFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser filterManager ON filterManager.UserId = m.Modir AND filterManager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeFacilitator ON committeeFacilitator.UserId = level.Facilitator AND committeeFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeResponsible ON committeeResponsible.UserId = level.ResponsibleId AND committeeResponsible.TenantId = {tenantId}
            CROSS APPLY (SELECT CASE
                WHEN role.RoleName = 'Tashilgar' AND facilitator.UserId IS NOT NULL THEN facilitator.UserId
                WHEN role.RoleName = 'Modiriat' AND manager.UserId IS NOT NULL THEN manager.UserId
                WHEN role.RoleName = 'DabirComite' AND committeeFacilitator.UserId IS NOT NULL THEN committeeFacilitator.UserId
                WHEN role.RoleName = 'RaeesComite' AND committeeResponsible.UserId IS NOT NULL THEN committeeResponsible.UserId
                WHEN role.RoleName = 'MasterRater' AND masterRater.UserId IS NOT NULL THEN masterRater.UserId
                ELSE NULL END AS AssigneeId) assignment
            WHERE cs.EntityName = 'EvaluationMeasure' AND cs.OperationType = 'create' AND cs.OutCome = 'confirm'
              AND (({completed == true} = 1 AND cs.ToRoleId IS NULL AND em.confirmStatus = cs.NewStatus AND em.confirmStatus <> 0)
                OR (({completed == true} = 0 OR cs.ToRoleId IS NOT NULL)
                    AND em.confirmStatus = cs.OldStatus AND em.confirmStatus NOT IN (0, 20, 50)))
              AND ({filter} IS NULL OR repo.MeasureName LIKE '%' + {filter} + '%'
                OR role.RoleDes LIKE '%' + {filter} + '%' OR {prefix} LIKE '%' + {filter} + '%'
                OR CONCAT(masterRater.NameF, ' ', masterRater.FamilyF) LIKE '%' + {filter} + '%'
                OR CONCAT(rater.NameF, ' ', rater.FamilyF) LIKE '%' + {filter} + '%'
                OR CONCAT(filterManager.NameF, ' ', filterManager.FamilyF) LIKE '%' + {filter} + '%'
                OR CONCAT(filterFacilitator.NameF, ' ', filterFacilitator.FamilyF) LIKE '%' + {filter} + '%'
                OR level.DesLevel LIKE '%' + {filter} + '%')
              AND (role.RoleName <> 'Tashilgar' OR c.Tashilgar IS NULL OR facilitator.UserId IS NOT NULL)
              AND (role.RoleName <> 'Modiriat' OR c.Modir IS NULL OR manager.UserId IS NOT NULL)
              AND (role.RoleName <> 'DabirComite' OR level.Facilitator IS NULL OR committeeFacilitator.UserId IS NOT NULL)
              AND (role.RoleName <> 'RaeesComite' OR level.ResponsibleId IS NULL OR committeeResponsible.UserId IS NOT NULL)
              AND (role.RoleName <> 'MasterRater' OR masterRater.UserId IS NOT NULL)
              AND EXISTS (SELECT 1 FROM dbo.tblUser currentUser WHERE currentUser.UserId = {userId} AND currentUser.TenantId = {tenantId})
              AND (EXISTS (SELECT 1 FROM dbo.tblUserRoles ur JOIN dbo.tblRoles adminRole ON adminRole.RoleId = ur.RoleId
                            WHERE ur.UserId = {userId} AND adminRole.RoleName = 'Administrators')
                   OR assignment.AssigneeId = {userId}
                   OR (assignment.AssigneeId IS NULL
                       AND EXISTS (SELECT 1 FROM dbo.tblUserRoles ur WHERE ur.UserId = {userId} AND ur.RoleId = cs.FromRoleId)
                       AND EXISTS (SELECT 1 FROM dbo.tblPlaningLevelUser membership WHERE membership.UserId = {userId} AND membership.LevelId = level.LevelId)))
            """).ToListAsync(cancellationToken);

        return CartableMeasureCatalogQueries.MapRows(rows, "EvaluationMeasure", prefix, false, aggregate: false);
    }
}
