using System.Net;
using System.Net.Http;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ClosedXML.Excel;
using PdfSharp.Pdf.IO;
using PosFilter;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static async Task ExpectInvalidAsync(Func<Task> action, string message)
{
    try { await action(); }
    catch (InvalidDataException) { return; }
    throw new Exception(message);
}

static byte[] CreateUpdateZip(bool invalidEntry = false)
{
    using var memory = new MemoryStream();
    using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
    {
        foreach (var name in UpdateClient.PackageFiles)
        {
            var entry = zip.CreateEntry(invalidEntry && name.EndsWith(".exe") ? $"../{name}" : name);
            using var writer = new StreamWriter(entry.Open());
            writer.Write($"new:{name}");
        }
    }
    return memory.ToArray();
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

var groupedItem = report.Items[0] with
{
    PosName = "Predajňa", Name = "Produkt", Plu = 123, Group = PaymentGroup.Cash,
    Amount = 1, UnitRevenue = 10, TaxBase = 8.403m, Revenue = 10.005m, Currency = "EUR"
};
var groupedReport = report with
{
    Items =
    [
        groupedItem,
        groupedItem with { ReceiptNumber = "iný doklad", Date = groupedItem.Date.AddDays(1), Group = PaymentGroup.Card },
        groupedItem with { Amount = -1, TaxBase = -8.403m, Revenue = -10.005m },
        groupedItem with { UnitRevenue = 11 },
        groupedItem with { Plu = 456 },
        groupedItem with { PosName = "Iná predajňa" },
        groupedItem with { PosId = groupedItem.PosId + 1 },
        groupedItem with { Currency = "USD" },
        groupedItem with { Name = "Iný produkt" }
    ]
};
var grouped = groupedReport.GetGroupedItems(null).ToList();
Check(grouped.Count == 7, "Only matching name, PLU, price, sales point and currency may be grouped.");
var combined = grouped.First(i => i.PosName == "Predajňa" && i.Name == "Produkt" &&
    i.Plu == 123 && i.UnitRevenue == 10 && i.Currency == "EUR");
Check(combined.Amount == 1 && combined.TaxBase == 8.40m && combined.Revenue == 10.00m,
    "Grouping must combine different documents and payments, retain returns and sum displayed rounded values.");
var cashCombined = groupedReport.GetGroupedItems(PaymentGroup.Cash)
    .First(i => i.PosName == "Predajňa" && i.Name == "Produkt" && i.Plu == 123 && i.UnitRevenue == 10 && i.Currency == "EUR");
Check(cashCombined.Amount == 0 && cashCombined.Revenue == 0,
    "Payment filtering must be applied before grouping.");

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
        window.ShowAvailableUpdate(new AvailableUpdate(new Version(1, 5, 0), new Uri("https://example.com/"), 1, new string('0', 64)));
        Check(window.UpdateNotice.Visibility == Visibility.Visible && window.UpdateNowButton.IsEnabled,
            "An available update must remain visible and actionable.");
        Check(window.ItemsGrid.Items.Count == report.GetGroupedItems(null).Count(),
            "The item view must display grouped rows.");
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
        Check(window.ItemsGrid.Items.Count == report.GetGroupedItems(PaymentGroup.Card).Count(),
            "The item view must group the selected payment type.");
        Check(Total(window.ItemsRevenueColumn) == ReportTotals.Format(report.GetItems(PaymentGroup.Card), i => i.Currency, i => i.Revenue),
            "Changing the payment filter must refresh the item header.");
        Check(Total(window.ReceiptCashColumn) == ReportTotals.Format(report.Receipts, r => r.Currency, r => r.Cash),
            "Filtering items must not change receipt totals.");
        window.FromDate.SelectedDate = window.FromDate.SelectedDate!.Value.AddDays(-1);
        Check(window.UpdateNotice.Visibility == Visibility.Visible,
            "Changing filters must not hide an available update.");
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
        Check(workbook.Worksheet("Položky").Cell(2, 2).GetString() == "Žltý produkt", "Excel item text lost.");
        Check(workbook.Worksheet("Súhrn").Cell(2, 4).GetDouble() == 8, "Excel totals incorrect.");
        Check(workbook.Worksheet("Doklady").Cell(2, 5).GetString() == "Zmiešaná", "Excel payment classification incorrect.");
        Check(workbook.Worksheet("Položky - hotovosť").LastRowUsed()!.RowNumber() == 2, "Cash worksheet should contain cash-only items.");
        Check(workbook.Worksheet("Položky - karta").Cell(2, 2).GetString() == "Vrátenie", "Card worksheet should contain card returns.");
        Check(workbook.Worksheet("Položky - zmiešané").LastRowUsed()!.RowNumber() == 3, "Mixed worksheet must keep mixed receipts separate.");
        Check(workbook.Worksheet("Položky - iné").LastRowUsed()!.RowNumber() == 2, "Other worksheet should group unknown and missing payments.");
    }
    ReportExport.Excel(groupedReport, xlsx);
    using (var workbook = new XLWorkbook(xlsx))
    {
        var all = workbook.Worksheet("Položky");
        Check(all.LastRowUsed()!.RowNumber() == 8 && all.Cell(2, 4).GetDouble() == 1 &&
              all.Cell(2, 6).GetDouble() == 8.4 && all.Cell(2, 7).GetDouble() == 10,
              "Excel must export grouped quantities and rounded amounts across payment types.");
        Check(workbook.Worksheet("Položky - hotovosť").Cell(2, 4).GetDouble() == 0,
              "Excel payment-specific sheets must group after filtering.");
    }
    ReportExport.Pdf(report, pdf);
    Check(File.ReadAllBytes(pdf).AsSpan(0, 5).SequenceEqual("%PDF-"u8), "PDF output invalid.");

    var pdfReport = groupedReport with { Items = [groupedItem], Receipts = [], Summaries = [] };
    ReportExport.Pdf(pdfReport, pdf);
    ReportExport.Pdf(pdfReport with { Items = Enumerable.Repeat(groupedItem, 200).ToList() }, longPdf);
    using (var single = PdfReader.Open(pdf, PdfDocumentOpenMode.Import))
    using (var repeated = PdfReader.Open(longPdf, PdfDocumentOpenMode.Import))
        Check(single.PageCount == repeated.PageCount, "PDF must consolidate repeated items instead of adding individual rows.");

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
    var receipts = await api.GetReceiptsAsync(42, null, new DateTime(2026, 3, 29), new DateTime(2026, 3, 29),
        new Progress<int>(), CancellationToken.None);
    Check(receipts.Count == 2, "All pages and end-exclusive filtering must be applied.");
    Check(handler.Queries.Count == 3 && handler.Queries[1].Contains("fetch.offset=2") && handler.Queries[2].Contains("fetch.offset=3"), "Pagination offsets incorrect.");
    var query = System.Web.HttpUtility.ParseQueryString(handler.Queries[0]);
    Check(query["posId"] is null, "A company-wide request must not filter by a sales point.");
    var start = long.Parse(query["issuedAtFrom"]!);
    var end = long.Parse(query["issuedAtTo"]!);
    Check(end - start == 23 * 3600, "Daylight-saving day must be 23 hours long.");
    Check(handler.Authorized, "API token must use Bearer authentication.");
}
var filteredHandler = new FakeHandler();
using (var api = new EmSystemClient("test-token", filteredHandler))
{
    var receipts = await api.GetReceiptsAsync(42, 1, new DateTime(2026, 3, 29), new DateTime(2026, 3, 29),
        new Progress<int>(), CancellationToken.None);
    Check(receipts.Count == 2 && filteredHandler.Queries.Count == 3, "Filtering must preserve receipt pagination.");
    Check(filteredHandler.Queries.All(q => System.Web.HttpUtility.ParseQueryString(q)["posId"] == "1"),
        "Every page must request only the selected sales point.");
}

