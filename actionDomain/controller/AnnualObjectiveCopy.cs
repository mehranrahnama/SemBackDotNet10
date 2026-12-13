using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.actionDomain.controller;

internal static class AnnualObjectiveCopy
{
    public static async Task<long?> FindOrCreateAsync(ServiceRuntime runtime, long tenantId, long sourceActionId,
        long targetPlanId, DateTime now, CancellationToken ct)
    {
        var sources = await runtime.Db.Database.SqlQuery<AnnualObjectiveSource>($"""
            SELECT CAST(objective.strategyobjectid AS bigint) AS Id,
                   CAST(objective.levelid AS bigint) AS LevelId,
                   CAST(objective.perspectid AS bigint) AS PerspectiveId,
                   objective.title AS Title
            FROM dbo.tblactionplan ap WITH (UPDLOCK, HOLDLOCK)
            JOIN dbo.tblstrategyobject objective WITH (UPDLOCK, HOLDLOCK) ON objective.strategyobjectid = ap.strategyobjectid
            JOIN dbo.tblplaninglevel level ON level.levelid = objective.levelid
            WHERE ap.actionplanid = {sourceActionId} AND ap.isdeleted = 0
              AND objective.isdeleted = 0 AND level.tenantid = {tenantId}
            """).ToListAsync(ct);
        if (sources.Count != 1 || sources[0].PerspectiveId is not long sourcePerspectiveId) return null;
        var source = sources[0];
        var existing = await runtime.Db.Database.SqlQuery<long>($"""
            SELECT CAST(objective.strategyobjectid AS bigint) AS Value
            FROM dbo.tblstrategyobject objective WITH (UPDLOCK, HOLDLOCK)
            WHERE objective.levelid = {source.LevelId} AND objective.planid = {targetPlanId}
              AND objective.title = {source.Title} AND objective.isdeleted = 0
            """).ToListAsync(ct);
        if (existing.Count > 1) return null;
        if (existing.Count == 1) return existing[0];

        var perspectiveId = await FindOrCreatePerspectiveAsync(runtime, tenantId, source.LevelId,
            sourcePerspectiveId, targetPlanId, now, ct);
        if (perspectiveId is null) return null;

        var created = await runtime.Db.Database.SqlQuery<long>($"""
            DECLARE @created TABLE (id int);
            INSERT INTO dbo.tblstrategyobject
                (levelid, mainstrategyid, code, title, weight, themeid, planid, perspectid, isdeleted,
                 originid, createddate, modifieddate, version, createdby, modifiedby)
            OUTPUT inserted.strategyobjectid INTO @created
            SELECT {source.LevelId}, NULL, source.code, source.title, source.weight, NULL,
                   {targetPlanId}, {perspectiveId}, source.isdeleted, NULL, {now}, {now}, 0,
                   {runtime.User.Id}, {runtime.User.Id}
            FROM dbo.tblstrategyobject source
            WHERE source.strategyobjectid = {source.Id};
            SELECT CAST(id AS bigint) AS Value FROM @created
            """).ToListAsync(ct);
        return created.Count == 1 ? created[0] : null;
    }

    private static async Task<long?> FindOrCreatePerspectiveAsync(ServiceRuntime runtime, long tenantId,
        long targetLevelId, long sourcePerspectiveId, long targetPlanId, DateTime now, CancellationToken ct)
    {
        var pending = new Stack<AnnualPerspectiveSource>();
        var visited = new HashSet<long>();
        long? current = sourcePerspectiveId;
        long? targetParent = null;
        while (current is long id)
        {
            if (!visited.Add(id) || visited.Count > 100) return null;
            var sources = await runtime.Db.Database.SqlQuery<AnnualPerspectiveSource>($"""
                SELECT CAST(p.perspectid AS bigint) AS Id, CAST(p.parentid AS bigint) AS ParentId,
                       p.desperspectf AS Title
                FROM dbo.tblperspective p WITH (UPDLOCK, HOLDLOCK)
                JOIN dbo.tblplaninglevel level ON level.levelid = p.levelid
                WHERE p.perspectid = {id} AND level.tenantid = {tenantId}
                """).ToListAsync(ct);
            if (sources.Count != 1) return null;
            var source = sources[0];
            var existing = await runtime.Db.Database.SqlQuery<long>($"""
                SELECT CAST(p.perspectid AS bigint) AS Value FROM dbo.tblperspective p WITH (UPDLOCK, HOLDLOCK)
                WHERE p.levelid = {targetLevelId} AND p.planid = {targetPlanId} AND p.desperspectf = {source.Title}
                """).ToListAsync(ct);
            if (existing.Count > 1) return null;
            if (existing.Count == 1)
            {
                targetParent = existing[0];
                break;
            }
            pending.Push(source);
            current = source.ParentId;
        }

        while (pending.TryPop(out var source))
        {
            var created = await runtime.Db.Database.SqlQuery<long>($"""
                DECLARE @created TABLE (id int);
                INSERT INTO dbo.tblperspective
                    (desperspecte, planid, desperspectf, weight, orders, rank, parentid, code, levelid,
                     originid, createddate, modifieddate, version, createdby, modifiedby)
                OUTPUT inserted.perspectid INTO @created
                SELECT source.desperspecte, {targetPlanId}, source.desperspectf, source.weight, source.orders,
                       source.rank, {targetParent}, source.code, {targetLevelId}, source.originid,
                       {now}, {now}, 0, {runtime.User.Id}, {runtime.User.Id}
                FROM dbo.tblperspective source
                WHERE source.perspectid = {source.Id};
                SELECT CAST(id AS bigint) AS Value FROM @created
                """).ToListAsync(ct);
            if (created.Count != 1) return null;
            targetParent = created[0];
        }
        return targetParent;
    }
}

internal sealed class AnnualObjectiveSource
{
    public long Id { get; set; }
    public long LevelId { get; set; }
    public long? PerspectiveId { get; set; }
    public string Title { get; set; } = string.Empty;
}

internal sealed class AnnualPerspectiveSource
{
    public long Id { get; set; }
    public long? ParentId { get; set; }
    public string Title { get; set; } = string.Empty;
}
