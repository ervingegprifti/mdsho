using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MDSHO.Core {

  /// <summary>
  /// A panel: a record of the MDSHOWindows table (the table keeps its old name).
  /// </summary>
  public class Panel {
    #region PROPERTIES
    /// <summary>Database ID (primary key).</summary>
    public long ID { get; set; }
    /// <summary>The title shown in the panel header.</summary>
    public string Title { get; set; }
    /// <summary>Name of the screen the panel was last on.</summary>
    public string ScreenDeviceName { get; set; }
    /// <summary>Distance of the panel's left edge from the left of the virtual screen.</summary>
    public long Left { get; set; }
    /// <summary>Distance of the panel's top edge from the top of the virtual screen.</summary>
    public long Top { get; set; }
    /// <summary>Panel width.</summary>
    public long Width { get; set; }
    /// <summary>Panel height.</summary>
    public long Height { get; set; }
    /// <summary>True when the panel stays on top of other apps on this PC (the pin in its title bar).</summary>
    public bool IsTopmost { get; set; }
    /// <summary>Whether the panel's title and names are blurred on this PC (see <see cref="NameBlurs"/>).</summary>
    public long NameBlur { get; set; }
    /// <summary>Border colour as #AARRGGBB text.</summary>
    public string BorderColor { get; set; }
    /// <summary>Panel background colour as #AARRGGBB text.</summary>
    public string BackgroundColor { get; set; }
    /// <summary>Shortcut text colour as #AARRGGBB text.</summary>
    public string TextColor { get; set; }
    /// <summary>Header background colour as #AARRGGBB text.</summary>
    public string TitleBackgroundColor { get; set; }
    /// <summary>Header text colour as #AARRGGBB text.</summary>
    public string TitleTextColor { get; set; }
    /// <summary>Free notes about the panel.</summary>
    public string Notes { get; set; }
    /// <summary>The fixed ID that names this panel on every PC (a GUID); it never changes. Empty in older export files.</summary>
    public string SyncId { get; set; } = "";
    /// <summary>Order among the panels: a text sort key (see MDSHO.Common.SortKeys); equal keys are ordered by SyncId.</summary>
    public string SortKey { get; set; } = "";
    /// <summary>When a synced field last changed: UTC milliseconds since 1970 (0 in older export files).</summary>
    public long ChangedAt { get; set; }
    /// <summary>The DeviceId of the PC that made that change.</summary>
    public string ChangedBy { get; set; } = "";
    /// <summary>
    /// Children RootShortcuts.
    /// </summary>
    public List<Shortcut> RootShortcuts { get; set; } = new List<Shortcut>();
    /// <summary>
    /// Children clones. Not a column and not part of export files (the clones are exported separately).
    /// </summary>
    [JsonIgnore]
    public List<PanelClone> Clones { get; set; } = new List<PanelClone>();
    #endregion PROPERTIES

    /// <summary>Parameterless constructor for the data layer (row mapping) and serialization.</summary>
    public Panel() { }

    /// <summary>Creates a panel record (the first overload gets a new ID from the database, the second keeps the given ID).</summary>
    public Panel(
      string title,
      string screenDeviceName,
      long left,
      long top,
      long width,
      long height,
      string borderColor,
      string backgroundColor,
      string textColor,
      string titleBackgroundColor,
      string titleTextColor,
      string notes) :
      this(
        id: 0,
        title,
        screenDeviceName,
        left,
        top,
        width,
        height,
        borderColor,
        backgroundColor,
        textColor,
        titleBackgroundColor,
        titleTextColor,
        notes) { }

    /// <summary>Creates a panel record (the first overload gets a new ID from the database, the second keeps the given ID).</summary>
    public Panel(
      long id,
      string title,
      string screenDeviceName,
      long left,
      long top,
      long width,
      long height,
      string borderColor,
      string backgroundColor,
      string textColor,
      string titleBackgroundColor,
      string titleTextColor,
      string notes) {
      this.ID = id;
      this.Title = title;
      this.ScreenDeviceName = screenDeviceName;
      this.Left = left;
      this.Top = top;
      this.Width = width;
      this.Height = height;
      this.BorderColor = borderColor;
      this.BackgroundColor = backgroundColor;
      this.TextColor = textColor;
      this.TitleBackgroundColor = titleBackgroundColor;
      this.TitleTextColor = titleTextColor;
      this.Notes = notes;
    }
  }

}