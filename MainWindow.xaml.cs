using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace PosFilter;

public partial class MainWindow : Window
{
    private readonly TokenStore tokenStore = new();
    private CancellationTokenSource? loading;
    private string? token;
    private Report? report;

    public MainWindow() : this(() => new TokenStore().Read()) { }

    internal MainWindow(Func<string?> readToken)
    {
        InitializeComponent();
        UpdateTotals();
        FromDate.SelectedDate = DateTime.Today;
        ToDate.SelectedDate = DateTime.Today;
        try { token = readToken(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or FormatException)
        {
            MessageBox.Show($"Uložený token sa nepodarilo načítať: {ex.Message}\nZadajte ho znova v nastaveniach.", "Pokladničný prehľad", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Window
        {
            Title = "Nastavenia tokenu", Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize
        };
        var panel = new StackPanel { Margin = new Thickness(22), Width = 430 };
        panel.Children.Add(new TextBlock { Text = "Prístupový token EMSystem", FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = "Token sa uloží zašifrovaný pre aktuálne konto Windows na tomto počítači. Pri prenose aplikácie ho zadajte znova.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8)
        });
        var password = new PasswordBox { MinHeight = 28 };
        panel.Children.Add(password);
        panel.Children.Add(new TextBlock { Text = token is null ? "Token nie je uložený." : "Token je uložený. Novou hodnotou ho nahradíte.", Margin = new Thickness(0, 8, 0, 8) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = "Uložiť", Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 0) };
        var delete = new Button { Content = "Odstrániť token", Padding = new Thickness(14, 8, 14, 8) };
        buttons.Children.Add(save);
        buttons.Children.Add(delete);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        save.Click += (_, _) =>
        {
            var value = password.Password.Trim();
            if (string.IsNullOrWhiteSpace(value)) { MessageBox.Show(dialog, "Zadajte token.", "Nastavenia"); return; }
            if (value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) value = value[7..].Trim();
            if (value.Length == 0) { MessageBox.Show(dialog, "Zadajte token.", "Nastavenia"); return; }
            try { tokenStore.Save(value); token = value; ResetConnection(); dialog.Close(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
            { MessageBox.Show(dialog, $"Token sa nepodarilo uložiť: {ex.Message}", "Chyba", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        delete.Click += (_, _) =>
        {
            try { tokenStore.Delete(); token = null; ResetConnection(); dialog.Close(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { MessageBox.Show(dialog, $"Token sa nepodarilo odstrániť: {ex.Message}", "Chyba", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        dialog.ShowDialog();
    }

    private void ResetConnection()
    {
        CompanyBox.ItemsSource = null;
        PosList.ItemsSource = null;
        ClearReport();
        StatusText.Text = "Načítajte spoločnosti pomocou aktuálneho tokenu.";
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(token)) { MessageBox.Show("Najprv zadajte token v nastaveniach."); return; }
        ResetConnection();
        SetBusy(true, "Načítavajú sa spoločnosti…");
        try
        {
            using var api = new EmSystemClient(token);
            var companies = await api.GetCompaniesAsync(loading!.Token);
            CompanyBox.ItemsSource = companies;
            StatusText.Text = companies.Count == 0 ? "Token nemá dostupnú žiadnu spoločnosť." : "Vyberte spoločnosť a predajné miesta.";
        }
        catch (OperationCanceledException) when (loading?.IsCancellationRequested == true) { StatusText.Text = "Načítanie bolo zrušené."; }
        catch (OperationCanceledException) { ShowError(new TimeoutException("EMSystem neodpovedal v časovom limite.")); }
        catch (Exception ex) { ShowError(ex); }
        finally { SetBusy(false); }
    }

    private async void Company_Changed(object sender, SelectionChangedEventArgs e)
    {
        PosList.ItemsSource = null;
        ClearReport();
        if (CompanyBox.SelectedItem is not Company company || string.IsNullOrEmpty(token)) return;
        SetBusy(true, "Načítavajú sa predajné miesta…");
        try
        {
            using var api = new EmSystemClient(token);
            var points = await api.GetPointsAsync(company.Id, loading!.Token);
            if (ReferenceEquals(CompanyBox.SelectedItem, company)) PosList.ItemsSource = points;
            StatusText.Text = points.Count == 0 ? "Spoločnosť nemá dostupné predajné miesta." : "Vyberte predajné miesta a obdobie.";
        }
        catch (OperationCanceledException) when (loading?.IsCancellationRequested == true) { StatusText.Text = "Načítanie bolo zrušené."; }
        catch (OperationCanceledException) { ShowError(new TimeoutException("EMSystem neodpovedal v časovom limite.")); }
        catch (Exception ex) { ShowError(ex); }
        finally { SetBusy(false); }
    }

    private async void Show_Click(object sender, RoutedEventArgs e)
    {
        if (CompanyBox.SelectedItem is not Company company || string.IsNullOrEmpty(token)) { MessageBox.Show("Načítajte a vyberte spoločnosť."); return; }
        var selected = PosList.SelectedItems.Cast<SalesPoint>().ToList();
        if (selected.Count == 0) { MessageBox.Show("Vyberte aspoň jedno predajné miesto."); return; }
        if (FromDate.SelectedDate is not DateTime from || ToDate.SelectedDate is not DateTime to || from.Date > to.Date || to.Date == DateTime.MaxValue.Date)
        { MessageBox.Show("Zadajte platný rozsah dátumov."); return; }
        ClearReport();
        SetBusy(true, "Načítavajú sa doklady…");
        try
        {
            using var api = new EmSystemClient(token);
            var operation = loading!;
            var receiptsLoaded = false;
            var progress = new Progress<int>(n =>
            {
                if (!receiptsLoaded && ReferenceEquals(loading, operation) && !operation.IsCancellationRequested)
                    SetLoadingMessage($"Načítavajú sa doklady spoločnosti: {n}…");
            });
            var receipts = await api.GetReceiptsAsync(company.Id, from, to, progress, operation.Token);
            receiptsLoaded = true;
            SetLoadingMessage("Pripravuje sa prehľad položiek a úhrad…");
            var result = await Task.Run(() => Report.Create(company.Name, from, to, selected, receipts, operation.Token), operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            DisplayReport(result);
        }
        catch (OperationCanceledException) when (loading?.IsCancellationRequested == true) { StatusText.Text = "Načítanie bolo zrušené."; }
        catch (OperationCanceledException) { ShowError(new TimeoutException("EMSystem neodpovedal v časovom limite.")); }
        catch (Exception ex) { ShowError(ex); }
        finally { SetBusy(false); }
    }

    internal void DisplayReport(Report loaded)
    {
        report = loaded;
        UpdateItemsView();
        ReceiptsGrid.ItemsSource = report.Receipts;
        SummaryGrid.ItemsSource = report.Summaries;
        UpdateTotals();
        ExcelButton.IsEnabled = PdfButton.IsEnabled = true;
        var unknown = report.Receipts.Count(r => r.PaymentType == "Neuvedená");
        StatusText.Text = $"Načítaných {report.Receipts.Count} dokladov a {report.Items.Count} položiek. Úhrady sa počítajú raz za doklad."
            + (unknown > 0 ? $" Pozor: {unknown} dokladov nemá uvedenú úhradu." : "");
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (loading is null) return;
        loading.Cancel();
        CancelButton.IsEnabled = false;
        SetLoadingMessage("Načítanie sa ruší…");
    }

    private void PaymentFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (report is not null) UpdateItemsView();
    }

    private void UpdateItemsView()
    {
        if (report is null) return;
        PaymentGroup? group = PaymentFilter.SelectedIndex switch
        {
            1 => PaymentGroup.Cash,
            2 => PaymentGroup.Card,
            3 => PaymentGroup.Mixed,
            4 => PaymentGroup.Other,
            _ => null
        };
        ItemsGrid.ItemsSource = report.GetItems(group).ToList();
        UpdateItemTotals();
    }

    private void UpdateItemTotals()
    {
        var items = ItemsGrid.ItemsSource?.Cast<ItemRow>().ToList() ?? [];
        SetHeader(ItemsTaxBaseColumn, "Bez DPH", ReportTotals.Format(items, i => i.Currency, i => i.TaxBase));
        SetHeader(ItemsRevenueColumn, "S DPH", ReportTotals.Format(items, i => i.Currency, i => i.Revenue));
    }

    private void UpdateTotals()
    {
        UpdateItemTotals();
        var receipts = report?.Receipts ?? [];
        var summaries = report?.Summaries ?? [];
        SetHeader(SummaryCountColumn, "Počet dokladov", report is null ? "—" : receipts.Count.ToString());
        SetHeader(SummaryCashColumn, "Hotovosť", ReportTotals.Format(summaries, s => s.Currency, s => s.Cash));
        SetHeader(SummaryCardColumn, "Karta", ReportTotals.Format(summaries, s => s.Currency, s => s.Card));
        SetHeader(SummaryOtherColumn, "Iné úhrady", ReportTotals.Format(summaries, s => s.Currency, s => s.Other));
        SetHeader(SummaryValueColumn, "Hodnota dokladov", ReportTotals.Format(summaries, s => s.Currency, s => s.DocumentValue));
        SetHeader(SummaryMixedColumn, "Zmiešané doklady", report is null ? "—" : summaries.Sum(s => s.MixedCount).ToString());
        SetHeader(ReceiptCashColumn, "Hotovosť", ReportTotals.Format(receipts, r => r.Currency, r => r.Cash));
        SetHeader(ReceiptCardColumn, "Karta", ReportTotals.Format(receipts, r => r.Currency, r => r.Card));
        SetHeader(ReceiptOtherColumn, "Iné úhrady", ReportTotals.Format(receipts, r => r.Currency, r => r.Other));
        SetHeader(ReceiptValueColumn, "Hodnota", ReportTotals.Format(receipts, r => r.Currency, r => r.DocumentValue));
    }

    private static void SetHeader(DataGridColumn column, string label, string total)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock
        {
            Text = total, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(8, 116, 126)),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0)
        });
        column.Header = panel;
    }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (report is null) return;
        ClearReport();
        StatusText.Text = "Filter sa zmenil. Výsledky načítajte znova.";
    }

    internal void SetBusy(bool busy, string? message = null, bool cancellable = true)
    {
        if (busy) loading = new CancellationTokenSource();
        else { loading?.Dispose(); loading = null; }
        BusyPanel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (busy && message is not null) SetLoadingMessage(message);
        ShowButton.IsEnabled = !busy;
        CompanyBox.IsEnabled = !busy;
        PosList.IsEnabled = !busy;
        FromDate.IsEnabled = ToDate.IsEnabled = !busy;
        PaymentFilter.IsEnabled = !busy;
        CancelButton.IsEnabled = busy && cancellable;
        SettingsButton.IsEnabled = ConnectButton.IsEnabled = !busy;
        ExcelButton.IsEnabled = PdfButton.IsEnabled = !busy && report is not null;
    }

    private void SetLoadingMessage(string message) => BusyMessage.Text = StatusText.Text = message;

    private void ClearReport()
    {
        report = null;
        ItemsGrid.ItemsSource = ReceiptsGrid.ItemsSource = SummaryGrid.ItemsSource = null;
        UpdateTotals();
        ExcelButton.IsEnabled = PdfButton.IsEnabled = false;
    }

    private void ShowError(Exception ex)
    {
        StatusText.Text = "Operácia zlyhala.";
        MessageBox.Show(ex.Message, "Chyba", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private async void Excel_Click(object sender, RoutedEventArgs e) => await ExportAsync(false);
    private async void Pdf_Click(object sender, RoutedEventArgs e) => await ExportAsync(true);

    private async Task ExportAsync(bool pdf)
    {
        if (report is null) return;
        var dialog = new SaveFileDialog { Filter = pdf ? "PDF dokument|*.pdf" : "Excel zošit|*.xlsx", FileName = $"Pokladnicny-prehlad-{report.From:yyyy-MM-dd}-{report.To:yyyy-MM-dd}" };
        if (dialog.ShowDialog(this) != true) return;
        var exportReport = report;
        var path = dialog.FileName;
        SetBusy(true, pdf ? "Vytvára sa PDF export…" : "Vytvára sa Excel export…", cancellable: false);
        try
        {
            await Task.Run(() =>
            {
                if (pdf) ReportExport.Pdf(exportReport, path);
                else ReportExport.Excel(exportReport, path);
            });
            StatusText.Text = $"Export uložený: {path}";
        }
        catch (Exception ex) { ShowError(ex); }
        finally { SetBusy(false); }
    }
}
