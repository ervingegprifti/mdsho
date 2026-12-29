using System;
using System.Collections.Generic;
using System.Diagnostics;
using MDSHO.Common;
using MDSHO.Infrastructure;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Buttons that point into Linux (WSL). MDSHO never looks at such a path on its own: on a PC without WSL Windows would
  /// open a window that offers to install it, and with WSL it would start the Linux system.
  /// </summary>
  public class WslPathTests : IDisposable {
    private const string Home = @"\\wsl.localhost\Ubuntu-24.04\home";
    private readonly Func<string, bool> oldExists = ShortcutViewModel.DirectoryExists;
    private readonly Func<string, bool> oldFileExists = ShortcutViewModel.FileExists;
    private readonly Func<string, bool> oldSlow = ShortcutViewModel.IsSlowPath;
    private readonly Func<string, bool> oldInstalled = ShortcutViewModel.WslDistroInstalled;
    private readonly Action<Action> oldRunner = ShortcutViewModel.BackgroundRunner;
    private readonly Action<ProcessStartInfo> oldStarter = ShortcutViewModel.ProcessStarter;
    private readonly Action<string, string, string> oldError = Dialogs.ShowError;
    private readonly List<string> touched = new List<string>();
    private readonly List<string> asked = new List<string>();
    private readonly List<string> errors = new List<string>();
    private int started;

    public WslPathTests() {
      ShortcutViewModel.DirectoryExists = p => { touched.Add(p); return false; };
      ShortcutViewModel.FileExists = p => { touched.Add(p); return false; };
      ShortcutViewModel.IsSlowPath = p => { touched.Add(p); return true; };
      ShortcutViewModel.BackgroundRunner = a => a();
      ShortcutViewModel.ProcessStarter = psi => started++;
      Dialogs.ShowError = (caption, error, detail) => errors.Add(caption + "|" + error + "|" + detail);
    }
    public void Dispose() {
      ShortcutViewModel.DirectoryExists = oldExists;
      ShortcutViewModel.FileExists = oldFileExists;
      ShortcutViewModel.IsSlowPath = oldSlow;
      ShortcutViewModel.WslDistroInstalled = oldInstalled;
      ShortcutViewModel.BackgroundRunner = oldRunner;
      ShortcutViewModel.ProcessStarter = oldStarter;
      Dialogs.ShowError = oldError;
    }

    private static ShortcutViewModel Make(string target) {
      return new ShortcutViewModel(null, null, 1, null, "Linux home", target, ".lnk", "g", false, false, null, false, null, false, "", "");
    }
    private void Installed(bool installed) {
      ShortcutViewModel.WslDistroInstalled = name => { asked.Add(name); return installed; };
    }

    [Theory]
    [InlineData(@"\\wsl.localhost\Ubuntu-24.04\home", "Ubuntu-24.04")]
    [InlineData(@"\\wsl.localhost\Ubuntu-24.04", "Ubuntu-24.04")]
    [InlineData(@"\\WSL.LocalHost\Debian\", "Debian")]
    [InlineData(@"\\wsl$\Ubuntu\home\tester", "Ubuntu")]
    [InlineData(@"\\WSL$\Ubuntu", "Ubuntu")]
    [InlineData(@"\\wsl.localhost", "")]
    [InlineData(@"\\wsl$\", "")]
    [InlineData("//wsl.localhost/Ubuntu/home", "Ubuntu")]
    [InlineData(@"\\?\UNC\wsl.localhost\Ubuntu\home", "Ubuntu")]
    [InlineData(@"\\?\unc\wsl$\Ubuntu", "Ubuntu")]
    [InlineData(@"\\.\UNC\wsl.localhost\Ubuntu", "Ubuntu")]
    [InlineData("//?/UNC/wsl.localhost/Ubuntu", "Ubuntu")]
    [InlineData("file://wsl.localhost/Ubuntu/home", "Ubuntu")]
    [InlineData("file://wsl%24/My%20Linux/home", "My Linux")]
    [InlineData("FILE:////wsl.localhost/Ubuntu/home", "Ubuntu")]
    [InlineData(@"  \\wsl.localhost\Ubuntu  ", "Ubuntu")]
    [InlineData("\"\\\\wsl.localhost\\Ubuntu\\home\"", "Ubuntu")]
    public void Paths_into_WSL_are_known_with_their_Linux_name(string path, string distro) {
      Assert.True(WslPath.TryGetDistro(path, out string found));
      Assert.Equal(distro, found);
      Assert.True(WslPath.Is(path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(@"\\")]
    [InlineData(@"\\wsl.localhost.example\share")]
    [InlineData(@"\\wsl\share")]
    [InlineData(@"\\wsl$x\share")]
    [InlineData(@"\\mywsl.localhost\share")]
    [InlineData(@"\\server\wsl.localhost\Ubuntu")]
    [InlineData(@"\\server\wsl$\Ubuntu")]
    [InlineData(@"\wsl.localhost\Ubuntu")]
    [InlineData(@"C:\wsl.localhost\Ubuntu")]
    [InlineData(@"\\?\C:\wsl$\Ubuntu")]
    [InlineData(@"\\?\UNC\server\wsl$")]
    [InlineData("https://wsl.localhost/Ubuntu")]
    [InlineData("file:///C:/wsl.localhost/Ubuntu")]
    [InlineData("wsl.localhost")]
    public void Other_paths_are_not_WSL(string path) {
      Assert.False(WslPath.Is(path));
      Assert.False(WslPath.TryGetDistro(path, out string distro));
      Assert.Equal("", distro);
    }

    [Theory]
    [InlineData(@"\\wsl.localhost\Ubuntu-24.04\home")]
    [InlineData(@"\\wsl$\Ubuntu\home\")]
    [InlineData("//wsl.localhost/Ubuntu")]
    [InlineData("%MDSHO_TEST_WSL%\\home")]
    public void A_WSL_target_is_never_looked_at_when_loaded_or_refreshed(string target) {
      Environment.SetEnvironmentVariable("MDSHO_TEST_WSL", @"\\wsl.localhost\Ubuntu");
      try {
        ShortcutViewModel s = Make(target);
        s.RefreshTargetKind();
        s.RefreshTargetKind();
        Assert.Empty(touched);
        // Not known, so no missing-target icon.
        Assert.Equal(ShortcutTargetKind.File, s.TargetKind);
      } finally {
        Environment.SetEnvironmentVariable("MDSHO_TEST_WSL", null);
      }
    }

    [Fact]
    public void A_target_changed_to_WSL_drops_the_result_of_a_check_still_running() {
      Action pending = null;
      ShortcutViewModel.BackgroundRunner = a => pending = a;
      ShortcutViewModel s = Make(@"\\server\share\gone");
      s.Target = Home;
      pending();
      Assert.Equal(ShortcutTargetKind.File, s.TargetKind);
    }

    [Fact]
    public void Clicking_without_the_Linux_system_shows_a_message_and_opens_nothing() {
      Installed(false);
      Make(Home).RunShortcut(false);
      Assert.Equal(new[] { "Ubuntu-24.04" }, asked);
      Assert.Equal(0, started);
      Assert.Empty(touched);
      Assert.Equal("Linux home|Ubuntu-24.04 is not installed on this PC.|" + ShortcutViewModel.WslNotInstalledDetail, Assert.Single(errors));
    }

    [Fact]
    public void Clicking_the_root_without_WSL_names_WSL() {
      Installed(false);
      Make(@"\\wsl.localhost").RunShortcut(false);
      Assert.Equal(0, started);
      Assert.Contains("|Windows Subsystem for Linux is not installed on this PC.|", Assert.Single(errors));
    }

    [Fact]
    public void Clicking_with_the_Linux_system_opens_the_place() {
      Installed(true);
      Make(Home).RunShortcut(false);
      Assert.Equal(1, started);
      Assert.Empty(errors);
      Assert.Empty(touched);
    }

    [Fact]
    public void A_place_that_is_gone_from_an_installed_Linux_system_is_told_after_the_click() {
      Installed(true);
      ShortcutViewModel.ProcessStarter = psi => throw new System.ComponentModel.Win32Exception(ShortcutViewModel.ErrorCancelled);
      Make(Home).RunShortcut(false);
      Assert.Contains(ShortcutViewModel.TargetNotFoundText, Assert.Single(errors));
    }

    [Fact]
    public void Other_targets_never_ask_for_WSL() {
      Installed(false);
      Make(@"C:\Work").RunShortcut(false);
      Assert.Empty(asked);
      Assert.Equal(1, started);
    }

    [Fact]
    public void Installed_Linux_systems_are_found_by_name_in_any_case() {
      WslDistros distros = new WslDistros(() => new[] { "Ubuntu-24.04", "docker-desktop" });
      Assert.True(distros.IsInstalled("ubuntu-24.04"));
      Assert.False(distros.IsInstalled("Ubuntu"));
      Assert.True(distros.IsInstalled(""));
    }

    [Fact]
    public void Without_WSL_nothing_is_installed_and_a_failed_read_still_lets_a_button_open() {
      WslDistros none = new WslDistros(() => new string[0]);
      Assert.False(none.IsInstalled("Ubuntu"));
      Assert.False(none.IsInstalled(""));
      Assert.True(new WslDistros(() => throw new UnauthorizedAccessException()).IsInstalled("Ubuntu"));
    }

    [Fact]
    public void The_registry_of_this_PC_can_be_read() {
      Assert.False(new WslDistros().IsInstalled("No such Linux " + Guid.NewGuid()));
    }
  }
}
