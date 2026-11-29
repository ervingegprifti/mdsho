using CommunityToolkit.Mvvm.ComponentModel;
using MDSHO.Data;

namespace MDSHO.ViewModels {

  /// <summary>
  /// Icons, Single click to open and Show version in title for every panel: one value each for the whole app on this
  /// PC (see <see cref="LookSettings"/>). Read once from the database, saved on each change.
  /// </summary>
  public sealed class GlobalLook : ObservableObject {
    private bool loaded;
    private bool solidIcons;
    private bool singleClickToOpen;
    private bool showVersionInTitle;

    /// <summary>True for solid icons, false for outlined.</summary>
    public bool SolidIcons {
      get { Load(); return this.solidIcons; }
      set { Load(); if (SetProperty(ref this.solidIcons, value)) { LookSettings.SolidIcons = value; } }
    }

    /// <summary>True when one click opens a button.</summary>
    public bool SingleClickToOpen {
      get { Load(); return this.singleClickToOpen; }
      set { Load(); if (SetProperty(ref this.singleClickToOpen, value)) { LookSettings.SingleClickToOpen = value; } }
    }

    /// <summary>True when panel title bars show the MDSHO version.</summary>
    public bool ShowVersionInTitle {
      get { Load(); return this.showVersionInTitle; }
      set { Load(); if (SetProperty(ref this.showVersionInTitle, value)) { LookSettings.ShowVersionInTitle = value; } }
    }

    // Read on first use, so the database is the one in use by then.
    private void Load() {
      if (this.loaded) {
        return;
      }
      this.loaded = true;
      (this.solidIcons, this.singleClickToOpen, this.showVersionInTitle) = LookSettings.ReadAll();
    }
  }
}
