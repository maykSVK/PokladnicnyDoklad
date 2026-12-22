using System.Globalization;
using System.IO;
using System.Text;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace PosFilter;

internal sealed record PdfColumn(string Label, double Weight, bool AlignRight = false);
internal sealed record PdfRow(string[] Cells, bool IsTotal = false);

internal sealed class PdfTableWriter : IDisposable
{
    private const double Margin = 34;
    private const double LineHeight = 10.5;
    private const double CellPadding = 5;
    private readonly PdfDocument document;
    private readonly DateTime from;
    private readonly DateTime to;
    private readonly XFont titleFont = new("Arial", 16, XFontStyleEx.Bold);
    private readonly XFont sectionFont = new("Arial", 11, XFontStyleEx.Bold);
    private readonly XFont bodyFont = new("Arial", 8);
    private readonly XFont smallFont = new("Arial", 7.3);
    private readonly XFont boldFont = new("Arial", 7.3, XFontStyleEx.Bold);
    private readonly XBrush navy = Brush("#16354B");
    private readonly XBrush teal = Brush("#087F8C");
    private readonly XBrush text = Brush("#243D4D");
    private readonly XBrush muted = Brush("#627B89");
    private readonly XBrush headerBackground = Brush("#EAF3F6");
    private readonly XBrush alternateBackground = Brush("#F7FAFB");
    private readonly XBrush totalBackground = Brush("#DDF0EF");
    private readonly XPen separator = new(XColor.FromArgb(224, 234, 239), 0.5);
    private readonly Stream logoStream;
    private readonly XImage logo;
    private XGraphics? graphics;
    private double width;
    private double height;
    private double y;

    public PdfTableWriter(PdfDocument document, DateTime from, DateTime to)
    {
        this.document = document;
        this.from = from;
        this.to = to;
        logoStream = typeof(PdfTableWriter).Assembly.GetManifestResourceStream("PokladnicnyPrehlad.Logo")
            ?? throw new InvalidDataException("V aplikácii chýba logo pre PDF.");
        logo = XImage.FromStream(logoStream);
        NewPage();
    }

    private static XBrush Brush(string color) => new XSolidBrush(XColor.FromArgb(
        Convert.ToInt32(color.Substring(1, 2), 16),
        Convert.ToInt32(color.Substring(3, 2), 16),
        Convert.ToInt32(color.Substring(5, 2), 16)));

    private void NewPage()
    {
        graphics?.Dispose();
        var page = document.AddPage();
        page.Size = PageSize.A4;
        page.Orientation = PageOrientation.Landscape;
        width = page.Width.Point;
        height = page.Height.Point;
        graphics = XGraphics.FromPdfPage(page);
        graphics.DrawRectangle(navy, 0, 0, width, 54);
        graphics.DrawImage(logo, Margin, 11, 32, 32);
        graphics.DrawString("Pokladničný prehľad", titleFont, XBrushes.White, new XPoint(Margin + 44, 31));
        var period = $"{from:dd.MM.yyyy} – {to:dd.MM.yyyy}";
        graphics.DrawString(period, bodyFont, XBrushes.White,
            new XPoint(width - Margin - graphics.MeasureString(period, bodyFont).Width, 31));
        graphics.DrawLine(separator, Margin, height - 31, width - Margin, height - 31);
        graphics.DrawString("Prehľad fiškálnych dokladov", smallFont, muted, new XPoint(Margin, height - 17));
        var pageNumber = $"Strana {document.PageCount}";
        graphics.DrawString(pageNumber, smallFont, muted,
            new XPoint(width - Margin - graphics.MeasureString(pageNumber, smallFont).Width, height - 17));
        y = 70;
    }

    public void Paragraph(string value)
    {
        foreach (var line in Wrap(value, bodyFont, width - 2 * Margin))
        {
            if (y + 13 > height - 43) NewPage();
            graphics!.DrawString(line, bodyFont, text, new XPoint(Margin, y + bodyFont.Size));
            y += 12;
        }
        y += 4;
    }

