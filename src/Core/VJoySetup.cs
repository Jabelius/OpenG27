using System.Diagnostics;
using System.Text;

namespace OpenG27FFB.Core;

/// <summary>Outcome bucket for <see cref="VJoySetup.RunSetupAsync"/>.</summary>
public enum VJoySetupStatus
{
    /// <summary>vJoy was already installed and configured before/after the run.</summary>
    AlreadyReady,

    /// <summary>vJoy is installed and device 1 was (best-effort) configured.</summary>
    InstalledAndConfigured,

    /// <summary>vJoy is installed but vJoyConfig.exe could not be found to configure device 1.</summary>
    InstalledNotConfigured,

    /// <summary>The installer could not be downloaded; the release page was opened instead.</summary>
    DownloadFailed,

    /// <summary>The user declined the UAC elevation prompt.</summary>
    Cancelled,

    /// <summary>Setup failed for some other reason (see <see cref="SetupResult.Message"/>).</summary>
    Failed
}

/// <summary>Result of a <see cref="VJoySetup.RunSetupAsync"/> run.</summary>
public sealed record SetupResult(bool Success, VJoySetupStatus Status, string Message);

/// <summary>
/// Automates installing and configuring vJoy so the user never has to
/// manually run the installer or open vJoyConf. Downloads the signed
/// installer, then runs the silent install and device configuration in a
/// single elevated step (one UAC prompt) via a generated .cmd file.
/// </summary>
public static class VJoySetup
{
    /// <summary>vJoy release version this helper targets.</summary>
    public const string InstallerVersion = "2.2.2.0";

    /// <summary>File name of the signed (EV + Microsoft attestation, HVCI-safe) installer.</summary>
    public const string InstallerFileName = "vJoySetup_v2.2.2.0_Win10_Win11.exe";

    /// <summary>Download URL for the signed installer.</summary>
    public const string InstallerUrl =
        "https://github.com/BrunnerInnovation/vJoy/releases/download/v2.2.2.0/vJoySetup_v2.2.2.0_Win10_Win11.exe";

    /// <summary>GitHub release page, opened as a fallback if the automatic download fails.</summary>
    public const string ReleasePageUrl = "https://github.com/BrunnerInnovation/vJoy/releases/tag/v2.2.2.0";

    /// <summary>The installer is NSIS-based, so a silent install just needs this flag.</summary>
    public const string SilentInstallArgs = "/S";

    /// <summary>Default vJoy install directory used to detect presence.</summary>
    public const string InstallDir = @"C:\Program Files\vJoy";

    /// <summary>Registry key of the vJoy kernel driver service (present once the driver is installed).</summary>
    public const string DriverServiceRegistryKey = @"SYSTEM\CurrentControlSet\Services\vjoy";

    /// <summary>
    /// Candidate locations for vJoyConfig.exe, in preference order (x64 build first).
    /// </summary>
    public static readonly IReadOnlyList<string> VJoyConfigPathCandidates = new[]
    {
        @"C:\Program Files\vJoy\x64\vJoyConfig.exe",
        @"C:\Program Files\vJoy\vJoyConfig.exe"
    };

    /// <summary>
    /// Arguments configuring vJoy device 1 with 4 axes
    /// (steering/throttle/brake/clutch), 16 buttons, and force-feedback
    /// enabled. Note: <c>-f</c> means "force (re)create the device"; the flag
    /// that actually enables force feedback is <c>-e all</c> (enable all FFB
    /// effects) — without it the device is a plain non-FFB controller and
    /// games that require a force-feedback wheel will ignore it.
    /// </summary>
    public const string VJoyConfigArgs = "1 -f -a X Y Z Rx -b 16 -e all";

    /// <summary>
    /// Returns the first path in <paramref name="candidates"/> for which
    /// <paramref name="exists"/> returns true, or null if none exist. The
    /// existence check is injected so this is testable without touching disk.
    /// </summary>
    public static string? PickFirstExistingPath(IEnumerable<string> candidates, Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(exists);

        foreach (string candidate in candidates)
        {
            if (exists(candidate))
                return candidate;
        }

        return null;
    }

    /// <summary>
    /// Locates vJoyConfig.exe among <see cref="VJoyConfigPathCandidates"/>.
    /// </summary>
    public static string? FindVJoyConfigPath(Func<string, bool>? exists = null)
        => PickFirstExistingPath(VJoyConfigPathCandidates, exists ?? File.Exists);

    /// <summary>
    /// Detects whether vJoy is installed by checking the default install
    /// directory and/or the kernel driver service registry key. Both probes
    /// are injectable so this can be unit tested without touching the real
    /// machine state.
    /// </summary>
    public static bool IsInstalled(Func<string, bool>? directoryExists = null, Func<bool>? driverServiceRegistered = null)
    {
        directoryExists ??= Directory.Exists;
        driverServiceRegistered ??= DefaultDriverServiceRegistered;

        return directoryExists(InstallDir) || driverServiceRegistered();
    }

