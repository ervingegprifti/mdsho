using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MDSHO.Common;
using MDSHO.Controls;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>The What's new list: every version from 2.0.0 on, newest first, with a link to the older ones on GitHub. Modal, like About; only one is open at a time.</summary>
  public partial class AllUpdatesWindow : Window {
    /// <summary>Shows the window. Tests replace it so no window opens.</summary>
    public static Action<AllUpdatesWindow> ShowWindow = window => ModalClickFeedback.ShowDialog(window);

    /// <summary>Creates the window for <paramref name="versions"/>; <paramref name="current"/> is marked "this version".</summary>
    public AllUpdatesWindow(IReadOnlyList<ChangelogVersion> versions, Version current) {
      InitializeComponent();
#if DEBUG
      this.Title += " DEBUG";
#endif
      this.Height = Math.Min(this.Height, SystemParameters.WorkArea.Height);
      WhatsNewWindow.UseIcons(this, this.TitleBar, new IconGlyphs(true));
      foreach (ChangelogVersion version in versions) {
        StackPanel heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, this.Versions.Children.Count == 0 ? 0 : 15, 0, 0) };
        heading.Children.Add(ChangeList.Text(version.Version.ToString(), 15, FontWeights.SemiBold, "Theme.TextStrong", new Thickness(0)));
        if (version.Version == current) {
          TextBlock mark = ChangeList.Text("this version", 12, FontWeights.Normal, "Theme.TextSecondary", new Thickness(8, 0, 0, 1));
          mark.VerticalAlignment = VerticalAlignment.Bottom;
          heading.Children.Add(mark);
        }
        this.Versions.Children.Add(heading);
        ChangeList changes = new ChangeList();
        changes.Show(version.Groups, 8);
        this.Versions.Children.Add(changes);
      }
      this.ButtonClose.Click += (s, e) => Close();
      this.ButtonOlder.Click += (s, e) => {
        try {
          AppServices.Current.Shell.OpenUrl(AppConstants.ChangelogUrl);
        } catch (Exception ex) {
          ErrorDialog.ShowDialog(ex);
        }
      };
    }

    /// <summary>What's new in the menus: opens the list with the solid or outline <paramref name="icons"/>, or brings the open one to the front.</summary>
    public static void Open(IconGlyphs icons) {
      try {
        AllUpdatesWindow open = Application.Current?.Windows.OfType<AllUpdatesWindow>().FirstOrDefault(w => w.IsVisible);
        if (open != null) {
          if (open.WindowState == WindowState.Minimized) {
            open.WindowState = WindowState.Normal;
          }
          open.Activate();
          // A dialog opened over the list (About from the tray) blocks it, so that dialog stays on top.
          if (ModalClickFeedback.OpenDialog is Window top && top != open) {
            top.Activate();
          }
          return;
        }
        AllUpdatesWindow window = new AllUpdatesWindow(AppChangelog.Read(), Changelog.ParseVersion(DataExporter.AppVersion()));
        WhatsNewWindow.UseIcons(window, window.TitleBar, icons);
        ShowWindow(window);
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }
  }
}
