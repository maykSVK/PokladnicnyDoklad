using System.Net;
using System.Net.Http;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using ClosedXML.Excel;
using PdfSharp.Pdf.IO;
using PosFilter;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static Receipt Make(long id, long posId, decimal value, Dictionary<string, decimal> payments, params ReceiptItem[] items) =>
    new() { Id = id, PosId = posId, IssuedAt = 1774769400, DocumentValue = value, CurrencyCode = "EUR",
        DocumentType = "PD", ReceiptNumber = id, Payments = payments, Items = items.ToList() };

var item = new ReceiptItem { Name = "Žltý produkt", Amount = 1, UnitRevenue = 15, TaxBase = 12.2m, Revenue = 15 };
var refund = new ReceiptItem { Name = "Vrátenie", Amount = -1, UnitRevenue = 10, TaxBase = -8.13m, Revenue = -10 };
var report = Report.Create("Test", new DateTime(2026, 3, 29), new DateTime(2026, 3, 29),
    [new SalesPoint(1, "POS"), new SalesPoint(2, "POS")],
    [
        Make(1, 1, 15, new() { ["CASH"] = 8, ["CARD"] = 7 }, item),
        Make(2, 1, -10, new() { ["CARD"] = -10 }, refund),
        Make(3, 1, -226, new()),
        Make(4, 2, 20, new() { ["VOUCHER"] = 20 }, item),
        Make(5, 3, 30, new() { ["CASH"] = 30 }, item),
        Make(6, 2, 5, new() { ["CASH"] = 5 }, item),
        Make(7, 2, 6, new() { ["Karta"] = 6 }, item),
        Make(8, 2, 4, new(), item),
        Make(9, 2, 9, new() { ["CASH"] = 4, ["VOUCHER"] = 5 }, item)
    ]);
Check(report.Receipts.Count == 7 && report.Items.Count == 7, "Only selected receipts with items should be included.");
Check(report.Receipts[0].PaymentType == "Zmiešaná", "Mixed payment must not be allocated to items.");
var first = report.Summaries.Single(s => s.PosName == "POS [#1]");
Check(first.Cash == 8 && first.Card == -3 && first.DocumentValue == 5 && first.MixedCount == 1, "Payment totals or signed returns are incorrect.");
Check(report.Summaries.Single(s => s.PosName == "POS [#2]").Other == 31, "Other payments should remain visible.");
Check(report.GetItems(PaymentGroup.Cash).Count() == 1, "Only cash-only receipts belong in the cash group.");
Check(report.GetItems(PaymentGroup.Card).Single().Revenue == -10, "Card group must include signed returns only.");
Check(report.GetItems(PaymentGroup.Mixed).Count() == 2, "All mixed receipts must remain separate.");
Check(report.GetItems(PaymentGroup.Other).Count() == 3, "Unknown and absent payments must not be classified as card or cash.");

var cardTotals = ReportTotals.ByCurrency(report.GetItems(PaymentGroup.Card), i => i.Currency, i => i.Revenue);
Check(cardTotals.Count == 1 && cardTotals["EUR"] == -10, "Item totals must follow the selected payment filter and retain refunds.");
var mixedTotals = ReportTotals.ByCurrency(report.GetItems(PaymentGroup.Mixed), i => i.Currency, i => i.Revenue);
Check(mixedTotals["EUR"] == 30, "Mixed items must be totaled separately.");
var receiptCash = ReportTotals.ByCurrency(report.Receipts, r => r.Currency, r => r.Cash);
var summaryCash = ReportTotals.ByCurrency(report.Summaries, s => s.Currency, s => s.Cash);
Check(receiptCash["EUR"] == 17 && summaryCash["EUR"] == 17, "Receipt and summary totals must count each payment once.");
var manyRows = Enumerable.Repeat(report.Items[0], 2000).Append(report.Items[1])
    .Append(report.Items[0] with { Currency = "USD", Revenue = 7 });
var currencyTotals = ReportTotals.ByCurrency(manyRows, i => i.Currency, i => i.Revenue);
Check(currencyTotals.Count == 2 && currencyTotals["EUR"] == 29990 && currencyTotals["USD"] == 7,
    "Totals must include every loaded row and keep currencies separate.");
Check(ReportTotals.Format(Array.Empty<ItemRow>(), i => i.Currency, i => i.Revenue) == "—",
    "An empty view must not invent a currency.");
