-- Stage 42 | DBA-only deployment; not an automatic migration.
-- Execute in the intended SEM database after comparing the current procedure
-- definition to db.sql. If it differs, merge only the marked PCN block.
-- Save the currently deployed procedure definition before applying this script.
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
ALTER PROCEDURE [dbo].[Report_StrategyMapDashboard]
	@PlanId int,
	@LevelId int,
	@Month int
AS
BEGIN

	
	DECLARE @StrategyMapDashboard TABLE
	(
		StrategyMapDashboardId int identity(1, 1),
		StrategyMapDashboardPerspectId int ,
		PerspectDes nvarchar(150),-- نام منظر
		StrategyObjectCountEachPerspective int,-- تعداد هدف هر منظر
		SumMeasureWeightKolEachPerspective decimal(18,4),  -- نمره کل هر منظر
		SumMeasureWeightFromEachPerspective decimal(18,4),  -- عدد شروع
		SumMeasureWeightToEachPerspective decimal(18,4),  -- عدد پایان
		PCNEachPerspective decimal(18,4),
		PCNKol decimal(18,4),-- درصد تحقق تابلو کل اهداف
		PCNFrom decimal(18,4),-- عدد شروع کل
		PCNTo decimal(18,4), -- عدد پایان کل
		StrategyObjectCountKol int -- تعداد کل اهداف تابلو
			
	)
	SET NOCOUNT ON;

--###############################################################################################################################
--DECLARE @StrategyObjectCount int = (SELECT COUNT (DISTINCT StrategyObjectId) FROM [dbo].[tblStrategyObject] s
--join dbo.tblPerspective p on s.PerspectId = p.PerspectId where s.LevelId = @LevelId and s.PlanId  = @PlanId )


	INSERT INTO @StrategyMapDashboard
	SELECT DISTINCT  p.PerspectId , p.DesPerspectF 
	,[dbo].[fn_StrategyObjectCountByPerspectId](p.PerspectId) as StrategyObjectCount
	,P.Weight,null ,null,null,null,null,null,  [dbo].[fn_StrategyObjectCountByPlanIdandLevelId](@PlanId,@LevelId) as StrategyObjectCountKol 
		FROM dbo.tblPerspective p join [dbo].[tblStrategyObject] s on s.PerspectId = p.PerspectId
		where  P.PlanId = @PlanId and p.LevelId = @LevelId and p.ParentId is null
union
	SELECT DISTINCT  p.PerspectId 
	,p.DesPerspectF +[dbo].[fn_PerspectParentDesByPerspectId]( p.PerspectId) 
	,[dbo].[fn_StrategyObjectCountByPerspectId](p.PerspectId) as StrategyObjectCount
	,P.Weight ,null,null,null,null,null,null,  [dbo].[fn_StrategyObjectCountByPlanIdandLevelId](@PlanId,@LevelId) as StrategyObjectCountKol 
		FROM dbo.tblPerspective p join [dbo].[tblStrategyObject] s on s.PerspectId = p.PerspectId
		where  P.PlanId = @PlanId and p.LevelId = @LevelId and p.ParentId is not null