    public void Table(string title, IReadOnlyList<PdfColumn> columns, IEnumerable<PdfRow> rows)
    {
        var scale = (width - 2 * Margin) / columns.Sum(column => column.Weight);
        var widths = columns.Select(column => column.Weight * scale).ToArray();
        StartTable(title, columns, widths);
        var rowIndex = 0;
        foreach (var row in rows)
        {
            if (row.Cells.Length != columns.Count)
                throw new InvalidDataException("Počet buniek tabuľky PDF nezodpovedá počtu stĺpcov.");
            var font = row.IsTotal ? boldFont : smallFont;
            var lines = row.Cells.Select((cell, index) => Wrap(cell, font, widths[index] - 2 * CellPadding)).ToArray();
            var lineCount = lines.Max(cell => cell.Count);
            var startLine = 0;
            while (startLine < lineCount)
            {
                var capacity = (int)Math.Floor((height - 43 - y - 2 * CellPadding) / LineHeight);
                if (capacity < 1)
                {
                    NewPage();
                    StartTable($"{title} (pokračovanie)", columns, widths);
                    continue;
                }
                var take = Math.Min(capacity, lineCount - startLine);
                var rowHeight = take * LineHeight + 2 * CellPadding;
                var background = row.IsTotal ? totalBackground : rowIndex % 2 == 0 ? XBrushes.White : alternateBackground;
                graphics!.DrawRectangle(background, Margin, y, width - 2 * Margin, rowHeight);
                var x = Margin;
                for (int i = 0; i < columns.Count; i++)
                {
                    for (int line = startLine; line < Math.Min(lines[i].Count, startLine + take); line++)
                    {
                        var value = lines[i][line];
                        var left = columns[i].AlignRight
                            ? x + widths[i] - CellPadding - graphics.MeasureString(value, font).Width
                            : x + CellPadding;
                        graphics.DrawString(value, font, text,
                            new XPoint(left, y + CellPadding + font.Size + (line - startLine) * LineHeight));
                    }
                    x += widths[i];
                }
                graphics.DrawLine(separator, Margin, y + rowHeight, width - Margin, y + rowHeight);
                y += rowHeight;
                startLine += take;
                if (startLine < lineCount)
                {
                    NewPage();
                    StartTable($"{title} (pokračovanie)", columns, widths);
                }
            }
            rowIndex++;
        }
        if (rowIndex == 0)
        {
            if (y + 22 > height - 43) { NewPage(); StartTable($"{title} (pokračovanie)", columns, widths); }
            graphics!.DrawString("Žiadne záznamy.", smallFont, muted, new XPoint(Margin + CellPadding, y + 13));
            y += 22;
        }
        y += 14;
    }

    private void StartTable(string title, IReadOnlyList<PdfColumn> columns, IReadOnlyList<double> widths)
    {
        var headerLines = columns.Select((column, i) => Wrap(column.Label, boldFont, widths[i] - 2 * CellPadding)).ToArray();
        var headerHeight = headerLines.Max(lines => lines.Count) * LineHeight + 2 * CellPadding;
        if (y + 22 + headerHeight + LineHeight + 2 * CellPadding > height - 43) NewPage();
        graphics!.DrawRectangle(teal, Margin, y + 1, 3, 12);
        graphics.DrawString(title, sectionFont, navy, new XPoint(Margin + 10, y + 11));
        y += 21;
        graphics.DrawRectangle(headerBackground, Margin, y, width - 2 * Margin, headerHeight);
        var x = Margin;
        for (int i = 0; i < columns.Count; i++)
        {
            for (int line = 0; line < headerLines[i].Count; line++)
            {
                var value = headerLines[i][line];
                var left = columns[i].AlignRight
                    ? x + widths[i] - CellPadding - graphics.MeasureString(value, boldFont).Width
                    : x + CellPadding;
                graphics.DrawString(value, boldFont, navy, new XPoint(left, y + CellPadding + boldFont.Size + line * LineHeight));
            }
            x += widths[i];
        }
        y += headerHeight;
        graphics.DrawLine(separator, Margin, y, width - Margin, y);
    }

    private List<string> Wrap(string value, XFont font, double availableWidth)
    {
        var lines = new List<string>();
        foreach (var paragraph in value.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\t', ' ').Split('\n'))
        {
            var current = new StringBuilder();
            var elements = StringInfo.GetTextElementEnumerator(paragraph);
            while (elements.MoveNext())
            {
                var element = elements.GetTextElement();
                if (current.Length > 0 && graphics!.MeasureString(current.ToString() + element, font).Width > availableWidth)
                {
                    var currentText = current.ToString();
                    var split = currentText.LastIndexOf(' ');
                    if (split > 0)
                    {
                        lines.Add(currentText[..split].TrimEnd());
                        current.Clear();
                        current.Append(currentText[(split + 1)..].TrimStart());
                    }
                    else
                    {
                        lines.Add(currentText);
                        current.Clear();
                    }
                    if (current.Length > 0 && graphics.MeasureString(current.ToString() + element, font).Width > availableWidth)
                    {
                        lines.Add(current.ToString());
                        current.Clear();
                    }
                }
                if (current.Length > 0 || !string.IsNullOrWhiteSpace(element)) current.Append(element);
            }
            lines.Add(current.ToString().TrimEnd());
        }
        return lines;
    }

    public void Finish() { graphics?.Dispose(); graphics = null; }
    public void Dispose()
    {
        Finish();
        logo.Dispose();
        logoStream.Dispose();
    }
}
