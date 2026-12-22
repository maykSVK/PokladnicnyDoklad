using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PosFilter;

internal sealed record AvailableUpdate(Version Version, Uri DownloadUri, long Size, string Digest);

internal sealed class UpdateClient : IDisposable
{
    private const long MaximumArchiveSize = 300L * 1024 * 1024;
    private const long MaximumExtractedSize = 1024L * 1024 * 1024;
    private const string ReleaseApi = "https://api.github.com/repos/maykSVK/PokladnicnyDoklad/releases/latest";
    private readonly HttpClient client;

    internal static readonly string[] PackageFiles =
    [
        "PokladnicnyPrehlad.exe",
        "D3DCompiler_47_cor3.dll",
        "PenImc_cor3.dll",
        "PresentationNative_cor3.dll",
        "vcruntime140_cor3.dll",
        "wpfgfx_cor3.dll"
    ];

    public UpdateClient(HttpMessageHandler? handler = null)
    {
        client = new HttpClient(handler ?? new HttpClientHandler()) { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PokladnicnyPrehlad");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async Task<AvailableUpdate?> CheckAsync(Version current, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await client.GetAsync(ReleaseApi, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        var release = await JsonSerializer.DeserializeAsync<Release>(stream, cancellationToken: timeout.Token)
            ?? throw new InvalidDataException("GitHub vrátil prázdnu odpoveď.");
        if (release.Tag is null || !release.Tag.StartsWith('v') ||
            !Version.TryParse(release.Tag[1..], out var version) ||
            version.Build < 0 || version.Revision >= 0 ||
            release.Tag != $"v{version.Major}.{version.Minor}.{version.Build}")
            throw new InvalidDataException("Vydanie na GitHube nemá podporované číslo verzie.");

        var currentVersion = new Version(current.Major, current.Minor, Math.Max(current.Build, 0));
        if (version <= currentVersion) return null;

        var name = $"PokladnicnyPrehlad-{version}-win-x64.zip";
        var assets = release.Assets?.Where(asset => asset.Name == name && asset.State == "uploaded").ToList()
            ?? throw new InvalidDataException("Vydanie neobsahuje zoznam súborov.");
        if (assets.Count != 1) throw new InvalidDataException("Vydanie neobsahuje očakávaný aktualizačný balík.");
        var asset = assets[0];
        var expectedUrl = $"https://github.com/maykSVK/PokladnicnyDoklad/releases/download/{release.Tag}/{name}";
        if (!Uri.TryCreate(asset.Url, UriKind.Absolute, out var url) || url.AbsoluteUri != expectedUrl ||
            asset.Size <= 0 || asset.Size > MaximumArchiveSize ||
            asset.Digest is null || !asset.Digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            asset.Digest.Length != 71 || !asset.Digest.AsSpan(7).ToArray().All(Uri.IsHexDigit))
            throw new InvalidDataException("Aktualizačný balík má neplatné údaje alebo kontrolný súčet.");
        return new AvailableUpdate(version, url, asset.Size, asset.Digest[7..]);
    }

    public async Task<string> DownloadAndPrepareAsync(AvailableUpdate update, string installation, CancellationToken cancellation)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"PokladnicnyPrehlad-Update-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var archivePath = Path.Combine(directory, "update.zip");
            using (var response = await client.GetAsync(update.DownloadUri, HttpCompletionOption.ResponseHeadersRead, cancellation))
            {
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is long length && length != update.Size)
                    throw new InvalidDataException("Veľkosť aktualizačného balíka nesúhlasí.");
                await using var input = await response.Content.ReadAsStreamAsync(cancellation);
                await using var output = new FileStream(archivePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                var buffer = new byte[81920];
                long total = 0;
                int count;
                while ((count = await input.ReadAsync(buffer, cancellation)) > 0)
                {
                    total += count;
                    if (total > update.Size) throw new InvalidDataException("Aktualizačný balík je väčší, ako uvádza GitHub.");
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellation);
                }
                if (total != update.Size) throw new InvalidDataException("Aktualizačný balík sa nestiahol celý.");
            }

            await using (var archive = File.OpenRead(archivePath))
            {
                var hash = Convert.ToHexString(await SHA256.HashDataAsync(archive, cancellation));
                if (!hash.Equals(update.Digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Kontrolný súčet aktualizácie nesúhlasí.");
            }

            var payload = Path.Combine(directory, "payload");
            Directory.CreateDirectory(payload);
            await ExtractAsync(archivePath, payload, cancellation);
            var helper = Path.Combine(directory, "helper");
            Directory.CreateDirectory(helper);
            foreach (var name in PackageFiles)
            {
                var source = Path.Combine(installation, name);
                if (!File.Exists(source))
                    throw new InvalidDataException("Aktualizácia vyžaduje úplnú prenosnú verziu aplikácie.");
                File.Copy(source, Path.Combine(helper, name));
            }
            File.Delete(archivePath);
            return directory;
        }
        catch
        {
            Directory.Delete(directory, recursive: true);
            throw;
        }
    }

    internal static async Task ExtractAsync(string archivePath, string destination, CancellationToken cancellation)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        var expected = new HashSet<string>(PackageFiles, StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!expected.Remove(entry.FullName) || (entry.ExternalAttributes >> 16 & 0xF000) == 0xA000 ||
                entry.Length < 0 || entry.Length > MaximumArchiveSize)
                throw new InvalidDataException("Aktualizačný balík obsahuje neočakávaný súbor.");
            total += entry.Length;
            if (total > MaximumExtractedSize) throw new InvalidDataException("Aktualizačný balík je príliš veľký.");
            await using var input = entry.Open();
            await using var output = new FileStream(Path.Combine(destination, entry.FullName), FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            var buffer = new byte[81920];
            long written = 0;
            int count;
            while ((count = await input.ReadAsync(buffer, cancellation)) > 0)
            {
                written += count;
                if (written > entry.Length) throw new InvalidDataException("Súbor aktualizácie je väčší, ako uvádza archív.");
                await output.WriteAsync(buffer.AsMemory(0, count), cancellation);
            }
            if (written != entry.Length) throw new InvalidDataException("Súbor aktualizácie nie je úplný.");
        }
        if (expected.Count != 0) throw new InvalidDataException("Aktualizačný balík neobsahuje všetky potrebné súbory.");
    }

    public void Dispose() => client.Dispose();

    private sealed class Release
    {
        [JsonPropertyName("tag_name")] public string? Tag { get; set; }
        [JsonPropertyName("assets")] public List<Asset>? Assets { get; set; }
    }

    private sealed class Asset
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("state")] public string? State { get; set; }
        [JsonPropertyName("browser_download_url")] public string? Url { get; set; }
        [JsonPropertyName("size")] public long Size { get; set; }
        [JsonPropertyName("digest")] public string? Digest { get; set; }
    }
}
