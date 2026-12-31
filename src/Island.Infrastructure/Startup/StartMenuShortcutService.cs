using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Island.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace Island.Infrastructure.Startup;

/// <summary>
/// Manages ISLAND's user-scoped Windows Start Menu Programs shortcut so the app can be launched from Start Search.
/// </summary>
public sealed class StartMenuShortcutService : IStartMenuShortcutService
{
    private const string ShortcutFileName = "ISLAND.lnk";
    private const string ShortcutDescription = "ISLAND — A smarter space on your desktop";

    private readonly ILogger<StartMenuShortcutService> _logger;
    private readonly Func<string?> _targetPathResolver;

    public string ShortcutPath { get; }

    public bool IsEnabled => File.Exists(ShortcutPath);

    public StartMenuShortcutService(
        ILogger<StartMenuShortcutService> logger,
        string? shortcutPath = null,
        Func<string?>? targetPathResolver = null)
    {
        _logger = logger;
        _targetPathResolver = targetPathResolver ?? ResolveExecutablePath;

        if (!string.IsNullOrWhiteSpace(shortcutPath))
        {
            ShortcutPath = shortcutPath;
        }
        else
        {
            var programsDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            ShortcutPath = Path.Combine(programsDir, ShortcutFileName);
        }
    }

    public (bool Success, string? ErrorMessage) SetEnabled(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                if (File.Exists(ShortcutPath))
                {
                    File.Delete(ShortcutPath);
                }

                return (true, null);
            }

            var targetPath = _targetPathResolver();
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                return (false, "Unable to locate ISLAND executable path for Start Menu shortcut.");
            }

            var parentDir = Path.GetDirectoryName(ShortcutPath);
            if (!string.IsNullOrWhiteSpace(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            var workingDir = Path.GetDirectoryName(targetPath) ?? Environment.CurrentDirectory;
            CreateShellShortcut(ShortcutPath, targetPath, workingDir, ShortcutDescription);
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to update Windows Start Menu shortcut at {ShortcutPath}.", ShortcutPath);
            return (false, ex.Message);
        }
    }

    public static string? ResolveExecutablePath()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath) &&
            !processPath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return processPath;
        }

        var entryDll = Environment.GetCommandLineArgs().FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(entryDll) && entryDll.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            var apphostExe = Path.ChangeExtension(entryDll, ".exe");
            if (File.Exists(apphostExe))
            {
                return apphostExe;
            }
        }

        var candidate = Path.Combine(AppContext.BaseDirectory, "ISLAND.exe");
        return File.Exists(candidate) ? candidate : processPath;
    }

    private static readonly Guid ShellLinkClsid = new("00021401-0000-0000-C000-000000000046");

    private static void CreateShellShortcut(string shortcutPath, string targetPath, string workingDirectory, string description)
    {
        var shellLinkType = Type.GetTypeFromCLSID(ShellLinkClsid)
            ?? throw new InvalidOperationException("Windows ShellLink COM class is unavailable.");
        var instance = Activator.CreateInstance(shellLinkType)
            ?? throw new InvalidOperationException("Failed to instantiate Windows ShellLink.");
        var link = (IShellLinkW)instance;
        try
        {
            Marshal.ThrowExceptionForHR(link.SetPath(targetPath));
            Marshal.ThrowExceptionForHR(link.SetWorkingDirectory(workingDirectory));
            Marshal.ThrowExceptionForHR(link.SetDescription(description));
            Marshal.ThrowExceptionForHR(link.SetIconLocation(targetPath, 0));

            var persistFile = (IPersistFile)link;
            persistFile.Save(shortcutPath, fRemember: true);
        }
        finally
        {
            if (Marshal.IsComObject(instance))
            {
                Marshal.ReleaseComObject(instance);
            }
        }
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        [PreserveSig]
        int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, nint pfd, int fFlags);

        [PreserveSig]
        int GetIDList(out nint ppidl);

        [PreserveSig]
        int SetIDList(nint pidl);

        [PreserveSig]
        int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);

        [PreserveSig]
        int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);

        [PreserveSig]
        int GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);

        [PreserveSig]
        int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);

        [PreserveSig]
        int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);

        [PreserveSig]
        int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);

        [PreserveSig]
        int GetHotkey(out short pwHotkey);

        [PreserveSig]
        int SetHotkey(short wHotkey);

        [PreserveSig]
        int GetShowCmd(out int piShowCmd);

        [PreserveSig]
        int SetShowCmd(int iShowCmd);

        [PreserveSig]
        int GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);

        [PreserveSig]
        int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);

        [PreserveSig]
        int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);

        [PreserveSig]
        int Resolve(nint hwnd, int fFlags);

        [PreserveSig]
        int SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
