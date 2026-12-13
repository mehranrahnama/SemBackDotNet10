using global::Common.utils;

namespace SemBackDotNet10.measureDomain.service.impl;

internal sealed record MeasureProgressInput(long Id, int Month, bool Active, decimal? DailyValue);
internal sealed record MeasureProgressResult(long Id, int Month, bool Active, decimal? DailyValue, decimal? ActualValue);

internal static class MeasureProgressCalculator
{
    public static IReadOnlyList<MeasureProgressResult> Calculate(
        IReadOnlyList<MeasureProgressInput> inputs, int evaluationType, string tenant, int currentMonth)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(tenant);
        if (evaluationType is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(evaluationType));
        if (currentMonth is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(currentMonth));
        if (inputs.Any(input => input.Month is < 1 or > 12) ||
            inputs.Select(input => input.Month).Distinct().Count() != inputs.Count ||
            inputs.Select(input => input.Id).Distinct().Count() != inputs.Count)
            throw new ArgumentException("Measure progress months and identifiers must be valid and unique.", nameof(inputs));

        var ordered = inputs.OrderBy(input => input.Month).ToArray();
        var results = new List<MeasureProgressResult>(ordered.Length);
        decimal total = 0;
        var count = 0;
        decimal? lastDaily = null;
        decimal? lastActual = null;
        var copyPastValues = !string.Equals(tenant, TenantNameConstants.TENANT_SEFIDDASH, StringComparison.OrdinalIgnoreCase);

        foreach (var input in ordered)
        {
            var daily = input.Active ? input.DailyValue : null;
            decimal? actual;
            if (daily.HasValue)
            {
                total += daily.Value;
                count++;
                actual = evaluationType switch
                {
                    2 => total,
                    3 => decimal.Truncate(total / count * 10000m) / 10000m,
                    _ => daily
                };
                lastDaily = daily;
                lastActual = actual;
            }
            else if (copyPastValues && input.Month < currentMonth)
            {
                daily = lastDaily;
                actual = lastActual;
            }
            else actual = null;

            results.Add(new MeasureProgressResult(input.Id, input.Month, input.Active, daily, actual));
        }

        if (string.Equals(tenant, TenantNameConstants.TENANT_IRISA, StringComparison.Ordinal))
        {
            MeasureProgressResult? lastActive = null;
            for (var index = 0; index < results.Count; index++)
            {
                var result = results[index];
                if (result.Active) lastActive = result;
                else if (lastActive is not null)
                    results[index] = result with { DailyValue = lastActive.DailyValue, ActualValue = lastActive.ActualValue };
            }
        }

        return results;
    }
}
