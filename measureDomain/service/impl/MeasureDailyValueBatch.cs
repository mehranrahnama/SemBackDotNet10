using global::Common.utils;

namespace SemBackDotNet10.measureDomain.service.impl;

// Pure staging step, not a write service. The caller must supply complete non-deleted
// months for each source, pre-authorized from persisted tenant/level assignments.
// A successful plan still requires transactional propagation when Propagate is true.
internal static class MeasureDailyValueBatch
{
    internal sealed record Edit(long Id, decimal? DailyValue);
    internal sealed record Source(long MeasureId, string? Name, int EvaluationType,
        bool HasCommittee, bool Propagate, IReadOnlyList<MeasureProgressInput> Months);
    internal sealed record Error(long Id, string? Title, string Message);
    internal sealed record Change(long MeasureId, bool Propagate, IReadOnlyList<MeasureProgressResult> Months);
    internal sealed record Plan(IReadOnlyList<Change> Changes, IReadOnlyList<Error> Errors);

    internal static Plan Prepare(IReadOnlyList<Edit> edits, IReadOnlyList<Source> sources,
        string tenant, int currentMonth)
    {
        ArgumentNullException.ThrowIfNull(edits);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenant);
        if (currentMonth is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(currentMonth));

        var byRow = new Dictionary<long, Source>();
        var measureIds = new HashSet<long>();
        foreach (var source in sources)
        {
            if (source.MeasureId <= 0 || !measureIds.Add(source.MeasureId))
                throw new ArgumentException("Source measure identifiers must be valid and unique.", nameof(sources));
            foreach (var month in source.Months)
                if (month.Id <= 0 || !byRow.TryAdd(month.Id, source))
                    throw new ArgumentException("Source row identifiers must be valid and unique.", nameof(sources));
        }

        var errors = new List<Error>();
        var groups = new Dictionary<long, (Source Source, List<Edit> Edits)>();
        foreach (var edit in edits)
        {
            if (!byRow.TryGetValue(edit.Id, out var source))
            {
                errors.Add(Unavailable(edit.Id));
                continue;
            }
            if (!source.HasCommittee && !string.Equals(tenant, TenantNameConstants.TENANT_IRISA, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(new(edit.Id, source.Name, "شاخص به هیچ کمیته‌ای متصل نیست."));
                continue;
            }
            if (!FitsColumn(edit.DailyValue))
            {
                errors.Add(new(edit.Id, source.Name, "مقدار روزانه خارج از محدوده یا دقت مجاز است."));
                continue;
            }
            if (!groups.TryGetValue(source.MeasureId, out var group))
            {
                group = (source, []);
                groups.Add(source.MeasureId, group);
            }
            group.Edits.Add(edit);
        }
        if (errors.Count != 0) return new([], errors);

        var changes = new List<Change>();
        foreach (var (source, groupEdits) in groups.Values)
        {
            var values = new Dictionary<long, decimal?>();
            foreach (var edit in groupEdits) values[edit.Id] = edit.DailyValue;
            var inputs = source.Months.Select(row => values.TryGetValue(row.Id, out var daily)
                ? row with { DailyValue = daily } : row).ToArray();
            try
            {
                var calculated = MeasureProgressCalculator.Calculate(inputs, source.EvaluationType, tenant, currentMonth);
                if (calculated.Any(row => !FitsColumn(row.DailyValue) || !FitsColumn(row.ActualValue)))
                    throw new OverflowException();
                changes.Add(new(source.MeasureId, source.Propagate, calculated));
            }
            catch (Exception ex) when (ex is ArgumentException or OverflowException)
            {
                foreach (var edit in groupEdits)
                    errors.Add(new(edit.Id, source.Name, "خطایی در محاسبه مقادیر پیشرفت ها رخ داد!"));
            }
        }

        return errors.Count == 0 ? new(changes, []) : new([], errors);
    }

    internal static Error Unavailable(long id) => new(id, null, "ردیف شاخص در دسترس نیست.");

    // dbo.tblDimMeasureActPlan stores DailyValue and ActualValue as decimal(22, 4).
    private static bool FitsColumn(decimal? value) => value is not decimal number ||
        number is > -1000000000000000000m and < 1000000000000000000m && decimal.Round(number, 4) == number;
}
