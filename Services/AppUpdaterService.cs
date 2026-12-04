using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace GamerCP.Services;

public sealed class UpdateCheckResult
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public bool IsUpdateAvailable { get; init; }
    public Version CurrentVersion { get; init; } = new(1, 0, 0);
    public Version LatestVersion { get; init; } = new(1, 0, 0);
    public string TagName { get; init; } = string.Empty;
    public string ReleaseUrl { get; init; } = "https://github.com/irvingngr/gamercp/releases/latest";
    public string DownloadUrl { get; init; } = string.Empty;
    public long AssetSizeBytes { get; init; }
    public string ReleaseNotes { get; init; } = string.Empty;
}

/// <summary>
/// Checks GitHub Releases for newer portable GamerCP.exe builds, downloads with progress &amp; PE validation,
/// and performs a safe zero-installer in-place executable swap + automatic relaunch.
/// Also includes a 1-click official PawnIO.Setup helper for direct CPU MSR temperature sensors.
/// </summary>
public static class AppUpdaterService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/irvingngr/gamercp/releases/latest";
    private const string PawnIoLatestReleaseApiUrl = "https://api.github.com/repos/namazso/PawnIO.Setup/releases/latest";
    public const string PawnIoReleasesPageUrl = "https://github.com/namazso/PawnIO.Setup/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("GamerCP-Updater/1.1.14");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static Version GetCurrentVersion()
    {
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        if (v == null) return new Version(1, 1, 14);
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        var current = GetCurrentVersion();
        try
        {
            using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            reqCts.CancelAfter(TimeSpan.FromSeconds(12));

            using var resp = await Http.GetAsync(LatestReleaseApiUrl, reqCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    CurrentVersion = current,
                    ErrorMessage = $"GitHub HTTP {(int)resp.StatusCode}"
                };
            }

            string json = await resp.Content.ReadAsStringAsync(reqCts.Token);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? string.Empty).Trim() : string.Empty;
            string htmlUrl = root.TryGetProperty("html_url", out var urlEl)
                ? (urlEl.GetString() ?? "https://github.com/irvingngr/gamercp/releases/latest")
                : "https://github.com/irvingngr/gamercp/releases/latest";
            string notes = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? string.Empty).Trim() : string.Empty;

            if (!TryParseTagVersion(tag, out var latest))
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    CurrentVersion = current,
                    ErrorMessage = $"Invalid release tag: {tag}"
                };
            }

            string downloadUrl = string.Empty;
            long assetSize = 0;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? string.Empty) : string.Empty;
                    string dl = asset.TryGetProperty("browser_download_url", out var dEl) ? (dEl.GetString() ?? string.Empty) : string.Empty;
                    long sz = asset.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out long s) ? s : 0;

                    if (string.Equals(name, "GamerCP.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = dl;
                        assetSize = sz;
                        break;
                    }
                    if (string.IsNullOrEmpty(downloadUrl) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = dl;
                        assetSize = sz;
                    }
                }
            }

            bool isNewer = latest > current && !string.IsNullOrWhiteSpace(downloadUrl);
            return new UpdateCheckResult
            {
                Success = true,
                IsUpdateAvailable = isNewer,
                CurrentVersion = current,
                LatestVersion = latest,
                TagName = string.IsNullOrEmpty(tag) ? $"v{latest}" : tag,
                ReleaseUrl = htmlUrl,
                DownloadUrl = downloadUrl,
                AssetSizeBytes = assetSize,
                ReleaseNotes = notes
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                Success = false,
                CurrentVersion = current,
                ErrorMessage = ex.Message
            };
        }
    }

    /// <summary>
    /// Downloads the new GamerCP.exe, validates its size and Windows PE header, and launches a hidden
    /// post-exit batch helper that swaps the running executable in-place and relaunches Gamer CP.
    /// Caller should exit cleanly right after this method returns true.
    /// </summary>
    public static async Task<(bool Ok, string Message)> DownloadAndStageUpdateAsync(
        UpdateCheckResult info,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(info.DownloadUrl))
            return (false, "No executable download URL found in release.");

        string? currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) ||
            !currentExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(currentExe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "Self-update only applies to the compiled portable GamerCP.exe.");
        }

        string exeDir = Path.GetDirectoryName(currentExe) ?? Path.GetTempPath();
        string stagedPath = Path.Combine(exeDir, "GamerCP.exe.update");

        try
        {
            // Verify directory writability; fall back to %TEMP% if needed
            try
            {
                if (File.Exists(stagedPath)) File.Delete(stagedPath);
                using (File.Create(stagedPath)) { }
                File.Delete(stagedPath);
            }
            catch
            {
                stagedPath = Path.Combine(Path.GetTempPath(), $"GamerCP_update_{Guid.NewGuid():N}.exe");
            }

            using var resp = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            long totalBytes = resp.Content.Headers.ContentLength ?? info.AssetSizeBytes;
            await using (var remote = await resp.Content.ReadAsStreamAsync(ct))
            await using (var local = new FileStream(stagedPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                byte[] buffer = new byte[81920];
                long readTotal = 0;
                int read;
                while ((read = await remote.ReadAsync(buffer, ct)) > 0)
                {
                    await local.WriteAsync(buffer.AsMemory(0, read), ct);
                    readTotal += read;
                    if (totalBytes > 0)
                        progress?.Report(Math.Clamp(readTotal * 100.0 / totalBytes, 0, 100));
                }
            }

            // Integrity validation: size >= 5 MB + valid Windows PE ('MZ') signature
            var fi = new FileInfo(stagedPath);
            if (!fi.Exists || fi.Length < 5 * 1024 * 1024)
            {
                try { File.Delete(stagedPath); } catch { }
                return (false, "Downloaded file is unexpectedly small or incomplete.");
            }
            if (info.AssetSizeBytes > 0 && fi.Length != info.AssetSizeBytes)
            {
                try { File.Delete(stagedPath); } catch { }
                return (false, "Downloaded file size mismatch. Update aborted safely.");
            }

            byte[] magic = new byte[2];
            await using (var check = File.OpenRead(stagedPath))
            {
                int n = await check.ReadAsync(magic.AsMemory(0, 2), ct);
                if (n < 2 || magic[0] != 0x4D || magic[1] != 0x5A) // 'M', 'Z'
                {
                    try { File.Delete(stagedPath); } catch { }
                    return (false, "Downloaded file is not a valid Windows executable.");
                }
            }

            progress?.Report(100);

            // Create clean post-exit swap + relaunch script
            int pid = Environment.ProcessId;
            string scriptPath = Path.Combine(Path.GetTempPath(), $"gamercp_update_{pid}.cmd");
            string script = BuildSwapBatchScript(pid, stagedPath, currentExe);
            await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(false), ct);

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/C \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(psi);
            return (true, "OK");
        }
        catch (OperationCanceledException)
        {
            try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
            return (false, "Cancelled");
        }
        catch (Exception ex)
        {
            try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
            return (false, ex.Message);
        }
    }

    /// <summary>
    /// Downloads and runs the official Microsoft-signed PawnIO_setup.exe from namazso/PawnIO.Setup
    /// so LibreHardwareMonitor can read direct CPU MSR package temperatures &amp; per-core clocks.
    /// </summary>
    public static async Task<(bool Ok, string Message)> DownloadAndRunPawnIoInstallerAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await Http.GetAsync(PawnIoLatestReleaseApiUrl, ct);
            resp.EnsureSuccessStatusCode();
            string json = await resp.Content.ReadAsStringAsync(ct);

            string? dlUrl = null;
            using (var doc = JsonDocument.Parse(json))
            {
                if (doc.RootElement.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                {
                    foreach (var a in assets.EnumerateArray())
                    {
                        string name = a.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            dlUrl = a.TryGetProperty("browser_download_url", out var dEl) ? dEl.GetString() : null;
                            break;
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(dlUrl))
                return (false, "PawnIO installer asset not found.");

            string setupPath = Path.Combine(Path.GetTempPath(), "PawnIO_setup.exe");
            using (var dlResp = await Http.GetAsync(dlUrl, ct))
            {
                dlResp.EnsureSuccessStatusCode();
                await using var remote = await dlResp.Content.ReadAsStreamAsync(ct);
                await using var local = File.Create(setupPath);
                await remote.CopyToAsync(local, ct);
            }

            var proc = Process.Start(new ProcessStartInfo
            {
                FileName = setupPath,
                UseShellExecute = true,
                Verb = "runas"
            });
            if (proc != null)
                await proc.WaitForExitAsync(ct);

            return (true, "PawnIO installer completed.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static string BuildSwapBatchScript(int pid, string stagedExe, string targetExe)
    {
        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("setlocal");
        sb.AppendLine($"set \"PID={pid}\"");
        sb.AppendLine($"set \"SRC={stagedExe}\"");
        sb.AppendLine($"set \"DST={targetExe}\"");
        sb.AppendLine("set /a WAIT_TRIES=0");
        sb.AppendLine(":WAIT_EXIT");
        sb.AppendLine("tasklist /FI \"PID eq %PID%\" 2>NUL | find /I \"%PID%\" >NUL");
        sb.AppendLine("if %ERRORLEVEL%==0 (");
        sb.AppendLine("  set /a WAIT_TRIES+=1");
        sb.AppendLine("  if %WAIT_TRIES% GEQ 30 goto DO_SWAP");
        sb.AppendLine("  ping -n 1 -w 500 127.0.0.1 >NUL");
        sb.AppendLine("  goto WAIT_EXIT");
        sb.AppendLine(")");
        sb.AppendLine(":DO_SWAP");
        sb.AppendLine("set /a SWAP_TRIES=0");
        sb.AppendLine(":TRY_MOVE");
        sb.AppendLine("move /Y \"%SRC%\" \"%DST%\" >NUL 2>&1");
        sb.AppendLine("if %ERRORLEVEL%==0 goto LAUNCH");
        sb.AppendLine("copy /Y \"%SRC%\" \"%DST%\" >NUL 2>&1");
        sb.AppendLine("if %ERRORLEVEL%==0 (");
        sb.AppendLine("  del /F /Q \"%SRC%\" >NUL 2>&1");
        sb.AppendLine("  goto LAUNCH");
        sb.AppendLine(")");
        sb.AppendLine("set /a SWAP_TRIES+=1");
        sb.AppendLine("if %SWAP_TRIES% LSS 20 (");
        sb.AppendLine("  ping -n 1 -w 500 127.0.0.1 >NUL");
        sb.AppendLine("  goto TRY_MOVE");
        sb.AppendLine(")");
        sb.AppendLine(":LAUNCH");
        sb.AppendLine("start \"\" \"%DST%\"");
        sb.AppendLine("del /F /Q \"%~f0\" >NUL 2>&1");
        return sb.ToString();
    }

    private static bool TryParseTagVersion(string tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag)) return false;
        string cleaned = tag.Trim().TrimStart('v', 'V');
        int dash = cleaned.IndexOf('-');
        if (dash > 0) cleaned = cleaned[..dash];
        if (!Version.TryParse(cleaned, out var parsed) || parsed == null) return false;
        version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
        return true;
    }
}
