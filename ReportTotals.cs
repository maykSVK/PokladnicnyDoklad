using System.Globalization;

namespace PosFilter;

public static class ReportTotals
{
    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.ToEven);

    public static IReadOnlyDictionary<string, decimal> ByCurrency<T>(
        IEnumerable<T> rows, Func<T, string> currency, Func<T, decimal> amount) =>
        rows.GroupBy(currency).OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key,
                group => group.Sum(row => Round(amount(row))), StringComparer.Ordinal);

    public static string Format<T>(IEnumerable<T> rows, Func<T, string> currency, Func<T, decimal> amount)
    {
        var totals = ByCurrency(rows, currency, amount);
        return totals.Count == 0 ? "—" : string.Join("\n",
            totals.Select(total => $"{total.Value.ToString("N2", CultureInfo.GetCultureInfo("sk-SK"))} {total.Key}"));
    }
}
