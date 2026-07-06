using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class VJoySetupTests
{
    [Fact]
    public void InstallerFileName_matches_installer_url()
    {
        Assert.Equal("vJoySetup_v2.2.2.0_Win10_Win11.exe", VJoySetup.InstallerFileName);
        Assert.EndsWith(VJoySetup.InstallerFileName, VJoySetup.InstallerUrl);
    }

    [Fact]
    public void InstallerUrl_points_at_the_signed_2_2_2_0_github_release()
    {
        Assert.Equal(
            "https://github.com/BrunnerInnovation/vJoy/releases/download/v2.2.2.0/vJoySetup_v2.2.2.0_Win10_Win11.exe",
            VJoySetup.InstallerUrl);
    }

    [Fact]
    public void ReleasePageUrl_points_at_the_2_2_2_0_release_tag()
    {
        Assert.Equal("https://github.com/BrunnerInnovation/vJoy/releases/tag/v2.2.2.0", VJoySetup.ReleasePageUrl);
    }

    [Fact]
    public void SilentInstallArgs_is_the_NSIS_silent_flag()
    {
        Assert.Equal("/S", VJoySetup.SilentInstallArgs);
    }

    [Fact]
    public void VJoyConfigArgs_configures_device_1_with_ffb_four_axes_and_16_buttons()
    {
        // -f = force (re)create; -e all = enable force feedback (the flag that
        // actually makes the device an FFB wheel).
        Assert.Equal("1 -f -a X Y Z Rx -b 16 -e all", VJoySetup.VJoyConfigArgs);
    }

    [Fact]
    public void VJoyConfigPathCandidates_tries_x64_before_the_x86_fallback()
    {
        Assert.Equal(
            new[]
            {
                @"C:\Program Files\vJoy\x64\vJoyConfig.exe",
                @"C:\Program Files\vJoy\vJoyConfig.exe"
            },
            VJoySetup.VJoyConfigPathCandidates);
    }

    [Fact]
    public void PickFirstExistingPath_returns_first_candidate_that_exists()
    {
        var candidates = new[] { @"C:\a\vJoyConfig.exe", @"C:\b\vJoyConfig.exe" };

        string? result = VJoySetup.PickFirstExistingPath(candidates, p => p == @"C:\b\vJoyConfig.exe");

        Assert.Equal(@"C:\b\vJoyConfig.exe", result);
    }

    [Fact]
    public void PickFirstExistingPath_prefers_earlier_candidate_when_both_exist()
    {
        var candidates = new[] { @"C:\a\vJoyConfig.exe", @"C:\b\vJoyConfig.exe" };

        string? result = VJoySetup.PickFirstExistingPath(candidates, _ => true);

        Assert.Equal(@"C:\a\vJoyConfig.exe", result);
    }

    [Fact]
    public void PickFirstExistingPath_returns_null_when_none_exist()
    {
        var candidates = new[] { @"C:\a\vJoyConfig.exe", @"C:\b\vJoyConfig.exe" };

        string? result = VJoySetup.PickFirstExistingPath(candidates, _ => false);

        Assert.Null(result);
    }

    [Fact]
    public void FindVJoyConfigPath_uses_injected_exists_predicate()
    {
        string? result = VJoySetup.FindVJoyConfigPath(p => p == @"C:\Program Files\vJoy\vJoyConfig.exe");

        Assert.Equal(@"C:\Program Files\vJoy\vJoyConfig.exe", result);
    }

    [Fact]
    public void FindVJoyConfigPath_returns_null_when_nothing_exists()
    {
        Assert.Null(VJoySetup.FindVJoyConfigPath(_ => false));
    }

    [Fact]
    public void IsInstalled_true_when_install_directory_exists()
    {
        bool result = VJoySetup.IsInstalled(
            directoryExists: path => path == VJoySetup.InstallDir,
            driverServiceRegistered: () => false);

        Assert.True(result);
    }

    [Fact]
    public void IsInstalled_true_when_driver_service_is_registered_even_without_the_install_dir()
    {
        bool result = VJoySetup.IsInstalled(
            directoryExists: _ => false,
            driverServiceRegistered: () => true);

        Assert.True(result);
    }

    [Fact]
    public void IsInstalled_false_when_neither_probe_finds_anything()
    {
        bool result = VJoySetup.IsInstalled(
            directoryExists: _ => false,
            driverServiceRegistered: () => false);

        Assert.False(result);
    }
}
