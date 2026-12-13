using SemBackDotNet10.measureDomain.model.dto;

namespace SemBackDotNet10.measureDomain.controller;

public static class MeasureReplanComparison
{
    public static void Merge(IReadOnlyList<MeasureActPlanDto> active, IReadOnlyList<MeasureActPlanDto> expired)
    {
        if (expired.Count == 0) return;
        foreach (var current in active)
        {
            var previous = expired.FirstOrDefault(item => item.Month == current.Month);
            current.PlanValueNew = current.PlanValue;
            current.ActualValueNew = current.ActualValue;
            current.DailyValueNew = current.DailyValue;
            current.MonthPlanValueNew = current.MonthPlanValue;
            current.PlanValue = previous?.PlanValue;
            current.ActualValue = previous?.ActualValue;
            current.DailyValue = previous?.DailyValue;
            current.MonthPlanValue = previous?.MonthPlanValue;
        }
    }
}
