using Common.model.entity;
using Common.utils.cartable;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;

namespace Common.service.impl;

public sealed class CartableEvaluationFeedbackQueries(SemDbContext db)
{
    public async Task<IReadOnlyList<Cartable>> QueryAsync(long tenantId, long? userId, long? planId,
        string? filter, bool? completed, CancellationToken cancellationToken)
    {
        if (tenantId <= 0 || userId is null or <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var prefix = CartableTaskPrefix.CREATE_EVALUATION_FEEDBACK;
        var rows = await db.Database.SqlQuery<CartableMeasureCatalogRow>($"""
            SELECT DISTINCT CAST(feedback.EvaluationFeedBackId AS bigint) AS EntityId,
                   CAST(l.LevelId AS bigint) AS LevelId, l.DesLevel, question.QuestionTitle AS MeasureName,
                   CAST(NULL AS nvarchar(255)) AS FacilitatorName, CAST(NULL AS nvarchar(255)) AS FacilitatorFamily,
                   CAST(NULL AS nvarchar(255)) AS ManagerName, CAST(NULL AS nvarchar(255)) AS ManagerFamily,
                   feedback.modifiedDate AS SentDate, feedback.createdDate AS CreatedDate, feedback.taskUrl AS TaskUrl,
                   CAST(feedback.confirmStatus AS bigint) AS ConfirmStatus,
                   CASE WHEN feedback.confirmStatus = 20 THEN NULL ELSE role.RoleDes END AS RoleDes,
                   CAST(assignment.AssigneeId AS bigint) AS AssigneeId
            FROM dbo.tblCartableStatus cs
            JOIN dbo.tblRoles role ON role.RoleId = cs.FromRoleId
            JOIN eval.tblEvaluationFeedBack feedback ON feedback.confirmStatus =
                CASE WHEN {completed == true} = 1 THEN cs.NewStatus ELSE cs.OldStatus END AND feedback.taskUrl IS NOT NULL
            JOIN eval.tblEvaluationFeedBackQuestion question ON question.EvaluationFeedBackQuestionId = feedback.EvaluationFeedBackQuestionId
            JOIN eval.tblEvaluationTeamHeaderLevel teamLevel ON teamLevel.EvaluationTeamHeaderLevelId = feedback.EvaluationTeamHeaderLevelId
            JOIN dbo.tblPlaningLevel l ON l.LevelId = teamLevel.LevelId AND l.TenantId = {tenantId}
            JOIN eval.tblEvaluationTeamHeader header ON header.EvaluationTeamHeaderId = teamLevel.EvaluationTeamHeaderId
            JOIN dbo.tblPlanPeriod period ON period.PlanId = header.PlanId AND period.PlanId = {planId}
            LEFT JOIN eval.tblEvaluationTeam team ON team.EvaluationTeamHeaderLevelId = teamLevel.EvaluationTeamHeaderLevelId
                AND EXISTS (SELECT 1 FROM dbo.tblUser teamRater WHERE teamRater.UserId = team.Rater AND teamRater.TenantId = {tenantId})
            LEFT JOIN dbo.tblUser rater ON rater.UserId = team.Rater AND rater.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser masterRater ON masterRater.UserId = header.MasterRater AND masterRater.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser facilitator ON facilitator.UserId = l.Facilitator AND facilitator.TenantId = {tenantId}
            LEFT JOIN dbo.tblUser responsible ON responsible.UserId = l.ResponsibleId AND responsible.TenantId = {tenantId}
            CROSS APPLY (SELECT CASE
                WHEN role.RoleName = 'MasterRater' THEN masterRater.UserId
                WHEN role.RoleName = 'RaeesComite' THEN responsible.UserId
                WHEN role.RoleName = 'DabirComite' THEN facilitator.UserId
                ELSE {userId} END AS AssigneeId) assignment
            WHERE cs.EntityName = 'EvaluationFeedback' AND cs.OperationType = 'create' AND cs.OutCome = 'confirm'
              AND (({completed == true} = 1 AND cs.ToRoleId IS NULL) OR feedback.confirmStatus NOT IN (0, 20))
              AND ({filter} IS NULL OR role.RoleDes LIKE '%' + {filter} + '%' OR {prefix} LIKE '%' + {filter} + '%'
                OR CONCAT(masterRater.NameF, ' ', masterRater.FamilyF) LIKE '%' + {filter} + '%'
                OR CONCAT(rater.NameF, ' ', rater.FamilyF) LIKE '%' + {filter} + '%')
              AND (role.RoleName <> 'MasterRater' OR header.MasterRater IS NULL OR masterRater.UserId IS NOT NULL)
              AND (role.RoleName <> 'RaeesComite' OR l.ResponsibleId IS NULL OR responsible.UserId IS NOT NULL)
              AND (role.RoleName <> 'DabirComite' OR l.Facilitator IS NULL OR facilitator.UserId IS NOT NULL)
              AND EXISTS (SELECT 1 FROM dbo.tblUser currentUser WHERE currentUser.UserId = {userId} AND currentUser.TenantId = {tenantId})
              AND (EXISTS (SELECT 1 FROM dbo.tblUserRoles ur JOIN dbo.tblRoles adminRole ON adminRole.RoleId = ur.RoleId
                           WHERE ur.UserId = {userId} AND adminRole.RoleName = 'Administrators')
                OR (role.RoleName IN ('MasterRater', 'RaeesComite', 'DabirComite') AND assignment.AssigneeId = {userId})
                OR (role.RoleName NOT IN ('MasterRater', 'RaeesComite', 'DabirComite')
                    AND EXISTS (SELECT 1 FROM dbo.tblUserRoles ur WHERE ur.UserId = {userId} AND ur.RoleId = cs.FromRoleId)))
            """).ToListAsync(cancellationToken);

        return CartableMeasureCatalogQueries.MapRows(rows, "EvaluationFeedback", prefix, false, aggregate: false);
    }
}
