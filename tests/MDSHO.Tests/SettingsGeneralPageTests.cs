using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The General page, first in the list: groups with a grey label above them like Appearance's Icons (Panels, Screens,
  /// Text history, Bring all panels to front). An (i) only where the label can't say it all.
  /// </summary>
  public class SettingsGeneralPageTests {

    private static void WithSettings(Action<SettingsWindow> check) {
      using (TempDb db = new TempDb()) {
        WpfAppHost.Run(() => {
          DesktopWindowViewModel w = new AppViewModel().AddWindow("TEST", 100, 100);
          SettingsWindow settings = new SettingsWindow(w) {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
            ShowInTaskbar = false
          };
          settings.Show();
          try {
            WpfAppHost.Pump();
            settings.ShowPage("General");
            WpfAppHost.Pump();
            check(settings);
          } finally {
            settings.Close();
            WpfAppHost.Pump();
          }
        });
      }
    }

    private static T Named<T>(FrameworkElement root, string name) where T : class {
      return Assert.IsAssignableFrom<T>(root.FindName(name));
    }

    private static double Top(Window window, string name) {
      return Named<FrameworkElement>(window, name).TranslatePoint(new Point(0, 0), window).Y;
    }

    [Fact]
    public void General_has_the_four_groups_in_order_each_under_a_grey_label() {
      WithSettings(window => {
        string[] order = { "TextPanelsLabel", "CheckSingleClickToOpen", "CheckShowVersionInTitle", "TextScreensLabel", "CheckRememberScreenSetups",
          "TextTextHistoryLabel", "ComboTextHistoryKeep", "TextShortcutLabel", "ButtonShortcutBox" };
        for (int i = 1; i < order.Length; i++) {
          Assert.True(Top(window, order[i - 1]) < Top(window, order[i]), order[i - 1] + " is above " + order[i]);
        }
        Assert.Equal("Panels", Named<TextBlock>(window, "TextPanelsLabel").Text);
        Assert.Equal("Screens", Named<TextBlock>(window, "TextScreensLabel").Text);
        Assert.Equal("Text history: earlier versions to keep of each note, snippet and comment", Named<TextBlock>(window, "TextTextHistoryLabel").Text);
        Assert.Equal("Bring all panels to front", Named<TextBlock>(window, "TextShortcutLabel").Text);
        // The same look as Appearance's Icons: the first group right under the page name, the others 14 px under the control before.
        Assert.Same(window.FindResource("StyleFirstLabel"), ((FrameworkElement)Named<TextBlock>(window, "TextPanelsLabel").Parent).Style);
        foreach (string label in new[] { "TextScreensLabel", "TextTextHistoryLabel", "TextShortcutLabel" }) {
          Assert.Same(window.FindResource("StyleFieldLabel"), ((FrameworkElement)Named<TextBlock>(window, label).Parent).Style);
        }
        object grey = window.FindResource("Theme.TextSecondary");
        foreach (string label in new[] { "TextPanelsLabel", "TextScreensLabel", "TextTextHistoryLabel", "TextShortcutLabel" }) {
          Assert.Equal(((System.Windows.Media.SolidColorBrush)grey).Color, ((System.Windows.Media.SolidColorBrush)Named<TextBlock>(window, label).Foreground).Color);
        }
      });
    }

    [Fact]
    public void The_Panels_checkboxes_say_what_they_do_and_have_no_info_icon() {
      WithSettings(window => {
        CheckBox single = Named<CheckBox>(window, "CheckSingleClickToOpen");
        CheckBox version = Named<CheckBox>(window, "CheckShowVersionInTitle");
        Assert.Equal("Open buttons with one click instead of two", single.Content);
        Assert.Equal("Show app version in title", version.Content);
        Assert.Null(window.FindName("InfoSingleClickToOpen"));
        Assert.Null(window.FindName("InfoShowVersionInTitle"));
        // Nothing beside them.
        StackPanel page = Named<StackPanel>(window, "PageGeneral");
        Assert.Same(page, single.Parent);
        Assert.Same(page, version.Parent);
      });
    }

    [Fact]
    public void The_info_icons_left_are_Screens_Text_history_and_the_shortcut() {
      WithSettings(window => {
        CheckBox remember = Named<CheckBox>(window, "CheckRememberScreenSetups");
        Assert.Equal("Remember panel places for each screen setup", remember.Content);
        Assert.Same(remember.Parent, Named<TextBlock>(window, "InfoScreenSetups").Parent);
        Assert.Same(Named<TextBlock>(window, "TextTextHistoryLabel").Parent, Named<TextBlock>(window, "InfoTextHistory").Parent);
        Assert.Contains("0 turns it off", Assert.IsType<TextBlock>(Named<TextBlock>(window, "InfoTextHistory").ToolTip).Text);
        Assert.Same(Named<TextBlock>(window, "TextShortcutLabel").Parent, Named<TextBlock>(window, "InfoShortcut").Parent);
        Assert.Equal("Bring all panels to front shortcut", System.Windows.Automation.AutomationProperties.GetName(Named<Button>(window, "ButtonShortcutBox")));
        // The shortcut box with Default and Off on one line, as before.
        double Middle(string name) => Top(window, name) + Named<FrameworkElement>(window, name).ActualHeight / 2;
        Assert.Equal(Middle("ButtonShortcutBox"), Middle("ButtonShortcutDefault"), 0);
        Assert.Equal(Middle("ButtonShortcutBox"), Middle("ButtonShortcutOff"), 0);
      });
    }

    [Fact]
    public void Appearance_has_no_info_icons() {
      WithSettings(window => {
        Assert.Null(window.FindName("InfoIcons"));
        Assert.Null(window.FindName("InfoWindowTheme"));
        foreach (string label in new[] { "TextIconsLabel", "TextWindowThemeLabel" }) {
          Assert.Single(((Panel)Named<TextBlock>(window, label).Parent).Children);
        }
      });
    }
  }
}