--###############################################################################################################################
 
		declare @SumMeasureWeightKolEachPerspective decimal(18,4) = (SELECT SUM(m.Weight)
								FROM dbo.tblDimMeasureCatalog MC 
								join dbo.tblDimMeasure M ON MC.DimMeasureCatalogId = M.DimMeasureCatalogId 
								join [dbo].[tblDimMeasureActPlan] map on map.DimMeasureId = m.MeasureId 
								join [dbo].[tblStrategyObject] so on so.StrategyObjectId = m.StrategyObjectId
								join [dbo].[tblPerspective] p on p.PerspectId = so.PerspectId
								join @StrategyMapDashboard smd on smd.StrategyMapDashboardPerspectId = so.PerspectId
								WHERE M.PlanId = @PlanId AND MC.LevelId = @LevelId and map.Month = @Month  ) 
	
	
	declare @SumMeasureWeightFromEachPerspective decimal(18,4) = (SELECT SUM(m.Weight * [dbo].[fn_CalcMeasurePCNNewByMeasureIdAndMonth](m.MeasureId , map.Month))
								FROM dbo.tblDimMeasureCatalog MC 
								join dbo.tblDimMeasure M ON MC.DimMeasureCatalogId = M.DimMeasureCatalogId 
								join [dbo].[tblDimMeasureActPlan] map on map.DimMeasureId = m.MeasureId 
								join [dbo].[tblStrategyObject] so on so.StrategyObjectId = m.StrategyObjectId
								join [dbo].[tblPerspective] p on p.PerspectId = so.PerspectId
								join @StrategyMapDashboard smd on smd.StrategyMapDashboardPerspectId = so.PerspectId
								WHERE M.PlanId = @PlanId AND MC.LevelId = @LevelId and map.Month = @Month and map.PlanValue is not null)

	declare @SumMeasureWeightToEachPerspective decimal(18,4) = (SELECT SUM(m.Weight)
								FROM dbo.tblDimMeasureCatalog MC 
								join dbo.tblDimMeasure M ON MC.DimMeasureCatalogId = M.DimMeasureCatalogId 
								join [dbo].[tblDimMeasureActPlan] map on map.DimMeasureId = m.MeasureId 
								join [dbo].[tblStrategyObject] so on so.StrategyObjectId = m.StrategyObjectId
								join [dbo].[tblPerspective] p on p.PerspectId = so.PerspectId
								join @StrategyMapDashboard smd on smd.StrategyMapDashboardPerspectId = so.PerspectId
								WHERE M.PlanId = @PlanId AND MC.LevelId = @LevelId and map.Month = @Month and map.PlanValue is not null)

	-- STAGE42_PCN_BEGIN
	DECLARE @PCNEachPerspective decimal(18,4) =
		CASE WHEN @SumMeasureWeightFromEachPerspective > 0
		          AND @SumMeasureWeightToEachPerspective > 0
		     THEN @SumMeasureWeightFromEachPerspective / @SumMeasureWeightToEachPerspective
		     ELSE NULL
		END;
	-- STAGE42_PCN_END



	declare @PCNKol decimal(18,4) = (SELECT SUM(m.Weight)
								FROM dbo.tblDimMeasureCatalog MC 
								join dbo.tblDimMeasure M ON MC.DimMeasureCatalogId = M.DimMeasureCatalogId 
								join [dbo].[tblDimMeasureActPlan] map on map.DimMeasureId = m.MeasureId 
								join [dbo].[tblStrategyObject] so on so.StrategyObjectId = m.StrategyObjectId
								WHERE M.PlanId = @PlanId AND MC.LevelId = @LevelId and map.Month = @Month  ) 
	
	
	declare @PCNFrom decimal(18,4) = (SELECT SUM(m.Weight * [dbo].[fn_CalcMeasurePCNNewByMeasureIdAndMonth](m.MeasureId , map.Month))
								FROM dbo.tblDimMeasureCatalog MC 
								join dbo.tblDimMeasure M ON MC.DimMeasureCatalogId = M.DimMeasureCatalogId 
								join [dbo].[tblDimMeasureActPlan] map on map.DimMeasureId = m.MeasureId 
								join [dbo].[tblStrategyObject] so on so.StrategyObjectId = m.StrategyObjectId
								WHERE M.PlanId = @PlanId AND MC.LevelId = @LevelId and map.Month = @Month and map.PlanValue is not null)

	declare @PCNTo decimal(18,4) = (SELECT SUM(m.Weight)
								FROM dbo.tblDimMeasureCatalog MC 
								join dbo.tblDimMeasure M ON MC.DimMeasureCatalogId = M.DimMeasureCatalogId 
								join [dbo].[tblDimMeasureActPlan] map on map.DimMeasureId = m.MeasureId 
								join [dbo].[tblStrategyObject] so on so.StrategyObjectId = m.StrategyObjectId
								WHERE M.PlanId = @PlanId AND MC.LevelId = @LevelId and map.Month = @Month and map.PlanValue is not null)

--###############################################################################################################################
	

	
		UPDATE @StrategyMapDashboard 
			SET SumMeasureWeightKolEachPerspective  = @SumMeasureWeightKolEachPerspective
       

       UPDATE @StrategyMapDashboard 
			SET SumMeasureWeightFromEachPerspective  = @SumMeasureWeightFromEachPerspective								

		UPDATE @StrategyMapDashboard 
			SET SumMeasureWeightToEachPerspective  = @SumMeasureWeightToEachPerspective


       UPDATE @StrategyMapDashboard 
			SET PCNFrom  = @PCNFrom
       

       UPDATE @StrategyMapDashboard 
			SET PCNTo	  = @PCNTo								

		UPDATE @StrategyMapDashboard 
			SET PCNKol  = @PCNKol

	
		UPDATE @StrategyMapDashboard 
			SET PCNEachPerspective  = @PCNEachPerspective

		

	SELECT DISTINCT * FROM @StrategyMapDashboard 
END
GO
