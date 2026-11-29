using CommunityToolkit.Mvvm.ComponentModel;

namespace MDSHO.ViewModels {

  /// <summary>
  /// Represents the common info ViewModel of an DesktopWindow or an MDSHOClone object.
  /// </summary>
  public partial class DesktopWindowAppearance : ObservableObject {
    private DesktopWindowViewModel parentWindow = null;
    private long parentWindowID;
    /// <summary>Window title.</summary>
    [ObservableProperty]
    private string title;
    /// <summary>Border colour ("#AARRGGBB")</summary>
    [ObservableProperty]
    private string borderColor;
    /// <summary>Window background colour ("#AARRGGBB")</summary>
    [ObservableProperty]
    private string backgroundColor;
    /// <summary>Shortcut text colour ("#AARRGGBB")</summary>
    [ObservableProperty]
    private string textColor;
    /// <summary>Header background colour ("#AARRGGBB")</summary>
    [ObservableProperty]
    private string titleBackgroundColor;
    /// <summary>Header text colour ("#AARRGGBB")</summary>
    [ObservableProperty]
    private string titleTextColor;
    /// <summary>Free notes about the window.</summary>
    [ObservableProperty]
    private string notes;
    // Used only without an AppViewModel.
    private readonly GlobalLook ownLook = new GlobalLook();

    #region PROPERTIES
    /// <summary>The application view model this belongs to.</summary>
    public AppViewModel AppViewModel { get; private set; }
    /// <summary>The real window these settings belong to.</summary>
    public DesktopWindowViewModel ParentWindow {
      get {
        if (this.parentWindow == null) {
          foreach(DesktopWindowViewModel desktopWindow in this.AppViewModel.Windows) {
            if (desktopWindow.ID == this.parentWindowID) {
              parentWindow = desktopWindow;
            }
          }
        }
        return this.parentWindow;
      }
    }
    /// <summary>Database ID of that window.</summary>
    public long ParentWindowID { get { return parentWindowID; } set { parentWindowID = value; } }
    /// <summary>The app-wide look every panel follows.</summary>
    public GlobalLook Look => this.AppViewModel?.Look ?? this.ownLook;
    /// <summary>True to draw icons filled, on every panel; changing it also switches the icon glyphs.</summary>
    public bool SolidIcons { get { return Look.SolidIcons; } set { SetLook(value, nameof(SolidIcons)); } }
    /// <summary>True when one click opens a button, on every panel.</summary>
    public bool SingleClickToOpen { get { return Look.SingleClickToOpen; } set { SetLook(value, nameof(SingleClickToOpen)); } }
    /// <summary>True when the title bars of every panel and clone show the app version after the title.</summary>
    public bool ShowVersionInTitle { get { return Look.ShowVersionInTitle; } set { SetLook(value, nameof(ShowVersionInTitle)); } }

    private void SetLook(bool value, string name) {
      if (name == nameof(SolidIcons)) {
        Look.SolidIcons = value;
      } else if (name == nameof(SingleClickToOpen)) {
        Look.SingleClickToOpen = value;
      } else {
        Look.ShowVersionInTitle = value;
      }
      if (this.AppViewModel == null) {
        LookChanged(name);
      }
    }

    /// <summary>Raises the change of a look value; the AppViewModel calls it on every panel. The glyphs switch first.</summary>
    public void LookChanged(string name) {
      if (name == nameof(SolidIcons)) {
        this.Icons.SolidIcons = this.SolidIcons;
      }
      OnPropertyChanged(name);
    }
    /// <summary>The icon glyphs matching the Solid icons choice.</summary>
    public IconGlyphs Icons { get; }
    #endregion PROPERTIES


    /// <summary>
    /// Puts the five colours back to those of a new window (Default colours in the Colours window): the panel defaults
    /// saved with "Set as default", else MDSHO's own colours.
    /// </summary>
    public void ResetColorsToDefaults() {
      MDSHO.Core.ColorSet saved = MDSHO.Data.DataStore.DefaultColors.Get(MDSHO.Core.ColorSetKind.Window);
      this.BorderColor = saved?.BorderColor ?? MDSHO.Common.AppConstants.DefaultWindowBorderColor;
      this.BackgroundColor = saved?.BackgroundColor ?? MDSHO.Common.AppConstants.DefaultWindowBackgroundColor;
      this.TextColor = saved?.TextColor ?? MDSHO.Common.AppConstants.DefaultWindowTextColor;
      this.TitleBackgroundColor = saved?.TitleBackgroundColor ?? MDSHO.Common.AppConstants.DefaultWindowTitleBackgroundColor;
      this.TitleTextColor = saved?.TitleTextColor ?? MDSHO.Common.AppConstants.DefaultWindowTitleTextColor;
    }

    /// <summary>Saves the five colours as the panel defaults ("Set as default" in the Colours window).</summary>
    public void SaveColorsAsDefaults() {
      MDSHO.Data.DataStore.DefaultColors.Save(MDSHO.Core.ColorSetKind.Window, new MDSHO.Core.ColorSet {
        BorderColor = this.BorderColor, TitleBackgroundColor = this.TitleBackgroundColor, TitleTextColor = this.TitleTextColor,
        BackgroundColor = this.BackgroundColor, TextColor = this.TextColor
      });
    }

    /// <summary>Creates the settings from the stored values.</summary>
    public DesktopWindowAppearance(AppViewModel appViewModel, long parentWindowID, string title, string borderColor, string backgroundColor, string textColor, string titleBackgroundColor, string titleTextColor, string notes) {
      this.AppViewModel = appViewModel;
      this.parentWindowID = parentWindowID;
      this.title = title;
      this.borderColor = borderColor;
      this.backgroundColor = backgroundColor;
      this.textColor = textColor;
      this.titleBackgroundColor = titleBackgroundColor;
      this.titleTextColor = titleTextColor;
      this.notes = notes;
      this.Icons = new IconGlyphs(this.SolidIcons);
    }
  }

}