var fractionalRows = Enumerable.Repeat(report.Items[0] with { TaxBase = 8.403m }, 3);
Check(ReportTotals.ByCurrency(fractionalRows, i => i.Currency, i => i.TaxBase)["EUR"] == 25.20m,
    "Header sums must match the amounts rounded for display in each row.");
using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try
    {
        Report.Create("Test", DateTime.Today, DateTime.Today, [], [], cancelled.Token);
        throw new Exception("A cancelled report must not complete.");
    }
    catch (OperationCanceledException) { }
}

Exception? uiFailure = null;
var uiThread = new Thread(() =>
{
    try
    {
        var window = new MainWindow(() => null);
        window.DisplayReport(report);
        window.SetBusy(true, "Načítavajú sa doklady…");
        Check(window.BusyPanel.Visibility == Visibility.Visible && window.CancelButton.IsEnabled &&
              !window.ExcelButton.IsEnabled && window.BusyMessage.Text == "Načítavajú sa doklady…",
              "Loading must display its message, allow cancellation and disable exports.");
        window.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!window.CancelButton.IsEnabled && window.BusyMessage.Text == "Načítanie sa ruší…",
              "Cancelling must update the loader and prevent repeated cancellation.");
        window.SetBusy(false);
        Check(window.BusyPanel.Visibility == Visibility.Collapsed && window.ExcelButton.IsEnabled,
              "Finishing loading must hide the loader and restore controls.");
        window.SetBusy(true, "Vytvára sa Excel export…", cancellable: false);
        Check(window.BusyPanel.Visibility == Visibility.Visible && !window.CancelButton.IsEnabled,
              "Export must show loading without offering unsupported cancellation.");
        window.SetBusy(false);
        static string Total(DataGridColumn column) => ((TextBlock)((StackPanel)column.Header).Children[1]).Text;
        Check(Total(window.ItemsRevenueColumn) == ReportTotals.Format(report.Items, i => i.Currency, i => i.Revenue),
            "Item header should show the total of all loaded items.");
        Check(Total(window.SummaryCashColumn) == ReportTotals.Format(report.Receipts, r => r.Currency, r => r.Cash),
            "Summary header should show all receipt payments.");
        window.PaymentFilter.SelectedIndex = 2;
        Check(Total(window.ItemsRevenueColumn) == ReportTotals.Format(report.GetItems(PaymentGroup.Card), i => i.Currency, i => i.Revenue),
            "Changing the payment filter must refresh the item header.");
        Check(Total(window.ReceiptCashColumn) == ReportTotals.Format(report.Receipts, r => r.Currency, r => r.Cash),
            "Filtering items must not change receipt totals.");
        window.FromDate.SelectedDate = window.FromDate.SelectedDate!.Value.AddDays(-1);
        Check(Total(window.ItemsRevenueColumn) == "—" && Total(window.SummaryCashColumn) == "—",
            "Changing the date must clear stale totals.");
        window.Close();
    }
    catch (Exception ex) { uiFailure = ex; }
});
uiThread.SetApartmentState(ApartmentState.STA);
uiThread.Start();
uiThread.Join();
if (uiFailure is not null) throw new Exception("UI totals test failed.", uiFailure);

