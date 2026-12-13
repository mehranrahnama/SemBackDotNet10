using Common.model.entity;
using Common.utils.cartable;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;

namespace Common.service.impl;

public sealed class CartableEvaluationActionQueries(SemDbContext db)
{
    public async Task<IReadOnlyList<Cartable>> QueryAsync(long tenantId, long? userId, long? planId,
        string? filter, bool? completed, CancellationToken cancellationToken)
    {
        if (tenantId <= 0 || userId is null or <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var prefix = CartableTaskPrefix.CREATE_ACTION_EVALUATION;
        var rows = await db.Database.SqlQuery<CartableMeasureCatalogRow>($"""
            SELECT CAST(ea.EvaluationActionId AS bigint) AS EntityId, CAST(l.LevelId AS bigint) AS LevelId,
                   l.DesLevel, CONCAT(c.Description, N' ماه ', COALESCE(CONVERT(varchar(10), act.Month), 'null')) AS MeasureName,
                   actionFacilitator.NameF AS FacilitatorName, actionFacilitator.FamilyF AS FacilitatorFamily,
                   actionManager.NameF AS ManagerName, actionManager.FamilyF AS ManagerFamily,
                   ea.modifiedDate AS SentDate, act.createdDate AS CreatedDate, ea.taskUrl AS TaskUrl,
                   CAST(ea.confirmStatus AS bigint) AS ConfirmStatus, role.RoleDes,
                   CAST(COALESCE(assignment.AssigneeId, {userId}) AS bigint) AS AssigneeId
            FROM dbo.tblCartableStatus cs
            JOIN dbo.tblRoles role ON role.RoleId = cs.FromRoleId
            JOIN eval.tblEvaluationAction ea ON ea.taskUrl IS NOT NULL
            JOIN dbo.tblActionActPlan act ON act.ActionActPlanId = ea.ActionActPlanId AND act.IsDeleted = 0 AND act.PlanId = {planId}
            JOIN dbo.tblPlanPeriod period ON period.PlanId = act.PlanId
            JOIN dbo.tblActionPlanCatalog c ON c.ActionPlanCatalogId = act.ActionPlanCatalogId
            JOIN dbo.tblPlaningLevel l ON l.LevelId = c.LevelId AND l.TenantId = {tenantId}
            JOIN eval.tblEvaluationTeamHeaderLevel teamLevel ON teamLevel.EvaluationTeamHeaderLevelId = ea.EvaluationTeamHeaderLevelId
            JOIN dbo.tblPlaningLevel evaluationLevel ON evaluationLevel.LevelId = teamLevel.LevelId AND evaluationLevel.TenantId = {tenantId}
            JOIN eval.tblEvaluationTeamHeader header ON header.EvaluationTeamHeaderId = teamLevel.EvaluationTeamHeaderId
            LEFT JOIN eval.tblEvaluationTeam team ON team.EvaluationTeamHeaderLevelId = teamLevel.EvaluationTeamHeaderLevelId
                AND EXISTS (SELECT 1 FROM dbo.tblUser teamRater WHERE teamRater.UserId = team.Rater AND teamRater.TenantId = {tenantId})
            LEFT JOIN dbo.tblUser rater ON rater.UserId = team.Rater AND rater.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser masterRater ON masterRater.UserId = header.MasterRater AND masterRater.TenantId = {tenantId}
            LEFT JOIN dbo.tblActionPlan filterAction ON filterAction.ActionPlanCatalogId = c.ActionPlanCatalogId
                AND EXISTS (SELECT 1 FROM dbo.tblPlaningLevel filterLevel WHERE filterLevel.LevelId = filterAction.LevelId AND filterLevel.TenantId = {tenantId})
            LEFT JOIN dbo.tblUser filterManager ON filterManager.UserId = filterAction.Modir AND filterManager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser filterFacilitator ON filterFacilitator.UserId = filterAction.Payeshgar AND filterFacilitator.TenantId = {tenantId}
            CROSS APPLY (
                SELECT TOP (1) ap.ActionPlanId, ap.LevelId, ap.Payeshgar, ap.Modir
                FROM dbo.tblActionPlan ap WHERE ap.ActionPlanCatalogId = c.ActionPlanCatalogId AND ap.PlanId = {planId}
                ORDER BY ap.ActionPlanId
            ) firstAction
            JOIN dbo.tblPlaningLevel actionLevel ON actionLevel.LevelId = firstAction.LevelId AND actionLevel.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser actionFacilitator ON actionFacilitator.UserId = firstAction.Payeshgar AND actionFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser actionManager ON actionManager.UserId = firstAction.Modir AND actionManager.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeFacilitator ON committeeFacilitator.UserId = actionLevel.Facilitator AND committeeFacilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser committeeResponsible ON committeeResponsible.UserId = actionLevel.ResponsibleId AND committeeResponsible.TenantId = {tenantId}
            CROSS APPLY (SELECT CASE
                WHEN role.RoleName = 'Tashilgar' AND actionFacilitator.UserId IS NOT NULL THEN actionFacilitator.UserId
                WHEN role.RoleName = 'Modiriat' AND actionManager.UserId IS NOT NULL THEN actionManager.UserId
                WHEN role.RoleName = 'DabirComite' AND committeeFacilitator.UserId IS NOT NULL THEN committeeFacilitator.UserId
                WHEN role.RoleName = 'RaeesComite' AND committeeResponsible.UserId IS NOT NULL THEN committeeResponsible.UserId
                WHEN role.RoleName = 'MasterRater' AND masterRater.UserId IS NOT NULL THEN masterRater.UserId
                ELSE NULL END AS AssigneeId) assignment
            WHERE cs.EntityName = 'EvaluationAction' AND cs.OperationType = 'create' AND cs.OutCome = 'confirm'
              AND (({completed == true} = 1 AND cs.ToRoleId IS NULL AND ea.confirmStatus = cs.NewStatus AND ea.confirmStatus <> 0)
                OR (({completed == true} = 0 OR cs.ToRoleId IS NOT NULL)
                    AND ea.confirmStatus = cs.OldStatus AND ea.confirmStatus NOT IN (0, 20, 50)))
              AND ({filter} IS NULL OR c.Description LIKE '%' + {filter} + '%'
                OR role.RoleDes LIKE '%' + {filter} + '%' OR {prefix} LIKE '%' + {filter} + '%'
                OR CONCAT(masterRater.NameF, ' ', masterRater.FamilyF) LIKE '%' + {filter} + '%'
                OR CONCAT(rater.NameF, ' ', rater.FamilyF) LIKE '%' + {filter} + '%'
                OR l.DesLevel LIKE '%' + {filter} + '%'
                OR CONCAT(filterManager.NameF, ' ', filterManager.FamilyF) LIKE '%' + {filter} + '%'
                OR CONCAT(filterFacilitator.NameF, ' ', filterFacilitator.FamilyF) LIKE '%' + {filter} + '%')
              AND (role.RoleName <> 'Tashilgar' OR firstAction.Payeshgar IS NULL OR actionFacilitator.UserId IS NOT NULL)
              AND (role.RoleName <> 'Modiriat' OR firstAction.Modir IS NULL OR actionManager.UserId IS NOT NULL)
              AND (role.RoleName <> 'DabirComite' OR actionLevel.Facilitator IS NULL OR committeeFacilitator.UserId IS NOT NULL)
              AND (role.RoleName <> 'RaeesComite' OR actionLevel.ResponsibleId IS NULL OR committeeResponsible.UserId IS NOT NULL)
              AND (role.RoleName <> 'MasterRater' OR masterRater.UserId IS NOT NULL)
              AND EXISTS (SELECT 1 FROM dbo.tblUser currentUser WHERE currentUser.UserId = {userId} AND currentUser.TenantId = {tenantId})
              AND (EXISTS (SELECT 1 FROM dbo.tblUserRoles ur JOIN dbo.tblRoles adminRole ON adminRole.RoleId = ur.RoleId
                           WHERE ur.UserId = {userId} AND adminRole.RoleName = 'Administrators')
                OR assignment.AssigneeId = {userId}
                OR (assignment.AssigneeId IS NULL AND role.RoleName <> 'MasterRater'
                    AND EXISTS (SELECT 1 FROM dbo.tblUserRoles ur WHERE ur.UserId = {userId} AND ur.RoleId = cs.FromRoleId)
                    AND EXISTS (SELECT 1 FROM dbo.tblPlaningLevelUser membership WHERE membership.UserId = {userId} AND membership.LevelId = l.LevelId)))
            """).ToListAsync(cancellationToken);

        return CartableMeasureCatalogQueries.MapRows(rows, "EvaluationAction", prefix, false, aggregate: false);
    }
}
