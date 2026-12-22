using System.Globalization;
using System.IO;
using ClosedXML.Excel;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace PosFilter;

public static class ReportExport
{
    public static void Excel(Report report, string path)
    {
        using var workbook = new XLWorkbook();
        var summary = workbook.Worksheets.Add("Súhrn");
        Headers(summary, "Predajné miesto", "Mena", "Počet dokladov", "Hotovosť", "Karta", "Iné úhrady", "Hodnota dokladov", "Zmiešané doklady");
        var row = 2;
        foreach (var s in report.Summaries)
        {
            summary.Cell(row, 1).Value = s.PosName; summary.Cell(row, 2).Value = s.Currency;
            summary.Cell(row, 3).Value = s.ReceiptCount; summary.Cell(row, 4).Value = (double)s.Cash;
            summary.Cell(row, 5).Value = (double)s.Card; summary.Cell(row, 6).Value = (double)s.Other;
            summary.Cell(row, 7).Value = (double)s.DocumentValue; summary.Cell(row, 8).Value = s.MixedCount;
            row++;
        }
        var receipts = workbook.Worksheets.Add("Doklady");
        Headers(receipts, "Dátum", "Predajné miesto", "Doklad", "Typ", "Úhrada", "Hotovosť", "Karta", "Iné úhrady", "Hodnota dokladu", "Mena");
        row = 2;
        foreach (var r in report.Receipts)
        {
            receipts.Cell(row, 1).Value = r.Date; receipts.Cell(row, 2).Value = r.PosName;
            receipts.Cell(row, 3).Value = r.ReceiptNumber; receipts.Cell(row, 4).Value = r.DocumentType;
            receipts.Cell(row, 5).Value = r.PaymentType; receipts.Cell(row, 6).Value = (double)r.Cash;
            receipts.Cell(row, 7).Value = (double)r.Card; receipts.Cell(row, 8).Value = r.OtherPayments;
            receipts.Cell(row, 9).Value = (double)r.DocumentValue; receipts.Cell(row, 10).Value = r.Currency;
            row++;
        }
        receipts.Column(1).Style.DateFormat.Format = "dd.mm.yyyy hh:mm:ss";
        AddItemsSheet(workbook, "Položky", report.GetItems(null));
        AddItemsSheet(workbook, "Položky - hotovosť", report.GetItems(PaymentGroup.Cash));
        AddItemsSheet(workbook, "Položky - karta", report.GetItems(PaymentGroup.Card));
        AddItemsSheet(workbook, "Položky - zmiešané", report.GetItems(PaymentGroup.Mixed));
        AddItemsSheet(workbook, "Položky - iné", report.GetItems(PaymentGroup.Other));
        var info = workbook.Worksheets.Add("Informácie");
        info.Cell(1, 1).Value = "Spoločnosť"; info.Cell(1, 2).Value = report.Company;
        info.Cell(2, 1).Value = "Obdobie od"; info.Cell(2, 2).Value = report.From;
        info.Cell(3, 1).Value = "Obdobie do"; info.Cell(3, 2).Value = report.To;
        info.Range("B2:B3").Style.DateFormat.Format = "dd.mm.yyyy";
        info.Cell(4, 1).Value = "Poznámka";
        info.Cell(4, 2).Value = "Iba doklady s položkami. Úhrady sú uvedené raz za doklad; zmiešané úhrady sa nerozpočítavajú na položky.";
        foreach (var sheet in workbook.Worksheets)
        {
            sheet.SheetView.FreezeRows(1);
            sheet.Columns().AdjustToContents(1, 50);
        }
        workbook.SaveAs(path);
    }

    private static void AddItemsSheet(XLWorkbook workbook, string name, IEnumerable<ItemRow> rows)
    {
        var items = workbook.Worksheets.Add(name);
        Headers(items, "Dátum", "Predajné miesto", "Doklad", "Úhrada", "Položka", "PLU", "Množstvo", "Jedn. cena s DPH", "Bez DPH", "S DPH", "Mena");
        int row = 2;
        foreach (var i in rows)
        {
            items.Cell(row, 1).Value = i.Date; items.Cell(row, 2).Value = i.PosName;
            items.Cell(row, 3).Value = i.ReceiptNumber; items.Cell(row, 4).Value = i.PaymentType;
            items.Cell(row, 5).Value = i.Name;
            if (i.Plu is long plu) items.Cell(row, 6).Value = plu.ToString(CultureInfo.InvariantCulture);
            items.Cell(row, 7).Value = (double)i.Amount; items.Cell(row, 8).Value = (double)i.UnitRevenue;
            items.Cell(row, 9).Value = (double)i.TaxBase; items.Cell(row, 10).Value = (double)i.Revenue;
            items.Cell(row, 11).Value = i.Currency;
            row++;
        }
        items.Column(1).Style.DateFormat.Format = "dd.mm.yyyy hh:mm:ss";
    }

    private static void Headers(IXLWorksheet sheet, params string[] labels)
    {
        for (int i = 0; i < labels.Length; i++) sheet.Cell(1, i + 1).Value = labels[i];
        sheet.Range(1, 1, 1, labels.Length).Style.Font.Bold = true;
        sheet.Range(1, 1, 1, labels.Length).SetAutoFilter();
    }

