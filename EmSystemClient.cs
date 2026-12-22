using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PosFilter;

public sealed record Company(long Id, string Name);
public sealed record SalesPoint(long Id, string Name);

public sealed class Receipt
{
    [JsonRequired] public long Id { get; set; }
    [JsonRequired] public long IssuedAt { get; set; }
    [JsonRequired] public long PosId { get; set; }
    [JsonRequired] public decimal DocumentValue { get; set; }
    [JsonRequired] public string CurrencyCode { get; set; } = "";
    [JsonRequired] public string DocumentType { get; set; } = "";
    public long? ReceiptNumber { get; set; }
    [JsonRequired] public List<ReceiptItem>? Items { get; set; }
    [JsonRequired] public Dictionary<string, decimal>? Payments { get; set; }
}

public sealed class ReceiptItem
{
    [JsonRequired] public string Name { get; set; } = "";
    public long? Plu { get; set; }
    [JsonRequired] public decimal Amount { get; set; }
    [JsonRequired] public decimal UnitRevenue { get; set; }
    [JsonRequired] public decimal TaxBase { get; set; }
    [JsonRequired] public decimal Revenue { get; set; }
}

public sealed class EmSystemClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly HttpClient client;
    public static readonly TimeZoneInfo SlovakTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time");

    public EmSystemClient(string token, HttpMessageHandler? handler = null)
    {
        client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri("https://emsystem.pc3000.sk/"),
            Timeout = TimeSpan.FromSeconds(60)
        };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public Task<List<Company>> GetCompaniesAsync(CancellationToken cancellation) =>
        GetAsync<List<Company>>("api/v2/companies", cancellation);

    public Task<List<SalesPoint>> GetPointsAsync(long companyId, CancellationToken cancellation) =>
        GetAsync<List<SalesPoint>>($"api/pos?companyId={companyId}", cancellation);

    public async Task<List<Receipt>> GetReceiptsAsync(long companyId, long? posId, DateTime from, DateTime to,
        IProgress<int> progress, CancellationToken cancellation)
    {
        var start = ToUnixSeconds(from.Date);
        var end = ToUnixSeconds(to.Date.AddDays(1));
        var posFilter = posId is long pointId ? $"&posId={pointId}" : "";
        var all = new List<Receipt>();
        var ids = new HashSet<long>();
        const int limit = 100;
        var offset = 0;
        while (true)
        {
            var url = $"api/retail-journal/receipts?companyId={companyId}{posFilter}&fetch.sortBy=issuedAt&fetch.ascending=false&fetch.offset={offset}&fetch.limit={limit}&issuedAtFrom={start}&issuedAtTo={end}";
            var page = await GetAsync<List<Receipt>>(url, cancellation);
            if (page.Count == 0) break;
            foreach (var receipt in page)
            {
                if (!ids.Add(receipt.Id))
                    throw new InvalidDataException("EMSystem vrátil opakovaný doklad. Zoznam sa počas načítania mohol zmeniť; skúste načítanie zopakovať.");
                if (receipt.IssuedAt >= start && receipt.IssuedAt < end) all.Add(receipt);
            }
            offset = checked(offset + page.Count);
            progress.Report(all.Count);
        }
        return all;
    }

    private static long ToUnixSeconds(DateTime date)
    {
        var utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(date, DateTimeKind.Unspecified), SlovakTimeZone);
        return new DateTimeOffset(utc).ToUnixTimeSeconds();
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellation)
    {
        using var response = await client.GetAsync(path, cancellation);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidOperationException("EMSystem odmietol prístup. Skontrolujte platnosť tokenu a jeho oprávnenia na spoločnosť, predajné miesta a fiškálny žurnál.");
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"EMSystem vrátil chybu HTTP {(int)response.StatusCode}. Skúste to znova.");
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellation);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellation)
                ?? throw new InvalidDataException("EMSystem vrátil prázdnu odpoveď.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Odpoveď EMSystemu má neočakávaný formát.", ex); }
    }

    public void Dispose() => client.Dispose();
}
