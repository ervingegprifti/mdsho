using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using MDSHO.Common;
using MDSHO.Controls;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>The What's new list: the changes from 2.0.0 on, one section per Major.Minor, newest first, with a link to the older ones on GitHub. Modal, like About; only one is open at a time.</summary>
  public partial class AllUpdatesWindow : Window {
    /// <summary>Shows the window. Tests replace it so no window opens.</summary>
    public static Action<AllUpdatesWindow> ShowWindow = window => ModalClickFeedback.ShowDialog(window);

    /// <summary>Creates the window for <paramref name="versions"/>; the section of <paramref name="current"/> says "you have".</summary>
    public AllUpdatesWindow(IReadOnlyList<ChangelogVersion> versions, Version current) {
      InitializeComponent();
#if DEBUG
      this.Title += " DEBUG";
#endif
      this.Height = Math.Min(this.Height, SystemParameters.WorkArea.Height);
      WhatsNewWindow.UseIcons(this, this.TitleBar, new IconGlyphs(true));
      foreach (ChangelogSection section in Changelog.Sections(versions)) {
        StackPanel content = new StackPanel();
        content.Children.Add(Heading(section.Name, section.Has(current) ? "you have " + current : null));
        ChangeList changes = new ChangeList();
        changes.ShowWithVersions(section.Groups);
        content.Children.Add(changes);
        // A thin line between the sections. The last change has a gap of 7 of its own.
        Border border = new Border { Child = content, Padding = new Thickness(0, 22, 0, 13), BorderThickness = new Thickness(0, this.Versions.Children.Count == 0 ? 0 : 1, 0, 0) };
        border.SetResourceReference(Border.BorderBrushProperty, "Theme.MenuSeparator");
        this.Versions.Children.Add(border);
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

    // One text, so both parts stand on one line and a screen reader reads them together.
    private static TextBlock Heading(string name, string note) {
      TextBlock heading = new TextBlock { LineHeight = 26, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
      heading.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextStrong");
      heading.Inlines.Add(new Run(name) { FontSize = 22, FontWeight = FontWeights.SemiBold });
      if (note != null) {
        heading.Inlines.Add(new Run("\u2003") { FontSize = 10 }); // a gap of 10
        Run small = new Run(note) { FontSize = 12 };
        small.SetResourceReference(TextElement.ForegroundProperty, "Theme.TextSecondary");
        heading.Inlines.Add(small);
      }
      AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
      return heading;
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