var updateZip = CreateUpdateZip();
var updateDigest = Convert.ToHexString(SHA256.HashData(updateZip));
string ReleaseJson(string url, string digest) => JsonSerializer.Serialize(new
{
    tag_name = "v1.5.0",
    assets = new[] { new { name = "PokladnicnyPrehlad-1.5.0-win-x64.zip", state = "uploaded",
        browser_download_url = url, size = updateZip.Length, digest = $"sha256:{digest}" } }
});
const string updateUrl = "https://github.com/maykSVK/PokladnicnyDoklad/releases/download/v1.5.0/PokladnicnyPrehlad-1.5.0-win-x64.zip";
UpdateTestHandler Handler(string release, byte[] payload) => new(request =>
    request.RequestUri!.Host == "api.github.com"
        ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(release, Encoding.UTF8, "application/json") }
        : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) });

var updateTestRoot = Path.Combine(Path.GetTempPath(), $"posfilter-update-test-{Guid.NewGuid():N}");
Directory.CreateDirectory(updateTestRoot);
string? preparedDirectory = null;
try
{
    var install = Path.Combine(updateTestRoot, "install");
    Directory.CreateDirectory(install);
    foreach (var name in UpdateClient.PackageFiles) File.WriteAllText(Path.Combine(install, name), $"old:{name}");
    File.WriteAllText(Path.Combine(install, "personal.txt"), "keep");
    using (var updates = new UpdateClient(Handler(ReleaseJson(updateUrl, updateDigest), updateZip)))
    {
        Check(await updates.CheckAsync(new Version(1, 5, 0, 0), CancellationToken.None) is null,
            "The same version must not be offered as an update.");
        var update = await updates.CheckAsync(new Version(1, 4, 0, 0), CancellationToken.None);
        Check(update is not null && update.Version == new Version(1, 5, 0), "A newer release must be detected.");
        preparedDirectory = await updates.DownloadAndPrepareAsync(update!, install, CancellationToken.None);
        UpdateInstaller.ReplaceFiles(preparedDirectory, install);
        foreach (var name in UpdateClient.PackageFiles)
        {
            Check(File.ReadAllText(Path.Combine(install, name)) == $"new:{name}", "The new application file must be installed.");
            Check(File.ReadAllText(Path.Combine(preparedDirectory, "backup", name)) == $"old:{name}", "Original files must be backed up.");
        }
        Check(File.ReadAllText(Path.Combine(install, "personal.txt")) == "keep", "Updates must not modify unrelated files.");

        var rollbackStage = Path.Combine(updateTestRoot, "rollback-stage");
        var rollbackPayload = Path.Combine(rollbackStage, "payload");
        var rollbackInstall = Path.Combine(updateTestRoot, "rollback-install");
        Directory.CreateDirectory(rollbackPayload);
        Directory.CreateDirectory(rollbackInstall);
        foreach (var name in UpdateClient.PackageFiles)
        {
            File.Copy(Path.Combine(preparedDirectory, "payload", name), Path.Combine(rollbackPayload, name));
            File.WriteAllText(Path.Combine(rollbackInstall, name), $"old:{name}");
        }
        using (var locked = new FileStream(Path.Combine(rollbackInstall, UpdateClient.PackageFiles[1]),
                   FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var failed = false;
            try { UpdateInstaller.ReplaceFiles(rollbackStage, rollbackInstall); }
            catch (Exception ex) when (ex is IOException or AggregateException) { failed = true; }
            Check(failed, "An update must report a locked application file.");
            Check(File.ReadAllText(Path.Combine(rollbackInstall, UpdateClient.PackageFiles[0])) ==
                  $"old:{UpdateClient.PackageFiles[0]}", "A failed update must restore already replaced files.");
        }
    }
    using (var updates = new UpdateClient(Handler(ReleaseJson("https://example.com/update.zip", updateDigest), updateZip)))
        await ExpectInvalidAsync(() => updates.CheckAsync(new Version(1, 4, 0), CancellationToken.None), "Untrusted update URLs must be rejected.");
    using (var updates = new UpdateClient(Handler(ReleaseJson(updateUrl, new string('0', 64)), updateZip)))
    {
        var update = await updates.CheckAsync(new Version(1, 4, 0), CancellationToken.None);
        await ExpectInvalidAsync(() => updates.DownloadAndPrepareAsync(update!, install, CancellationToken.None),
            "An update with a mismatched digest must not be installed.");
    }
    var maliciousZip = CreateUpdateZip(invalidEntry: true);
    var maliciousPath = Path.Combine(updateTestRoot, "malicious.zip");
    File.WriteAllBytes(maliciousPath, maliciousZip);
    var extraction = Path.Combine(updateTestRoot, "extract");
    Directory.CreateDirectory(extraction);
    await ExpectInvalidAsync(() => UpdateClient.ExtractAsync(maliciousPath, extraction, CancellationToken.None),
        "Archive paths outside the expected package must be rejected.");
    Check(!File.Exists(Path.Combine(updateTestRoot, "PokladnicnyPrehlad.exe")), "Extraction must not escape its destination.");
}
finally
{
    if (preparedDirectory is not null) Directory.Delete(preparedDirectory, recursive: true);
    Directory.Delete(updateTestRoot, recursive: true);
}
Console.WriteLine("All POS Filter tests passed.");

sealed class UpdateTestHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(respond(request));
}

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
