using System.Collections.Generic;

namespace MDSHO.Core {

  /// <summary>Persistence of <see cref="Panel"/> (MDSHOWindows table).</summary>
  public interface IPanelRepository {
    /// <summary>
    /// Loads every panel with its whole shortcut tree (ordered by Position) and its clones, in a fixed number of queries.
    /// The clones share their panel's <see cref="Panel.RootShortcuts"/> list.
    /// When there is no panel yet (first run) the first one is created.
    /// </summary>
    List<Panel> LoadAll();
    /// <summary>Like <see cref="LoadAll()"/>; <paramref name="brandNew"/> is true when the database had never held a panel, a button or a screen setup.</summary>
    List<Panel> LoadAll(out bool brandNew);
    /// <summary>The panel row (without shortcuts and clones) or null.</summary>
    Panel Get(long id);
    /// <summary>All panel rows (without shortcuts and clones).</summary>
    List<Panel> GetAll();
    /// <summary>Creates a panel with the default title, size and colors and returns the stored row.</summary>
    Panel Create(string screenDeviceName = "", long left = 0, long top = 0);
    /// <summary>Inserts the panel row (with its ID when not 0, otherwise a new one is assigned), sets <see cref="Panel.ID"/> and returns it.</summary>
    long Add(Panel window);
    /// <summary>Writes every column of the row.</summary>
    void Update(Panel window);
    /// <summary>Deletes the panel; its clones and shortcuts are deleted by the database (cascade).</summary>
    void Delete(long id);

    /// <summary>Saves the title.</summary>
    void UpdateTitle(long id, string title);
    /// <summary>Saves the border colour.</summary>
    void UpdateBorderColor(long id, string borderColor);
    /// <summary>Saves the background colour.</summary>
    void UpdateBackgroundColor(long id, string backgroundColor);
    /// <summary>Saves the text colour.</summary>
    void UpdateTextColor(long id, string textColor);
    /// <summary>Saves the header background colour.</summary>
    void UpdateTitleBackgroundColor(long id, string titleBackgroundColor);
    /// <summary>Saves the header text colour.</summary>
    void UpdateTitleTextColor(long id, string titleTextColor);
    /// <summary>Saves position and height.</summary>
    void UpdateLeftTopHeight(long id, long left, long top, long height);
    /// <summary>Saves position and size.</summary>
    void UpdateLeftTopWidthHeight(long id, long left, long top, long width, long height);
    /// <summary>Saves position and the screen it is on.</summary>
    void UpdateLeftTopScreenDeviceName(long id, long left, long top, string screenDeviceName);
    /// <summary>Saves size and the screen it is on.</summary>
    void UpdateWidthHeightScreenDeviceName(long id, long width, long height, string screenDeviceName);
    /// <summary>Saves the pin (Keep on top).</summary>
    void UpdateIsTopmost(long id, bool isTopmost);
    /// <summary>Saves whether the panel's names are blurred (see <see cref="NameBlurs"/>).</summary>
    void UpdateNameBlur(long id, long nameBlur);
  }

}
