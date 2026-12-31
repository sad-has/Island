using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Island.Core.Interfaces;
using Island.Core.Models;
using Microsoft.Extensions.Logging;

namespace Island.Infrastructure.Updates;

/// <summary>
/// Privacy-preserving GitHub Releases updater supporting both portable and framework-dependent ZIP distributions
/// with SHA-256 checksum verification, Zip-Slip protection, and safe process handoff.
/// </summary>
public sealed partial class GitHubReleaseUpdateService : IApplicationUpdateService, IDisposable
{
    public const string DefaultLatestReleaseApiUrl = "https://api.github.com/repos/sad-has/Island/releases/latest";
    public const string DefaultReleasesPageUrl = "https://github.com/sad-has/Island/releases";

    private static readonly string[] TrustedHosts =
    [
        "github.com",
        "api.github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
        "github-releases.githubusercontent.com",
        "codeload.github.com"
    ];

    private readonly ILogger<GitHubReleaseUpdateService> _logger;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly string _latestReleaseApiUrl;
    private readonly string _installDirectory;
    private readonly string _stagingRootDirectory;
    private readonly Func<string, Process?> _updaterLauncher;
    private readonly Action _requestShutdown;
    private readonly Func<int> _currentPidProvider;

    public Version CurrentVersion { get; }
    public bool IsPortableDeployment { get; }
    public bool CanInstallInPlace { get; }
    public string DeploymentKindLabel { get; }

