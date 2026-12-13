using System.Globalization;
using System.Text.RegularExpressions;
using SemBackDotNet10.Common.exception;

namespace SemBackDotNet10.actionDomain.service.impl;

public static class ActionCatalogDateValidator
{
    public static void Validate(string? startDate, string? endDate)
    {
        var maxYear = new PersianCalendar().GetYear(DateTime.Now) + 10;
        if (!IsInRange(startDate, maxYear) || !IsInRange(endDate, maxYear))
            throw new BusinessException("بازه زمانی اقدام مجاز نیست.");
        var start = startDate!.Split('/').Select(part => int.Parse(part, CultureInfo.InvariantCulture)).ToArray();
        var end = endDate!.Split('/').Select(part => int.Parse(part, CultureInfo.InvariantCulture)).ToArray();
        if ((start[0], start[1], start[2]).CompareTo((end[0], end[1], end[2])) > 0)
            throw new BusinessException("تاریخ شروع اقدام باید قبل از تاریخ پایان باشد.");
    }

    public static bool AreSameDate(string? first, string? second)
    {
        if (string.Equals(first, second, StringComparison.Ordinal)) return true;
        if (first is null || second is null ||
            !Regex.IsMatch(first, @"\A[0-9]{4}/[0-9]{1,2}/[0-9]{1,2}\z") ||
            !Regex.IsMatch(second, @"\A[0-9]{4}/[0-9]{1,2}/[0-9]{1,2}\z")) return false;
        var firstParts = first.Split('/');
        var secondParts = second.Split('/');
        return firstParts.Zip(secondParts, (left, right) =>
            int.Parse(left, CultureInfo.InvariantCulture) == int.Parse(right, CultureInfo.InvariantCulture)).All(equal => equal);
    }

    private static bool IsInRange(string? date, int maxYear)
    {
        if (date is null || !Regex.IsMatch(date, @"\A[0-9]{4}/[0-9]{1,2}/[0-9]{1,2}\z")) return false;
        var parts = date.Split('/');
        var year = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var month = int.Parse(parts[1], CultureInfo.InvariantCulture);
        var day = int.Parse(parts[2], CultureInfo.InvariantCulture);
        if (year < 1395 || year > maxYear || month is < 1 or > 12 || day < 1) return false;
        return day <= new PersianCalendar().GetDaysInMonth(year, month);
    }
}
