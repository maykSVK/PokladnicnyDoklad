using System.IO;

namespace PosFilter;

public enum PaymentGroup { Cash, Card, Mixed, Other }

public sealed record ItemRow(DateTime Date, string PosName, string ReceiptNumber, string PaymentType, PaymentGroup Group, string Name,
    long? Plu, decimal Amount, decimal UnitRevenue, decimal TaxBase, decimal Revenue, string Currency)
{
    public long PosId { get; init; }
}

public sealed record ItemSummaryRow(string PosName, string Name, long? Plu, decimal Amount, decimal UnitRevenue,
    decimal TaxBase, decimal Revenue, string Currency);

public sealed record ReceiptRow(DateTime Date, string PosName, string ReceiptNumber, string DocumentType,
    string PaymentType, PaymentGroup Group, decimal Cash, decimal Card, string OtherPayments, decimal Other, decimal DocumentValue, string Currency);

public sealed record SummaryRow(string PosName, string Currency, int ReceiptCount, decimal Cash, decimal Card,
    decimal Other, decimal DocumentValue, int MixedCount);

public sealed record Report(string Company, DateTime From, DateTime To, List<ItemRow> Items,
    List<ReceiptRow> Receipts, List<SummaryRow> Summaries)
{
    public IEnumerable<ItemRow> GetItems(PaymentGroup? group) =>
        group is null ? Items : Items.Where(item => item.Group == group);

    public IEnumerable<ItemSummaryRow> GetGroupedItems(PaymentGroup? group) =>
        GetItems(group)
            .GroupBy(item => new { item.PosId, item.PosName, item.Name, item.Plu, item.UnitRevenue, item.Currency })
            .Select(g => new ItemSummaryRow(g.Key.PosName, g.Key.Name, g.Key.Plu, g.Sum(i => i.Amount),
                g.Key.UnitRevenue, g.Sum(i => ReportTotals.Round(i.TaxBase)), g.Sum(i => ReportTotals.Round(i.Revenue)),
                g.Key.Currency));

    public static Report Create(string company, DateTime from, DateTime to, IReadOnlyList<SalesPoint> selected, IEnumerable<Receipt> source,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var duplicateNames = selected.GroupBy(x => x.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var points = selected.ToDictionary(x => x.Id, x => duplicateNames.Contains(x.Name) ? $"{x.Name} [#{x.Id}]" : x.Name);
        var items = new List<ItemRow>();
        var receipts = new List<ReceiptRow>();
        foreach (var receipt in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!points.TryGetValue(receipt.PosId, out var posName)) continue;
            if (receipt.Items is null || receipt.Payments is null || string.IsNullOrWhiteSpace(receipt.CurrencyCode))
                throw new InvalidDataException("Doklad obsahuje neúplné údaje o položkách, platbách alebo mene.");
            if (receipt.Items.Count == 0) continue;
            var date = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(receipt.IssuedAt), EmSystemClient.SlovakTimeZone).DateTime;
            var payments = receipt.Payments.Where(p => p.Value != 0).ToList();
            var group = payments.Count switch
            {
                > 1 => PaymentGroup.Mixed,
                1 when payments[0].Key == "CASH" => PaymentGroup.Cash,
                1 when payments[0].Key == "CARD" => PaymentGroup.Card,
                _ => PaymentGroup.Other
            };
            var type = group switch
            {
                PaymentGroup.Cash => "Hotovosť",
                PaymentGroup.Card => "Karta",
                PaymentGroup.Mixed => "Zmiešaná",
                _ => payments.Count == 0 ? "Neuvedená" : payments[0].Key
            };
            decimal cash = receipt.Payments.GetValueOrDefault("CASH");
            decimal card = receipt.Payments.GetValueOrDefault("CARD");
            var other = payments.Where(p => p.Key is not ("CASH" or "CARD")).ToList();
            string otherText = string.Join(", ", other.Select(p => $"{p.Key}: {p.Value:0.00}"));
            string number = receipt.ReceiptNumber?.ToString() ?? $"ID {receipt.Id}";
            receipts.Add(new(date, posName, number, receipt.DocumentType, type, group, cash, card, otherText,
                other.Sum(p => p.Value), receipt.DocumentValue, receipt.CurrencyCode));
            items.AddRange(receipt.Items.Select(i => new ItemRow(date, posName, number, type, group, i.Name, i.Plu,
                i.Amount, i.UnitRevenue, i.TaxBase, i.Revenue, receipt.CurrencyCode) { PosId = receipt.PosId }));
        }
        cancellationToken.ThrowIfCancellationRequested();
        var summaries = receipts.GroupBy(r => new { r.PosName, r.Currency })
            .Select(g => new SummaryRow(g.Key.PosName, g.Key.Currency, g.Count(), g.Sum(x => x.Cash),
                g.Sum(x => x.Card), g.Sum(x => x.Other), g.Sum(x => x.DocumentValue), g.Count(x => x.Group == PaymentGroup.Mixed)))
            .OrderBy(x => x.PosName).ThenBy(x => x.Currency).ToList();
        return new(company, from.Date, to.Date, items, receipts, summaries);
    }
}
