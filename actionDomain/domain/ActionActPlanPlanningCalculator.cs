using System;
using System.Collections.Generic;
using SemBackDotNet10.actionDomain.model.entity;

namespace SemBackDotNet10.actionDomain.domain;

/// <summary>
/// Computational portion extracted from ActionActPlanDomainService.java.
/// No database writes, no fabricated repository methods. Caller supplies chronological plans.
/// </summary>
public static class ActionActPlanPlanningCalculator
{
    public static List<ActionActPlan> CalculateDefaultPlanning(
        List<ActionActPlan> plans, decimal yearTarget, decimal yearStartValue)
    {
        ArgumentNullException.ThrowIfNull(plans);
        foreach (var plan in plans) ArgumentNullException.ThrowIfNull(plan);
        int firstYearMonths = 0;
        foreach (var plan in plans)
        {
            firstYearMonths++;
            if (plan.Month == 12) break;
        }
        var values = new decimal[plans.Count];
        CalculateMonthlyValues(values.AsSpan(0, firstYearMonths), yearTarget, yearStartValue);
        if (firstYearMonths < plans.Count)
            CalculateMonthlyValues(values.AsSpan(firstYearMonths), 100m, yearTarget);

        // Do not mutate any plan until both segments have been calculated successfully.
        for (int i = 0; i < plans.Count; i++) plans[i].PlanValue = values[i];
        return plans;
    }

    private static void CalculateMonthlyValues(Span<decimal> values, decimal target, decimal start)
    {
        if (values.Length == 0) return;
        values[^1] = target;
        if (values.Length == 1) return;
        values[0] = start;
        int steps = values.Length - 1;
        decimal difference = target - start;
        // Java uses BigDecimal.setScale(0, DOWN).intValue(). Here overflow is rejected,
        // rather than silently truncating a value outside Int32's supported range.
        int distributable = checked((int)decimal.Truncate(difference));
        int baseline = distributable / steps;
        int remainder = distributable % steps;
        decimal lastValue = start;
        for (int step = 0; step < steps - 1; step++)
        {
            int increment = baseline + (step < remainder ? 1 : 0);
            lastValue += increment;
            values[step + 1] = decimal.Round(lastValue, 0, MidpointRounding.AwayFromZero);
        }
    }
}