    public GitHubReleaseUpdateService(
        ILogger<GitHubReleaseUpdateService> logger,
        HttpMessageHandler? httpHandler = null,
        Version? currentVersion = null,
        string? installDirectory = null,
        string? stagingRootDirectory = null,
        string latestReleaseApiUrl = DefaultLatestReleaseApiUrl,
        Action? requestShutdown = null,
        Func<string, Process?>? updaterLauncher = null,
        Func<int>? currentPidProvider = null)
    {
        _logger = logger;
        _latestReleaseApiUrl = latestReleaseApiUrl;
        _installDirectory = Path.GetFullPath((installDirectory ?? AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        _stagingRootDirectory = stagingRootDirectory ?? Path.GetTempPath();
        _requestShutdown = requestShutdown ?? (() => { });
        _updaterLauncher = updaterLauncher ?? LaunchDetachedPowerShell;
        _currentPidProvider = currentPidProvider ?? (() => Environment.ProcessId);

        var rawVersion = currentVersion ?? Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0);
        CurrentVersion = NormalizeVersion(rawVersion);

        IsPortableDeployment = !File.Exists(Path.Combine(_installDirectory, "Island.Core.dll"));
        var isSourceBuild = IsSourceCheckoutBuildDirectory(_installDirectory);
        CanInstallInPlace = !isSourceBuild;
        DeploymentKindLabel = isSourceBuild
            ? "Source Build (git pull)"
            : IsPortableDeployment
                ? "Portable Single-File"
                : "Framework-Dependent";

        if (httpHandler is not null)
        {
            _httpClient = new HttpClient(httpHandler, disposeHandler: false);
            _ownsHttpClient = false;
        }
        else
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            _httpClient = new HttpClient(handler, disposeHandler: true);
            _ownsHttpClient = true;
        }

        _httpClient.Timeout = TimeSpan.FromSeconds(30);
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"ISLAND-Desktop-Updater/{CurrentVersion}");
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async Task<AppUpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync(_latestReleaseApiUrl, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new AppUpdateCheckResult
                {
                    IsSuccess = true,
                    IsUpdateAvailable = false,
                    CurrentVersion = CurrentVersion,
                    ReleaseHtmlUrl = DefaultReleasesPageUrl,
                    IsPortableDeployment = IsPortableDeployment,
                    CanInstallInPlace = CanInstallInPlace,
                    StatusMessage = $"No published GitHub release found yet (running v{CurrentVersion})."
                };
            }

            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                return FailureCheck("GitHub API rate limit reached. Try again later or open GitHub Releases.");
            }

            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            var root = doc.RootElement;

            var tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? string.Empty : string.Empty;
            var htmlUrl = root.TryGetProperty("html_url", out var htmlEl) && IsTrustedGitHubUrl(htmlEl.GetString())
                ? htmlEl.GetString()!
                : DefaultReleasesPageUrl;
            var releaseTitle = root.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : tagName;
            var body = root.TryGetProperty("body", out var bodyEl) ? SummarizeReleaseNotes(bodyEl.GetString()) : null;

            if (!TryParseTagVersion(tagName, out var latestVersion) || latestVersion is null)
            {
                return FailureCheck($"Latest release tag '{tagName}' does not have a valid semantic version.");
            }

            var isUpdateAvailable = NormalizeVersion(latestVersion) > CurrentVersion;
            (string? assetName, string? assetUrl, long? assetSize, string? checksumUrl) = ExtractReleaseAssets(root, IsPortableDeployment);

            var blockReason = CanInstallInPlace
                ? null
                : "Running from a source build folder (src\\Island.App\\bin). Update using 'git pull' + 'dotnet build', or run a packaged release binary.";

            if (isUpdateAvailable && CanInstallInPlace && string.IsNullOrWhiteSpace(assetUrl))
            {
                blockReason = "This release does not contain a matching trusted Windows ZIP asset. Download manually from GitHub Releases.";
            }

            var status = !isUpdateAvailable
                ? $"You're up to date (v{CurrentVersion})."
                : assetName is not null && assetSize is long size
                    ? $"Update available: v{latestVersion} ({Math.Round(size / (1024.0 * 1024.0), 1)} MB)"
                    : $"Update available: v{latestVersion}";

            return new AppUpdateCheckResult
            {
                IsSuccess = true,
                IsUpdateAvailable = isUpdateAvailable,
                CurrentVersion = CurrentVersion,
                LatestVersion = latestVersion,
                LatestTag = string.IsNullOrWhiteSpace(tagName) ? $"v{latestVersion}" : tagName,
                ReleaseTitle = string.IsNullOrWhiteSpace(releaseTitle) ? tagName : releaseTitle,
                ReleaseNotesSummary = body,
                ReleaseHtmlUrl = htmlUrl,
                PackageAssetName = assetName,
                PackageDownloadUrl = assetUrl,
                PackageSizeBytes = assetSize,
                ChecksumsDownloadUrl = checksumUrl,
                IsPortableDeployment = IsPortableDeployment,
                CanInstallInPlace = CanInstallInPlace && !string.IsNullOrWhiteSpace(assetUrl),
                InstallBlockReason = blockReason,
                StatusMessage = status
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "GitHub Releases update check failed.");
            return FailureCheck($"Unable to check for updates: {ex.Message}");
        }
    }

    public async Task<AppUpdateInstallResult> DownloadAndInstallAsync(
        AppUpdateCheckResult update,
        IProgress<AppUpdateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        if (!update.IsUpdateAvailable)
        {
            return new AppUpdateInstallResult(false, "Already up to date.");
        }

        if (!CanInstallInPlace)
        {
            return new AppUpdateInstallResult(false, "Cannot overwrite source build folder.", update.InstallBlockReason);
        }

        if (string.IsNullOrWhiteSpace(update.PackageDownloadUrl) || !IsTrustedGitHubUrl(update.PackageDownloadUrl))
        {
            return new AppUpdateInstallResult(false, "Missing or untrusted update package URL.", "Update asset URL must be an HTTPS GitHub URL.");
        }

        if (!string.IsNullOrWhiteSpace(update.ChecksumsDownloadUrl) && !IsTrustedGitHubUrl(update.ChecksumsDownloadUrl))
        {
            return new AppUpdateInstallResult(false, "Untrusted checksums URL.", "Checksums URL must be an HTTPS GitHub URL.");
        }

        var jobId = Guid.NewGuid().ToString("N")[..10];
        var workDir = Path.Combine(_stagingRootDirectory, $"ISLAND-Update-{jobId}");
        var zipPath = Path.Combine(workDir, update.PackageAssetName ?? "island-update.zip");
        var extractDir = Path.Combine(workDir, "extracted");

        try
        {
            Directory.CreateDirectory(workDir);
            Directory.CreateDirectory(extractDir);

            progress?.Report(new AppUpdateProgress(5, $"Downloading {update.PackageAssetName ?? "update archive"}..."));
            await DownloadFileAsync(update.PackageDownloadUrl, zipPath, update.PackageSizeBytes, progress, cancellationToken).ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(update.ChecksumsDownloadUrl) && !string.IsNullOrWhiteSpace(update.PackageAssetName))
            {
                progress?.Report(new AppUpdateProgress(72, "Verifying SHA-256 checksum..."));
                var checksumsContent = await _httpClient.GetStringAsync(update.ChecksumsDownloadUrl, cancellationToken).ConfigureAwait(false);
                var expectedMap = ParseChecksums(checksumsContent);
                if (!expectedMap.TryGetValue(update.PackageAssetName, out var expectedHash))
                {
                    CleanupStagingDirectory(workDir);
                    return new AppUpdateInstallResult(false, "Checksum verification failed.", $"Asset '{update.PackageAssetName}' was not listed in checksums.txt.");
                }

                var actualHash = await ComputeSha256HexAsync(zipPath, cancellationToken).ConfigureAwait(false);
                if (!string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase))
                {
                    CleanupStagingDirectory(workDir);
                    return new AppUpdateInstallResult(false, "Checksum mismatch detected.", $"Expected SHA-256 {expectedHash}, computed {actualHash}.");
                }
            }

            progress?.Report(new AppUpdateProgress(84, "Extracting update package..."));
            ExtractZipSafely(zipPath, extractDir);

            var payloadRoot = ResolveExtractedPayloadRoot(extractDir);
            if (!File.Exists(Path.Combine(payloadRoot, "ISLAND.exe")))
            {
                CleanupStagingDirectory(workDir);
                return new AppUpdateInstallResult(false, "Invalid update package.", "Extracted update package does not contain ISLAND.exe.");
            }

            progress?.Report(new AppUpdateProgress(95, "Preparing restart to apply update..."));
            var scriptPath = Path.Combine(workDir, "apply-update.ps1");
            var scriptText = BuildApplyUpdateScript(
                _currentPidProvider(),
                payloadRoot,
                _installDirectory,
                Path.Combine(_installDirectory, "ISLAND.exe"),
                workDir);
            await File.WriteAllTextAsync(scriptPath, scriptText, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken).ConfigureAwait(false);

            var launched = _updaterLauncher(scriptPath);
            if (launched is null)
            {
                CleanupStagingDirectory(workDir);
                return new AppUpdateInstallResult(false, "Failed to start updater helper.", "Unable to launch PowerShell updater process.");
            }

            progress?.Report(new AppUpdateProgress(100, "Restarting ISLAND to complete update..."));
            _requestShutdown();
            return new AppUpdateInstallResult(true, "Update staged. ISLAND is restarting to finish installation.");
        }
        catch (OperationCanceledException)
        {
            CleanupStagingDirectory(workDir);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to download or stage ISLAND update.");
            CleanupStagingDirectory(workDir);
            return new AppUpdateInstallResult(false, "Update installation failed.", ex.Message);
        }
    }

    public static bool TryParseTagVersion(string? tag, out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var trimmed = tag.Trim().TrimStart('v', 'V');
        var match = SemanticVersionPrefixRegex().Match(trimmed);
        if (!match.Success)
        {
            return false;
        }

        if (!Version.TryParse(match.Groups[1].Value, out var parsed))
        {
            return false;
        }

        version = NormalizeVersion(parsed);
        return true;
    }

    public static Dictionary<string, string> ParseChecksums(string content)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(content))
        {
            return map;
        }

        using var reader = new StringReader(content);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#'))
            {
                continue;
            }

            var match = ChecksumLineRegex().Match(trimmed);
            if (match.Success)
            {
                var hash = match.Groups[1].Value.ToLowerInvariant();
                var fileName = Path.GetFileName(match.Groups[2].Value.Trim().TrimStart('*'));
                if (!string.IsNullOrEmpty(fileName))
                {
                    map[fileName] = hash;
                }
            }
        }

        return map;
    }

    public static bool IsTrustedGitHubUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return TrustedHosts.Any(host => string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase));
    }

    public static void ExtractZipSafely(string zipPath, string destinationDirectory)
    {
        var fullDestRoot = Path.GetFullPath(destinationDirectory);
        if (!fullDestRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            fullDestRoot += Path.DirectorySeparatorChar;
        }

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.FullName))
            {
                continue;
            }

            var normalizedEntry = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
            var targetPath = Path.GetFullPath(Path.Combine(fullDestRoot, normalizedEntry));
            if (!targetPath.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Archive entry '{entry.FullName}' points outside the staging directory.");
            }

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(targetPath);
                continue;
            }

            var parentDir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            entry.ExtractToFile(targetPath, overwrite: true);
        }
    }

    public static string BuildApplyUpdateScript(
        int parentPid,
        string sourceDirectory,
        string targetDirectory,
        string executablePath,
        string stagingWorkDirectory)
    {
        static string PsQuote(string s) => $"'{s.Replace("'", "''")}'";

        return $$"""
            $ErrorActionPreference = 'Stop'
            $parentPid = {{parentPid}}
            $sourceDir = {{PsQuote(sourceDirectory)}}
            $targetDir = {{PsQuote(targetDirectory)}}
            $exePath = {{PsQuote(executablePath)}}
            $workDir = {{PsQuote(stagingWorkDirectory)}}

            $deadline = (Get-Date).AddSeconds(30)
            while ((Get-Date) -lt $deadline) {
                $p = Get-Process -Id $parentPid -ErrorAction SilentlyContinue
                if ($null -eq $p) { break }
                Start-Sleep -Milliseconds 250
            }

            $copied = $false
            for ($attempt = 1; $attempt -le 12; $attempt++) {
                try {
                    Get-ChildItem -LiteralPath $sourceDir -Force | ForEach-Object {
                        Copy-Item -LiteralPath $_.FullName -Destination $targetDir -Recurse -Force
                    }
                    $copied = $true
                    break
                } catch {
                    Start-Sleep -Milliseconds 350
                }
            }

            if ($copied -and (Test-Path -LiteralPath $exePath)) {
                Start-Process -FilePath $exePath -WorkingDirectory $targetDir
            }

            try {
                Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction SilentlyContinue
            } catch {
            }
            """;
    }

    private static string ResolveExtractedPayloadRoot(string extractDir)
    {
        if (File.Exists(Path.Combine(extractDir, "ISLAND.exe")))
        {
            return extractDir;
        }

        var subDirs = Directory.GetDirectories(extractDir);
        if (subDirs.Length == 1 && File.Exists(Path.Combine(subDirs[0], "ISLAND.exe")))
        {
            return subDirs[0];
        }

        return extractDir;
    }

    private async Task DownloadFileAsync(
        string url,
        string destinationPath,
        long? expectedSize,
        IProgress<AppUpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? expectedSize ?? 0L;
        await using var sourceStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var targetStream = File.Create(destinationPath);

        var buffer = new byte[81920];
        long readSoFar = 0;
        var lastPct = -1;

        while (true)
        {
            var bytesRead = await sourceStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (bytesRead <= 0)
            {
                break;
            }

            await targetStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
            readSoFar += bytesRead;

            if (totalBytes > 0)
            {
                var pct = 5 + (int)Math.Clamp(Math.Round((readSoFar * 65.0) / totalBytes), 0, 65);
                if (pct != lastPct)
                {
                    lastPct = pct;
                    progress?.Report(new AppUpdateProgress(pct, $"Downloading update... {Math.Round(readSoFar / (1024.0 * 1024.0), 1)} MB"));
                }
            }
        }
    }

    private static async Task<string> ComputeSha256HexAsync(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static (string? AssetName, string? DownloadUrl, long? SizeBytes, string? ChecksumsUrl) ExtractReleaseAssets(
        JsonElement releaseRoot,
        bool preferPortable)
    {
        if (!releaseRoot.TryGetProperty("assets", out var assetsEl) || assetsEl.ValueKind != JsonValueKind.Array)
        {
            return (null, null, null, null);
        }

        string? checksumUrl = null;
        string? portableName = null;
        string? portableUrl = null;
        long? portableSize = null;
        string? fddName = null;
        string? fddUrl = null;
        long? fddSize = null;

        foreach (var asset in assetsEl.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
            var url = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() : null;
            var size = asset.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out var sVal) ? sVal : (long?)null;

            if (string.IsNullOrWhiteSpace(name) || !IsTrustedGitHubUrl(url))
            {
                continue;
            }

            if (string.Equals(name, "checksums.txt", StringComparison.OrdinalIgnoreCase))
            {
                checksumUrl = url;
                continue;
            }

            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (name.Contains("portable", StringComparison.OrdinalIgnoreCase))
            {
                portableName = name;
                portableUrl = url;
                portableSize = size;
            }
            else if (name.Contains("framework-dependent", StringComparison.OrdinalIgnoreCase))
            {
                fddName = name;
                fddUrl = url;
                fddSize = size;
            }
        }

        if (preferPortable)
        {
            return portableUrl is not null
                ? (portableName, portableUrl, portableSize, checksumUrl)
                : (fddName, fddUrl, fddSize, checksumUrl);
        }

        return fddUrl is not null
            ? (fddName, fddUrl, fddSize, checksumUrl)
            : (portableName, portableUrl, portableSize, checksumUrl);
    }

    private static string? SummarizeReleaseNotes(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return null;
        }

        var lines = rawBody
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => !l.StartsWith("<!--"))
            .Take(4)
            .Select(l => l.TrimStart('#', '-', '*', ' ').Replace("**", string.Empty).Replace("`", string.Empty));

        var summary = string.Join(" • ", lines).Trim();
        return summary.Length > 260 ? $"{summary[..257]}..." : summary;
    }

    private static bool IsSourceCheckoutBuildDirectory(string installDir)
    {
        var normalized = installDir.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        return normalized.Contains(@"\src\Island.App\bin\", StringComparison.OrdinalIgnoreCase);
    }

    private static Version NormalizeVersion(Version version) =>
        new(Math.Max(0, version.Major), Math.Max(0, version.Minor), Math.Max(0, version.Build));

    private AppUpdateCheckResult FailureCheck(string error) => new()
    {
        IsSuccess = false,
        IsUpdateAvailable = false,
        CurrentVersion = CurrentVersion,
        ReleaseHtmlUrl = DefaultReleasesPageUrl,
        IsPortableDeployment = IsPortableDeployment,
        CanInstallInPlace = CanInstallInPlace,
        StatusMessage = error,
        ErrorMessage = error
    };

    private static Process? LaunchDetachedPowerShell(string scriptPath)
    {
        return Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
    }

    private static void CleanupStagingDirectory(string workDir)
    {
        try
        {
            if (Directory.Exists(workDir))
            {
                Directory.Delete(workDir, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup issues on temp files.
        }
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }

    [GeneratedRegex(@"^(\d+\.\d+(?:\.\d+)?(?:\.\d+)?)")]
    private static partial Regex SemanticVersionPrefixRegex();

    [GeneratedRegex(@"^([0-9a-fA-F]{64})\s+\*?(.+)$")]
    private static partial Regex ChecksumLineRegex();
}