var xlsx = Path.Combine(Path.GetTempPath(), $"posfilter-test-{Guid.NewGuid():N}.xlsx");
var pdf = Path.Combine(Path.GetTempPath(), $"posfilter-test-{Guid.NewGuid():N}.pdf");
var longPdf = Path.Combine(Path.GetTempPath(), $"posfilter-long-test-{Guid.NewGuid():N}.pdf");
try
{
    ReportExport.Excel(report, xlsx);
    using (var workbook = new XLWorkbook(xlsx))
    {
        Check(workbook.Worksheet("Položky").Cell(2, 5).GetString() == "Žltý produkt", "Excel item text lost.");
        Check(workbook.Worksheet("Súhrn").Cell(2, 4).GetDouble() == 8, "Excel totals incorrect.");
        Check(workbook.Worksheet("Doklady").Cell(2, 5).GetString() == "Zmiešaná", "Excel payment classification incorrect.");
        Check(workbook.Worksheet("Položky - hotovosť").LastRowUsed()!.RowNumber() == 2, "Cash worksheet should contain cash-only items.");
        Check(workbook.Worksheet("Položky - karta").Cell(2, 5).GetString() == "Vrátenie", "Card worksheet should contain card returns.");
        Check(workbook.Worksheet("Položky - zmiešané").LastRowUsed()!.RowNumber() == 3, "Mixed worksheet must keep mixed receipts separate.");
        Check(workbook.Worksheet("Položky - iné").LastRowUsed()!.RowNumber() == 4, "Other worksheet must contain unknown and missing payments.");
    }
    ReportExport.Pdf(report, pdf);
    Check(File.ReadAllBytes(pdf).AsSpan(0, 5).SequenceEqual("%PDF-"u8), "PDF output invalid.");

    var name = "ZACIATOK-UNIKAT " + string.Join(" ", Enumerable.Range(1, 200).Select(i => $"ŽltýProdukt{i:D3}")) + " KONIEC-UNIKAT";
    var sampleReceipts = Enumerable.Range(1, 65)
        .Select(i => Make(i, 1, 15, new() { ["CASH"] = 15 }, item)).ToList();
    sampleReceipts.Add(Make(66, 1, 15, new() { ["CASH"] = 8, ["CARD"] = 7 },
        new ReceiptItem { Name = name, Amount = 1, UnitRevenue = 15, TaxBase = 12.2m, Revenue = 15 }));
    var dollarReceipt = Make(67, 1, 15, new() { ["CARD"] = 15 },
        new ReceiptItem { Name = "DLHYRETAZECSTART" + new string('X', 500) + "DLHYRETAZECKONIEC",
            Amount = 1, UnitRevenue = 15, TaxBase = 12.2m, Revenue = 15 });
    dollarReceipt.CurrencyCode = "USD";
    sampleReceipts.Add(dollarReceipt);
    var sample = Report.Create("Testovacia spoločnosť", new DateTime(2026, 3, 1), new DateTime(2026, 3, 31),
        [new SalesPoint(1, "Bratislava")], sampleReceipts);
    ReportExport.Pdf(sample, longPdf);
    using (var generated = PdfReader.Open(longPdf, PdfDocumentOpenMode.Import))
        Check(generated.PageCount >= 5, "Long tables and oversized rows must span multiple pages.");
    var previewPath = Environment.GetEnvironmentVariable("POSFILTER_PDF_PREVIEW");
    if (!string.IsNullOrWhiteSpace(previewPath)) File.Copy(longPdf, previewPath, true);
    ReportExport.Pdf(new Report("Test", DateTime.Today, DateTime.Today, [], [], []), pdf);
    using (var empty = PdfReader.Open(pdf, PdfDocumentOpenMode.Import))
        Check(empty.PageCount > 0, "Empty reports must still export a readable PDF.");
}
finally
{
    File.Delete(xlsx);
    File.Delete(pdf);
    File.Delete(longPdf);
}

var handler = new FakeHandler();
using (var api = new EmSystemClient("test-token", handler))
{
    var receipts = await api.GetReceiptsAsync(42, new DateTime(2026, 3, 29), new DateTime(2026, 3, 29),
        new Progress<int>(), CancellationToken.None);
    Check(receipts.Count == 2, "All pages and end-exclusive filtering must be applied.");
    Check(handler.Queries.Count == 3 && handler.Queries[1].Contains("fetch.offset=2") && handler.Queries[2].Contains("fetch.offset=3"), "Pagination offsets incorrect.");
    var query = System.Web.HttpUtility.ParseQueryString(handler.Queries[0]);
    var start = long.Parse(query["issuedAtFrom"]!);
    var end = long.Parse(query["issuedAtTo"]!);
    Check(end - start == 23 * 3600, "Daylight-saving day must be 23 hours long.");
    Check(handler.Authorized, "API token must use Bearer authentication.");
}
Console.WriteLine("All POS Filter tests passed.");

sealed class FakeHandler : HttpMessageHandler
{
    public List<string> Queries { get; } = [];
    public bool Authorized { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Authorized = request.Headers.Authorization?.Scheme == "Bearer" && request.Headers.Authorization.Parameter == "test-token";
        var query = request.RequestUri!.Query;
        Queries.Add(query);
        var values = System.Web.HttpUtility.ParseQueryString(query);
        long start = long.Parse(values["issuedAtFrom"]!);
        long end = long.Parse(values["issuedAtTo"]!);
        string ReceiptJson(int id, long timestamp) =>
            System.Text.Json.JsonSerializer.Serialize(new { id, posId = 1, issuedAt = timestamp, documentValue = 5, currencyCode = "EUR", documentType = "PD", items = Array.Empty<object>(), payments = new Dictionary<string, decimal>() });
        string json = Queries.Count switch
        {
            1 => $"[{ReceiptJson(1, start)},{ReceiptJson(2, end - 1)}]",
            2 => $"[{ReceiptJson(3, end)}]",
            _ => "[]"
        };
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }
}
