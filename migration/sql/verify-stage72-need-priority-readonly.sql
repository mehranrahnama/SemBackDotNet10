/* Stage 72: read-only preflight. Run ONLY on the designated test database,
   with a read-only login. Set the database name and four approved fixture IDs.
   This does not seed data or apply Stage 42. No user-facing titles are returned. */
SET NOCOUNT ON;
DECLARE @ExpectedDatabase sysname = NULL;
DECLARE @RegularId int = NULL, @NullCreatedId int = NULL,
        @NullVersionId int = NULL, @MissingId int = NULL;

IF @ExpectedDatabase IS NULL OR DB_NAME() COLLATE Latin1_General_100_BIN2 <> @ExpectedDatabase COLLATE Latin1_General_100_BIN2
    THROW 51072, 'Connect to the approved test database and configure its exact name.', 1;
IF @RegularId IS NULL OR @NullCreatedId IS NULL OR @NullVersionId IS NULL OR @MissingId IS NULL
    OR (SELECT COUNT(DISTINCT v.Id) FROM (VALUES (@RegularId), (@NullCreatedId), (@NullVersionId), (@MissingId)) v(Id)) <> 4
    THROW 51073, 'Configure four distinct fixture IDs.', 1;

SELECT c.name AS ColumnName, TYPE_NAME(c.system_type_id) AS SqlType, c.is_nullable AS IsNullable
FROM sys.columns AS c
WHERE c.object_id = OBJECT_ID(N'[analysis].[tblStakeHolderNeedsPriority]', N'U')
ORDER BY c.column_id;

;WITH Inputs AS (
    SELECT v.Scenario, v.Id FROM (VALUES
        (N'regular', @RegularId), (N'null-created-only', @NullCreatedId),
        (N'null-version-only', @NullVersionId), (N'missing', @MissingId)
    ) v(Scenario, Id)
)
SELECT i.Scenario, i.Id AS FixtureId,
       CONVERT(bit, CASE WHEN n.StakeHolderNeedsPriorityId IS NULL THEN 0 ELSE 1 END) AS NeedExists,
       CONVERT(bit, CASE WHEN s.StakeHolderId IS NULL THEN 0 ELSE 1 END) AS StakeholderExists,
       n.Importance, CONVERT(varchar(32), n.Impact, 3) AS StoredImpact,
       CONVERT(bit, CASE WHEN
         (i.Scenario = N'missing' AND n.StakeHolderNeedsPriorityId IS NULL) OR
         (i.Scenario = N'regular' AND s.StakeHolderId IS NOT NULL AND n.createdDate IS NOT NULL AND n.modifiedDate IS NOT NULL AND n.version IS NOT NULL) OR
         (i.Scenario = N'null-created-only' AND s.StakeHolderId IS NOT NULL AND n.createdDate IS NULL AND n.modifiedDate IS NOT NULL AND n.version IS NOT NULL) OR
         (i.Scenario = N'null-version-only' AND s.StakeHolderId IS NOT NULL AND n.createdDate IS NOT NULL AND n.modifiedDate IS NOT NULL AND n.version IS NULL)
       THEN 1 ELSE 0 END) AS FixtureMatches
FROM Inputs i
LEFT JOIN [analysis].[tblStakeHolderNeedsPriority] n ON n.StakeHolderNeedsPriorityId = i.Id
LEFT JOIN [analysis].[tblStakeHolder] s ON s.StakeHolderId = n.StakeHolderId
ORDER BY i.Scenario;
