using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Checks GitHub Releases for newer ISLAND builds and installs SHA-256 verified updates in place.
/// </summary>
public interface IApplicationUpdateService
{
    Version CurrentVersion { get; }
    bool IsPortableDeployment { get; }
    bool CanInstallInPlace { get; }
    string DeploymentKindLabel { get; }

    Task<AppUpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default);

    Task<AppUpdateInstallResult> DownloadAndInstallAsync(
        AppUpdateCheckResult update,
        IProgress<AppUpdateProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
