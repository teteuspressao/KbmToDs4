using System.Diagnostics;
using System.Security.Cryptography;
using Nefarius.ViGEm.Client;

namespace KbmToDs4.Engine;

/// <summary>An official driver installer, pinned to one release by URL and SHA-256.</summary>
public sealed record DriverPackage(string Name, string Url, string FileName, string Sha256);

/// <summary>Detects, downloads, verifies and launches the drivers the app depends on.</summary>
public static class DriverSetup
{
    public static readonly DriverPackage ViGEmBus = new(
        "ViGEmBus",
        "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe",
        "ViGEmBus_1.22.0_x64_x86_arm64.exe",
        "89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A");

    public static readonly DriverPackage HidHide = new(
        "HidHide",
        "https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe",
        "HidHide_1.5.230_x64.exe",
        "F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6");

    /// <summary>True when the driver is installed and answering, not just present on disk.</summary>
    public static bool IsViGEmBusReady()
    {
        try
        {
            using var client = new ViGEmClient();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsHidHideInstalled() => HidHideManager.FindCli() != null;

    /// <summary>
    /// Downloads the installer, checks its SHA-256 and runs it (Windows asks for permission).
    /// Returns the installer's exit code. Throws InvalidDataException if the file is not the expected one.
    /// </summary>
    public static async Task<int> InstallAsync(DriverPackage package, IProgress<int> progress, CancellationToken ct)
    {
        string dir = Path.Combine(Path.GetTempPath(), "KbmToDs4-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, package.FileName);
        try
        {
            await DownloadAsync(package.Url, file, progress, ct);

            // Kept open for reading so the file cannot be swapped between the check and the launch.
            using var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            string hash = Convert.ToHexString(await SHA256.HashDataAsync(locked, ct));
            if (!hash.Equals(package.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("the downloaded file is not the official installer, so it was not opened");

            using var p = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true })
                          ?? throw new InvalidOperationException("the installer did not start");
            await p.WaitForExitAsync(ct);
            return p.ExitCode;
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* still in use: Windows cleans %TEMP% */ }
        }
    }

    private static async Task DownloadAsync(string url, string file, IProgress<int> progress, CancellationToken ct)
    {
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("KbmToDs4");
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? 0;

        await using var source = await response.Content.ReadAsStreamAsync(ct);
        await using var target = File.Create(file);
        var buffer = new byte[81920];
        long done = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct);
            done += read;
            if (total > 0) progress.Report((int)(done * 100 / total));
        }
    }
}