    private static bool DefaultDriverServiceRegistered()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(DriverServiceRegistryKey);
            return key is not null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Downloads (if needed), installs, and configures vJoy in one elevated
    /// step so the user only ever sees a single UAC prompt. Never throws —
    /// all failure paths are reported via <paramref name="log"/> and the
    /// returned <see cref="SetupResult"/>.
    /// </summary>
    public static async Task<SetupResult> RunSetupAsync(IProgress<string> log, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(log);

        bool alreadyInstalled = IsInstalled();
        string? installerPath = null;

        if (alreadyInstalled)
        {
            log.Report("vJoy is already installed — skipping download and install.");
        }
        else
        {
            log.Report($"Downloading {InstallerFileName}...");
            try
            {
                installerPath = await DownloadInstallerAsync(log, ct).ConfigureAwait(false);
                log.Report($"Downloaded to {installerPath}.");
            }
            catch (Exception ex)
            {
                log.Report($"Download failed: {ex.Message}");
                TryOpenReleasePage(log);
                return new SetupResult(
                    false,
                    VJoySetupStatus.DownloadFailed,
                    $"Could not download the vJoy installer automatically. Opened {ReleasePageUrl} — " +
                    $"please download and run '{InstallerFileName}' yourself, then click Set up vJoy again to configure device 1.");
            }
        }

        string cmdPath = WriteElevatedScript(installerPath, alreadyInstalled);
        try
        {
            log.Report("Requesting administrator elevation (one UAC prompt for install + configure)...");

            var psi = new ProcessStartInfo
            {
                FileName = cmdPath,
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Minimized
            };

            using var process = Process.Start(psi);
            if (process is null)
            {
                return new SetupResult(false, VJoySetupStatus.Failed, "Failed to start the elevated setup process.");
            }

            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            log.Report($"Elevated setup step finished (exit code {process.ExitCode}).");
        }
        catch (System.ComponentModel.Win32Exception win32Ex) when (win32Ex.NativeErrorCode == 1223)
        {
            log.Report("The administrator (UAC) prompt was declined.");
            return new SetupResult(false, VJoySetupStatus.Cancelled, "Setup cancelled — the administrator prompt was declined.");
        }
        catch (Exception ex)
        {
            log.Report($"Elevated setup step failed: {ex.Message}");
            return new SetupResult(false, VJoySetupStatus.Failed, $"Setup failed: {ex.Message}");
        }
        finally
        {
            TryDeleteFile(cmdPath);
            if (installerPath is not null)
                TryDeleteFile(installerPath);
        }

        bool nowInstalled = IsInstalled();
        if (!nowInstalled)
        {
            return new SetupResult(
                false,
                VJoySetupStatus.Failed,
                "vJoy does not appear to be installed after setup. Please try again, or install manually from " +
                $"{ReleasePageUrl}.");
        }

        string? configPath = FindVJoyConfigPath();
        if (configPath is null)
        {
            return new SetupResult(
                true,
                VJoySetupStatus.InstalledNotConfigured,
                "vJoy is installed, but vJoyConfig.exe was not found to auto-configure device 1. Run manually as " +
                $"administrator: \"<vJoy install dir>\\x64\\vJoyConfig.exe\" {VJoyConfigArgs}");
        }

        log.Report("vJoy installed and device 1 configured (force feedback + 4 axes + 16 buttons).");
        return new SetupResult(
            true,
            alreadyInstalled ? VJoySetupStatus.AlreadyReady : VJoySetupStatus.InstalledAndConfigured,
            "vJoy installed and configured successfully.");
    }

    private static async Task<string> DownloadInstallerAsync(IProgress<string> log, CancellationToken ct)
    {
        string tempPath = Path.Combine(Path.GetTempPath(), InstallerFileName);

        using var http = new HttpClient();
        using var response = await http.GetAsync(InstallerUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        long? total = response.Content.Headers.ContentLength;
        await using var httpStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None);

        var buffer = new byte[81920];
        long readTotal = 0;
        int lastReportedPct = -1;
        int read;
        while ((read = await httpStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            readTotal += read;

            if (total is > 0)
            {
                int pct = (int)(readTotal * 100 / total.Value);
                if (pct != lastReportedPct)
                {
                    lastReportedPct = pct;
                    log.Report($"Downloading... {pct}%");
                }
            }
        }

        return tempPath;
    }

    /// <summary>
    /// Writes a temp .cmd that runs the silent install (if needed) followed
    /// by the vJoyConfig call, so both steps happen under a single elevation.
    /// </summary>
    private static string WriteElevatedScript(string? installerPath, bool alreadyInstalled)
    {
        string cmdPath = Path.Combine(Path.GetTempPath(), $"vjoy-setup-{Guid.NewGuid():N}.cmd");

        var sb = new StringBuilder();
        sb.AppendLine("@echo off");

        if (!alreadyInstalled && installerPath is not null)
        {
            sb.AppendLine($"start /wait \"\" \"{installerPath}\" {SilentInstallArgs}");
        }

        foreach (string candidate in VJoyConfigPathCandidates)
        {
            sb.AppendLine($"if exist \"{candidate}\" \"{candidate}\" {VJoyConfigArgs}");
        }

        File.WriteAllText(cmdPath, sb.ToString());
        return cmdPath;
    }

    private static void TryOpenReleasePage(IProgress<string> log)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = ReleasePageUrl, UseShellExecute = true });
            log.Report($"Opened {ReleasePageUrl} in your browser.");
        }
        catch (Exception ex)
        {
            log.Report($"Could not open the browser automatically ({ex.Message}). Please visit {ReleasePageUrl} manually.");
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup only.
        }
    }
}
