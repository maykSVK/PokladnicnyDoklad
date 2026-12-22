using System.Diagnostics;
using System.IO;

namespace PosFilter;

internal static class UpdateInstaller
{
    private const string DirectoryPrefix = "PokladnicnyPrehlad-Update-";

    internal static void Start(string stagingDirectory, string installationDirectory)
    {
        ValidateStagingDirectory(stagingDirectory);
        var executable = Path.Combine(stagingDirectory, "helper", "PokladnicnyPrehlad.exe");
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(executable)! };
        start.ArgumentList.Add("--apply-update");
        start.ArgumentList.Add(stagingDirectory);
        start.ArgumentList.Add(installationDirectory);
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Pomocný program aktualizácie sa nespustil.");
    }

    internal static void Apply(string stagingDirectory, string installationDirectory, int parentId)
    {
        ValidateStagingDirectory(stagingDirectory);
        var helper = Path.GetFullPath(Path.Combine(stagingDirectory, "helper", "PokladnicnyPrehlad.exe"));
        if (!string.Equals(Environment.ProcessPath, helper, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Aktualizácia sa musí spustiť z pripraveného pomocného programu.");
        installationDirectory = Path.GetFullPath(installationDirectory);
        if (!File.Exists(Path.Combine(installationDirectory, "PokladnicnyPrehlad.exe")))
            throw new InvalidDataException("Pôvodná aplikácia sa nenašla.");
        WaitForExit(parentId);
        ReplaceFiles(stagingDirectory, installationDirectory);

        var executable = Path.Combine(installationDirectory, "PokladnicnyPrehlad.exe");
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = installationDirectory };
        start.ArgumentList.Add("--cleanup-update");
        start.ArgumentList.Add(stagingDirectory);
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Aktualizovaná aplikácia sa nespustila.");
    }

    internal static void ReplaceFiles(string stagingDirectory, string installationDirectory)
    {
        var payload = Path.Combine(stagingDirectory, "payload");
        var backup = Path.Combine(stagingDirectory, "backup");
        Directory.CreateDirectory(backup);
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in UpdateClient.PackageFiles)
        {
            var source = Path.Combine(payload, name);
            var target = Path.Combine(installationDirectory, name);
            if (!File.Exists(source) || (File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"V aktualizácii chýba platný súbor {name}.");
            if (Directory.Exists(target))
                throw new IOException($"Cieľový súbor {name} je priečinok.");
            if (File.Exists(target))
            {
                if ((File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"Cieľový súbor {name} je odkaz.");
                File.Copy(target, Path.Combine(backup, name));
                existing.Add(name);
            }
        }

        var attempted = new List<string>();
        try
        {
            foreach (var name in UpdateClient.PackageFiles)
            {
                attempted.Add(name);
                File.Copy(Path.Combine(payload, name), Path.Combine(installationDirectory, name), overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var errors = new List<Exception> { ex };
            foreach (var name in attempted.AsEnumerable().Reverse())
            {
                try
                {
                    var target = Path.Combine(installationDirectory, name);
                    if (existing.Contains(name)) File.Copy(Path.Combine(backup, name), target, overwrite: true);
                    else if (File.Exists(target)) File.Delete(target);
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                {
                    errors.Add(rollbackError);
                }
            }
            if (errors.Count > 1)
                throw new AggregateException($"Aktualizácia zlyhala a niektoré súbory sa nepodarilo obnoviť. Záloha je v {backup}.", errors);
            throw;
        }
    }

    internal static void Cleanup(string stagingDirectory, int helperId)
    {
        ValidateStagingDirectory(stagingDirectory);
        WaitForExit(helperId);
        Directory.Delete(stagingDirectory, recursive: true);
    }

    private static void ValidateStagingDirectory(string directory)
    {
        var fullPath = Path.GetFullPath(directory);
        var parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        var name = Path.GetFileName(fullPath);
        if (!string.Equals(Path.GetDirectoryName(fullPath), parent, StringComparison.OrdinalIgnoreCase) ||
            !name.StartsWith(DirectoryPrefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(name[DirectoryPrefix.Length..], "N", out _) ||
            !Directory.Exists(fullPath) || (File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Neplatný priečinok aktualizácie.");
    }

    private static void WaitForExit(int processId)
    {
        if (processId <= 0) throw new InvalidDataException("Neplatný proces aktualizácie.");
        Process process;
        try { process = Process.GetProcessById(processId); }
        catch (ArgumentException) { return; }
        using (process)
        {
            if (!process.WaitForExit(30000))
                throw new TimeoutException("Aplikácia sa neukončila v časovom limite.");
        }
    }
}
