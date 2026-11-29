using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// "Show version in title" (a panel's Settings, shared with its clones, on by default): the panel's title bar shows the
  /// MDSHO version after the title, for example "MDSHO v1.5.1".
  /// </summary>
  public class ShowVersionInTitleTests {

    [Fact]
    public void The_version_text_has_three_parts_after_a_v_or_four_for_a_test_build() {
      string version = DesktopWindowViewModel.VersionText;
      if (version.Length > 0) {
        Assert.Matches(@"^v\d+\.\d+\.\d+(\.\d+)?$", version);
      }
      Assert.Equal("1.5.1", DesktopWindowViewModel.VersionForTitle(new System.Version(1, 5, 1, 0)));
      Assert.Equal("1.5.1.7", DesktopWindowViewModel.VersionForTitle(new System.Version(1, 5, 1, 7)));
      Assert.Null(DesktopWindowViewModel.VersionForTitle(null));
    }

    [Fact]
    public void The_title_shows_the_version_while_the_setting_is_on() {
      using (TempDb db = new TempDb()) {
        DesktopWindowViewModel w = new AppViewModel().AddWindow("TEST", 100, 100);
        w.Appearance.Title = "Work";
        Assert.True(w.Appearance.ShowVersionInTitle);
        Assert.StartsWith("Work", w.TitleDisplay);
        if (DesktopWindowViewModel.VersionText.Length > 0) {
          Assert.EndsWith(" " + DesktopWindowViewModel.VersionText, w.TitleDisplay);
        }
        w.Appearance.ShowVersionInTitle = false;
        Assert.StartsWith("Work", w.TitleDisplay);
        if (DesktopWindowViewModel.VersionText.Length > 0) {
          Assert.DoesNotContain(DesktopWindowViewModel.VersionText, w.TitleDisplay);
        }
      }
    }

    [Fact]
    public void Turning_it_off_refreshes_the_title_and_is_saved_once_for_the_panel_and_its_clones() {
      using (TempDb db = new TempDb()) {
        AppViewModel app = new AppViewModel();
        DesktopWindowViewModel w = app.AddWindow("TEST", 100, 100);
        w.CloneWindow("TEST", 5, 5);
        DesktopWindowViewModel clone = w.Clones.Single();
        Assert.Same(w.Appearance, clone.Appearance);
        List<string> raised = new List<string>();
        w.PropertyChanged += (s, e) => raised.Add(e.PropertyName);
        clone.Appearance.ShowVersionInTitle = false;
        Assert.Contains(nameof(w.TitleDisplay), raised);
        Assert.False(MDSHO.Data.LookSettings.ShowVersionInTitle); // an app setting from database version 29
        // Read back as it starts next time.
        DesktopWindowViewModel reloaded = ViewModelFactory.WindowToViewModel(app, MDSHO.Data.DataStore.Windows.Get(w.ID));
        Assert.False(reloaded.Appearance.ShowVersionInTitle);
      }
    }

    [Fact]
    public void Settings_has_the_checkbox_below_single_click_to_open_and_it_takes_effect_at_once() {
      using (TempDb db = new TempDb()) {
        WpfAppHost.Run(() => {
          DesktopWindowViewModel w = new AppViewModel().AddWindow("TEST", 100, 100);
          SettingsWindow settings = new SettingsWindow(w) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
          settings.Show();
          try {
            WpfAppHost.Pump();
            CheckBox single = (CheckBox)settings.FindName("CheckSingleClickToOpen");
            CheckBox version = Assert.IsType<CheckBox>(settings.FindName("CheckShowVersionInTitle"));
            Assert.Equal("Show version in title", version.Content);
            // Its description is in the (i) after it.
            Assert.Contains("MDSHO version", Assert.IsType<TextBlock>(((TextBlock)settings.FindName("InfoShowVersionInTitle")).ToolTip).Text);
            StackPanel page = (StackPanel)settings.FindName("PageGeneral");
            Assert.True(page.Children.IndexOf((UIElement)single.Parent) + 1 == page.Children.IndexOf((UIElement)version.Parent));
            Assert.True(version.IsChecked);
            version.IsChecked = false;
            WpfAppHost.Pump();
            Assert.False(w.Appearance.ShowVersionInTitle);
          } finally {
            settings.Close();
            WpfAppHost.Pump();
          }
          // No Apply: closing keeps it.
          Assert.False(w.Appearance.ShowVersionInTitle);
        });
      }
    }
  }
}
