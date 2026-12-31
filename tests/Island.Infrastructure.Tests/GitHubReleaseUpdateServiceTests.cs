using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Island.Infrastructure.Updates;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Island.Infrastructure.Tests;

public sealed class GitHubReleaseUpdateServiceTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"IslandUpdaterTests_{Guid.NewGuid():N}");

    public GitHubReleaseUpdateServiceTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Theory]
    [InlineData("v1.2.3", true, 1, 2, 3)]
    [InlineData("V2.0.0-beta.1", true, 2, 0, 0)]
    [InlineData("1.5", true, 1, 5, 0)]
    [InlineData("not-a-version", false, 0, 0, 0)]
    [InlineData("", false, 0, 0, 0)]
    public void TryParseTagVersion_ParsesValidTags(string tag, bool expectedSuccess, int major, int minor, int build)
    {
        var ok = GitHubReleaseUpdateService.TryParseTagVersion(tag, out var parsed);
        Assert.Equal(expectedSuccess, ok);
        if (expectedSuccess)
        {
            Assert.NotNull(parsed);
            Assert.Equal(new Version(major, minor, build), parsed);
        }
    }

    [Theory]
    [InlineData("https://github.com/sad-has/Island/releases/download/v1.1.0/ISLAND.zip", true)]
    [InlineData("https://objects.githubusercontent.com/some/path", true)]
    [InlineData("http://github.com/sad-has/Island/releases", false)]
    [InlineData("https://evil.example.com/ISLAND.zip", false)]
    [InlineData("file:///C:/temp/ISLAND.zip", false)]
    public void IsTrustedGitHubUrl_AllowsOnlyHttpsGitHubHosts(string url, bool expected)
    {
        Assert.Equal(expected, GitHubReleaseUpdateService.IsTrustedGitHubUrl(url));
    }

    [Fact]
    public async Task CheckForUpdatesAsync_SelectsMatchingPackageForPortableAndFrameworkDependent()
    {
        const string json = """
            {
              "tag_name": "v1.4.2",
              "name": "ISLAND v1.4.2",
              "html_url": "https://github.com/sad-has/Island/releases/tag/v1.4.2",
              "body": "## Highlights\n- Added feature X",
              "assets": [
                {
                  "name": "ISLAND-v1.4.2-win-x64-framework-dependent.zip",
                  "browser_download_url": "https://github.com/sad-has/Island/releases/download/v1.4.2/ISLAND-v1.4.2-win-x64-framework-dependent.zip",
                  "size": 10485760
                },
                {
                  "name": "ISLAND-v1.4.2-win-x64-portable.zip",
                  "browser_download_url": "https://github.com/sad-has/Island/releases/download/v1.4.2/ISLAND-v1.4.2-win-x64-portable.zip",
                  "size": 69206016
                },
                {
                  "name": "checksums.txt",
                  "browser_download_url": "https://github.com/sad-has/Island/releases/download/v1.4.2/checksums.txt",
                  "size": 218
                }
              ]
            }
            """;

        var portableDir = Path.Combine(_tempRoot, "portable");
        Directory.CreateDirectory(portableDir);

        var fddDir = Path.Combine(_tempRoot, "fdd");
        Directory.CreateDirectory(fddDir);
        await File.WriteAllTextAsync(Path.Combine(fddDir, "Island.Core.dll"), "placeholder");

        using var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        using var portableService = new GitHubReleaseUpdateService(
            NullLogger<GitHubReleaseUpdateService>.Instance,
            handler,
            currentVersion: new Version(1, 0, 0),
            installDirectory: portableDir,
            stagingRootDirectory: _tempRoot);

        var portableResult = await portableService.CheckForUpdatesAsync();
        Assert.True(portableResult.IsSuccess);
        Assert.True(portableResult.IsUpdateAvailable);
        Assert.True(portableResult.IsPortableDeployment);
        Assert.True(portableResult.CanInstallInPlace);
        Assert.Equal("ISLAND-v1.4.2-win-x64-portable.zip", portableResult.PackageAssetName);
        Assert.NotNull(portableResult.ChecksumsDownloadUrl);

        using var fddService = new GitHubReleaseUpdateService(
            NullLogger<GitHubReleaseUpdateService>.Instance,
            handler,
            currentVersion: new Version(1, 0, 0),
            installDirectory: fddDir,
            stagingRootDirectory: _tempRoot);

        var fddResult = await fddService.CheckForUpdatesAsync();
        Assert.False(fddResult.IsPortableDeployment);
        Assert.Equal("ISLAND-v1.4.2-win-x64-framework-dependent.zip", fddResult.PackageAssetName);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_HandlesMissingReleaseAndSourceBuildCleanly()
    {
        var sourceDir = Path.Combine(_tempRoot, "src", "Island.App", "bin", "Release");
        Directory.CreateDirectory(sourceDir);

        using var notFoundHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var service = new GitHubReleaseUpdateService(
            NullLogger<GitHubReleaseUpdateService>.Instance,
            notFoundHandler,
            currentVersion: new Version(1, 0, 0),
            installDirectory: sourceDir,
            stagingRootDirectory: _tempRoot);

        Assert.False(service.CanInstallInPlace);
        var res = await service.CheckForUpdatesAsync();
        Assert.True(res.IsSuccess);
        Assert.False(res.IsUpdateAvailable);
    }

    [Fact]
    public async Task DownloadAndInstallAsync_VerifiesSha256StagesZipAndRejectsTamperedChecksumOrZipSlip()
    {
        var installDir = Path.Combine(_tempRoot, "install");
        Directory.CreateDirectory(installDir);

        // Build a clean update ZIP containing ISLAND.exe
        var validZipBytes = CreateZipBytes(("ISLAND.exe", "updated-binary-payload"));
        var validHash = Convert.ToHexString(SHA256.HashData(validZipBytes)).ToLowerInvariant();
        var validChecksumsText = $"{validHash}  ISLAND-v1.2.0-win-x64-portable.zip\n";

        var zipSlipBytes = CreateZipBytes(("../../escaped.txt", "malicious"), ("ISLAND.exe", "exe"));
        var zipSlipHash = Convert.ToHexString(SHA256.HashData(zipSlipBytes)).ToLowerInvariant();
        var zipSlipChecksumsText = $"{zipSlipHash}  ISLAND-v1.2.0-win-x64-portable.zip\n";

        var mode = "valid";
        using var handler = new StubHttpMessageHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.EndsWith("checksums.txt", StringComparison.OrdinalIgnoreCase))
            {
                var body = mode switch
                {
                    "tampered" => new string('0', 64) + "  ISLAND-v1.2.0-win-x64-portable.zip\n",
                    "zipslip" => zipSlipChecksumsText,
                    _ => validChecksumsText
                };
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "text/plain")
                };
            }

            var bytes = mode == "zipslip" ? zipSlipBytes : validZipBytes;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(bytes)
            };
        });

        var launchedScripts = new List<string>();
        var shutdownCount = 0;

        using var service = new GitHubReleaseUpdateService(
            NullLogger<GitHubReleaseUpdateService>.Instance,
            handler,
            currentVersion: new Version(1, 0, 0),
            installDirectory: installDir,
            stagingRootDirectory: _tempRoot,
            requestShutdown: () => shutdownCount++,
            updaterLauncher: scriptPath =>
            {
                launchedScripts.Add(scriptPath);
                return System.Diagnostics.Process.GetCurrentProcess();
            });

        var update = new Island.Core.Models.AppUpdateCheckResult
        {
            IsSuccess = true,
            IsUpdateAvailable = true,
            CurrentVersion = new Version(1, 0, 0),
            LatestVersion = new Version(1, 2, 0),
            LatestTag = "v1.2.0",
            PackageAssetName = "ISLAND-v1.2.0-win-x64-portable.zip",
            PackageDownloadUrl = "https://github.com/sad-has/Island/releases/download/v1.2.0/ISLAND-v1.2.0-win-x64-portable.zip",
            PackageSizeBytes = validZipBytes.Length,
            ChecksumsDownloadUrl = "https://github.com/sad-has/Island/releases/download/v1.2.0/checksums.txt",
            IsPortableDeployment = true,
            CanInstallInPlace = true
        };

        // 1. Tampered hash must fail cleanly without launching updater or shutting down
        mode = "tampered";
        var tamperedOutcome = await service.DownloadAndInstallAsync(update);
        Assert.False(tamperedOutcome.IsLaunched);
        Assert.Empty(launchedScripts);
        Assert.Equal(0, shutdownCount);

        // 2. Zip-Slip path traversal must fail cleanly without writing outside staging folder
        mode = "zipslip";
        var zipSlipOutcome = await service.DownloadAndInstallAsync(update);
        Assert.False(zipSlipOutcome.IsLaunched);
        Assert.Empty(launchedScripts);
        Assert.False(File.Exists(Path.Combine(_tempRoot, "escaped.txt")));

        // 3. Valid ZIP + SHA-256 stages apply-update.ps1, triggers launcher, and requests clean shutdown
        mode = "valid";
        var validOutcome = await service.DownloadAndInstallAsync(update);
        Assert.True(validOutcome.IsLaunched, validOutcome.ErrorMessage);
        Assert.Single(launchedScripts);
        Assert.True(File.Exists(launchedScripts[0]));
        Assert.Equal(1, shutdownCount);

        var scriptContent = await File.ReadAllTextAsync(launchedScripts[0]);
        Assert.Contains("Copy-Item", scriptContent);
        Assert.Contains(installDir, scriptContent);
    }

    private static byte[] CreateZipBytes(params (string EntryName, string Content)[] entries)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                writer.Write(content);
            }
        }

        return ms.ToArray();
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            try { Directory.Delete(_tempRoot, recursive: true); } catch { }
        }
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
