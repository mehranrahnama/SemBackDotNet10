/* Stage 76: metadata only. Run with DBA approval, on the designated TEST
   database with a read-only login. Set its exact name here. Do not run on production.
   No application rows are read. Empty/NULL catalog results may mean insufficient metadata visibility. */
SET NOCOUNT ON;
DECLARE @ExpectedDatabase sysname = NULL;
IF @ExpectedDatabase IS NULL OR DB_NAME() COLLATE Latin1_General_100_BIN2 <> @ExpectedDatabase COLLATE Latin1_General_100_BIN2
    THROW 51076, 'Connect to the approved test database and configure its exact name.', 1;

SELECT DB_NAME() AS DatabaseName,
       CONVERT(sysname, DATABASEPROPERTYEX(DB_NAME(), 'Collation')) AS DatabaseCollation;

;WITH Expected AS (
    SELECT * FROM (VALUES
        (1, N'tblStakeHolderNeedsPriority', N'tblstakeholderneedspriority', N'StakeHolderNeedsPriorityId', N'stakeholderneedspriorityid', N'int', 4),
        (2, N'tblStakeHolderNeedsPriority', N'tblstakeholderneedspriority', N'StakeHolderId', N'stakeholderid', N'int', 4),
        (3, N'tblStakeHolderNeedsPriority', N'tblstakeholderneedspriority', N'NeedTitle', N'needtitle', N'nvarchar', 1000),
        (4, N'tblStakeHolderNeedsPriority', N'tblstakeholderneedspriority', N'Importance', N'importance', N'tinyint', 1),
        (5, N'tblStakeHolderNeedsPriority', N'tblstakeholderneedspriority', N'Impact', N'impact', N'float', 8),
        (6, N'tblStakeHolder', N'tblStakeHolder', N'StakeHolderId', N'StakeHolderId', N'int', 4),
        (7, N'tblStakeHolder', N'tblStakeHolder', N'StakeHolderTitle', N'StakeHolderTitle', N'nvarchar', 400)
    ) v(Ordinal, DumpTable, EfTable, DumpColumn, EfColumn, DumpType, DumpBytes)
), Names AS (
    SELECT *, QUOTENAME(N'analysis') + N'.' + QUOTENAME(DumpTable) AS DumpObject,
              QUOTENAME(N'analysis') + N'.' + QUOTENAME(EfTable) AS EfObject
    FROM Expected
), Resolution AS (
    SELECT *, OBJECT_ID(DumpObject, N'U') AS DumpObjectId,
              OBJECT_ID(EfObject, N'U') AS EfObjectId,
              COL_LENGTH(DumpObject, DumpColumn) AS DumpResolvedBytes,
              COL_LENGTH(EfObject, EfColumn) AS EfResolvedBytes
    FROM Names
)
SELECT r.Ordinal, r.DumpObject, r.DumpColumn, r.EfObject, r.EfColumn,
       r.DumpObjectId, r.EfObjectId, r.DumpResolvedBytes, r.EfResolvedBytes,
       t.object_id AS CatalogObjectId, s.name AS CatalogSchema, t.name AS CatalogTable, c.name AS CatalogColumn,
       TYPE_NAME(c.system_type_id) AS CatalogType, c.max_length AS CatalogBytes, c.is_nullable AS CatalogNullable,
       r.DumpType, r.DumpBytes,
       CASE WHEN r.EfObjectId IS NULL OR r.EfResolvedBytes IS NULL THEN N'EF name unresolved or metadata hidden'
            WHEN r.DumpObjectId IS NOT NULL AND r.EfObjectId <> r.DumpObjectId THEN N'EF and dump names resolve to different tables'
            ELSE N'EF names resolved; compare visible catalog candidates' END AS EfLookup
FROM Resolution AS r
LEFT JOIN sys.tables AS t ON t.name COLLATE Latin1_General_100_CI_AS = r.DumpTable COLLATE Latin1_General_100_CI_AS
                           AND t.schema_id IN (SELECT schema_id FROM sys.schemas WHERE name COLLATE Latin1_General_100_CI_AS = N'analysis')
LEFT JOIN sys.schemas AS s ON s.schema_id = t.schema_id
LEFT JOIN sys.columns AS c ON c.object_id = t.object_id
                            AND c.name COLLATE Latin1_General_100_CI_AS = r.DumpColumn COLLATE Latin1_General_100_CI_AS
ORDER BY r.Ordinal, t.object_id, c.column_id;
