/* Stage 79: catalog-only companion to Stage 76, not Stage 72 execution.
   DBA-approved TEST database, read-only login, no application row reads.
   Run in the same context as the corresponding Stage 76 probe. */
SET NOCOUNT ON;
DECLARE @ExpectedDatabase sysname = NULL;
IF @ExpectedDatabase IS NULL OR DB_NAME() COLLATE Latin1_General_100_BIN2 <> @ExpectedDatabase COLLATE Latin1_General_100_BIN2
    THROW 51079, 'Connect to the approved test database and configure its exact name.', 1;

DECLARE @Stage72Object nvarchar(517) = N'[analysis].[tblStakeHolderNeedsPriority]';
DECLARE @Stage72ObjectId int = OBJECT_ID(@Stage72Object, N'U');

SELECT DB_NAME() AS DatabaseName,
       CONVERT(sysname, DATABASEPROPERTYEX(DB_NAME(), 'Collation')) AS DatabaseCollation,
       @Stage72Object AS Stage72Object, @Stage72ObjectId AS Stage72ObjectId;

;WITH Expected AS (
    SELECT * FROM (VALUES
        (1, N'createdDate',  N'datetime', 8),
        (2, N'modifiedDate', N'datetime', 8),
        (3, N'version',      N'bigint',   8)
    ) v(Ordinal, Stage72Column, DumpType, DumpBytes)
)
SELECT e.Ordinal, e.Stage72Column, e.DumpType, e.DumpBytes,
       COL_LENGTH(@Stage72Object, e.Stage72Column) AS Stage72ResolvedBytes,
       s.name AS CatalogSchema, t.name AS CatalogTable,
       c.column_id AS CatalogColumnId, c.name AS CatalogColumn,
       TYPE_NAME(c.system_type_id) AS CatalogType, c.max_length AS CatalogBytes,
       c.is_nullable AS CatalogNullable,
       CASE WHEN c.column_id IS NULL THEN CONVERT(bit, NULL)
            WHEN c.name COLLATE Latin1_General_100_BIN2 = e.Stage72Column COLLATE Latin1_General_100_BIN2 THEN CONVERT(bit, 1)
            ELSE CONVERT(bit, 0) END AS CatalogExactSpelling
FROM Expected AS e
LEFT JOIN sys.tables AS t ON t.object_id = @Stage72ObjectId
LEFT JOIN sys.schemas AS s ON s.schema_id = t.schema_id
LEFT JOIN sys.columns AS c ON c.object_id = t.object_id
    AND c.name COLLATE Latin1_General_100_CI_AS = e.Stage72Column COLLATE Latin1_General_100_CI_AS
ORDER BY e.Ordinal, c.column_id;