    public static void Pdf(Report report, string path)
    {
        GlobalFontSettings.FontResolver ??= new WindowsFontResolver();
        using var document = new PdfDocument();
        document.Info.Title = "Pokladničný prehľad";
        using var writer = new PdfTableWriter(document, report.From, report.To);
        writer.Paragraph($"Spoločnosť: {report.Company}");
        writer.Paragraph($"Počet dokladov: {report.Receipts.Count}    |    Počet položiek: {report.Items.Count}");
        writer.Paragraph("Iba doklady s položkami. Zmiešané úhrady sa nerozpočítavajú na položky.");

        var summaryColumns = new[]
        {
            new PdfColumn("Predajné miesto", 150), new PdfColumn("Mena", 46),
            new PdfColumn("Doklady", 58, true), new PdfColumn("Hotovosť", 82, true),
            new PdfColumn("Karta", 82, true), new PdfColumn("Iné úhrady", 82, true),
            new PdfColumn("Hodnota dokladov", 100, true), new PdfColumn("Zmiešané", 66, true)
        };
        var summaryRows = report.Summaries.Select(s => new PdfRow([
            s.PosName, s.Currency, s.ReceiptCount.ToString(), Money(s.Cash), Money(s.Card),
            Money(s.Other), Money(s.DocumentValue), s.MixedCount.ToString()
        ])).ToList();
        foreach (var group in report.Summaries.GroupBy(s => s.Currency).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var rows = group.ToList();
            summaryRows.Add(new PdfRow([
                "SPOLU", group.Key, rows.Sum(s => s.ReceiptCount).ToString(),
                Money(ReportTotals.ByCurrency(rows, s => s.Currency, s => s.Cash)[group.Key]),
                Money(ReportTotals.ByCurrency(rows, s => s.Currency, s => s.Card)[group.Key]),
                Money(ReportTotals.ByCurrency(rows, s => s.Currency, s => s.Other)[group.Key]),
                Money(ReportTotals.ByCurrency(rows, s => s.Currency, s => s.DocumentValue)[group.Key]),
                rows.Sum(s => s.MixedCount).ToString()
            ], true));
        }
        writer.Table("Súhrn úhrad", summaryColumns, summaryRows);
        writer.Paragraph("Súčty vychádzajú zo zobrazených zaokrúhlených hodnôt; meny sú uvedené oddelene.");

        var receiptColumns = new[]
        {
            new PdfColumn("Dátum", 87), new PdfColumn("Predajné miesto", 100),
            new PdfColumn("Doklad", 53), new PdfColumn("Typ", 38), new PdfColumn("Úhrada", 68),
            new PdfColumn("Hotovosť", 74, true), new PdfColumn("Karta", 74, true),
            new PdfColumn("Iné úhrady", 106), new PdfColumn("Hodnota", 74, true), new PdfColumn("Mena", 38)
        };
        writer.Table("Doklady a úhrady", receiptColumns, report.Receipts.Select(r => new PdfRow([
            r.Date.ToString("dd.MM.yyyy\nHH:mm:ss"), r.PosName, r.ReceiptNumber, r.DocumentType,
            r.PaymentType, Money(r.Cash), Money(r.Card), r.OtherPayments, Money(r.DocumentValue), r.Currency
        ])));

        var itemColumns = new[]
        {
            new PdfColumn("Dátum", 84), new PdfColumn("Predajné miesto", 92), new PdfColumn("Doklad", 48),
            new PdfColumn("Úhrada", 62), new PdfColumn("Položka", 155), new PdfColumn("PLU", 40),
            new PdfColumn("Množstvo", 55, true), new PdfColumn("Jedn. cena s DPH", 70, true),
            new PdfColumn("Bez DPH", 68, true), new PdfColumn("S DPH", 68, true), new PdfColumn("Mena", 38)
        };
        foreach (var (group, heading) in new[]
        {
            (PaymentGroup.Cash, "Položky – hotovosť"),
            (PaymentGroup.Card, "Položky – karta"),
            (PaymentGroup.Mixed, "Položky – zmiešané úhrady"),
            (PaymentGroup.Other, "Položky – iné alebo neuvedené úhrady")
        })
            writer.Table(heading, itemColumns, report.GetItems(group).Select(i => new PdfRow([
                i.Date.ToString("dd.MM.yyyy\nHH:mm:ss"), i.PosName, i.ReceiptNumber, i.PaymentType,
                i.Name, i.Plu?.ToString(CultureInfo.InvariantCulture) ?? "",
                i.Amount.ToString("G29", CultureInfo.GetCultureInfo("sk-SK")),
                Money(i.UnitRevenue), Money(i.TaxBase), Money(i.Revenue), i.Currency
            ])));
        writer.Finish();
        document.Save(path);
    }

    private static string Money(decimal value) => value.ToString("N2", CultureInfo.GetCultureInfo("sk-SK"));

    private sealed class WindowsFontResolver : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
            new(isBold ? "ArialBold" : "ArialRegular");

        public byte[] GetFont(string faceName)
        {
            var file = faceName == "ArialBold" ? "arialbd.ttf" : "arial.ttf";
            return File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), file));
        }
    }

}
