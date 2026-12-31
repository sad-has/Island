namespace Island.Core.Models;

/// <summary>
/// Result of checking GitHub Releases for a newer version of ISLAND.
/// </summary>
public sealed record AppUpdateCheckResult
{
    public bool IsSuccess { get; init; }
    public bool IsUpdateAvailable { get; init; }
    public Version CurrentVersion { get; init; } = new(1, 0, 0);
    public Version? LatestVersion { get; init; }
    public string LatestTag { get; init; } = string.Empty;
    public string? ReleaseTitle { get; init; }
    public string? ReleaseNotesSummary { get; init; }
    public string? ReleaseHtmlUrl { get; init; }
    public string? PackageAssetName { get; init; }
    public string? PackageDownloadUrl { get; init; }
    public long? PackageSizeBytes { get; init; }
    public string? ChecksumsDownloadUrl { get; init; }
    public bool IsPortableDeployment { get; init; }
    public bool CanInstallInPlace { get; init; }
    public string? InstallBlockReason { get; init; }
    public string StatusMessage { get; init; } = string.Empty;
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Incremental progress reported while downloading, verifying, and staging an application update.
/// </summary>
public sealed record AppUpdateProgress(double Percentage, string StageMessage);

/// <summary>
/// Outcome of preparing and launching the out-of-process self-update helper.
/// </summary>
public sealed record AppUpdateInstallResult(bool IsLaunched, string Message, string? ErrorMessage = null);
