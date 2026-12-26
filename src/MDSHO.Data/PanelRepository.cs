using System;
using System.Collections.Generic;
using System.Linq;
using MDSHO.Common;
using MDSHO.Core;

namespace MDSHO.Data {

  internal sealed class PanelRepository : RepositoryBase, IPanelRepository {
    private const string InsertSql = @"
      INSERT INTO MDSHOWindows (
        ID, Title, ScreenDeviceName, Left, Top, Width, Height, BorderColor, BackgroundColor, TextColor,
        TitleBackgroundColor, TitleTextColor, Notes, IsTopmost, NameBlur, SyncId, SortKey, ChangedAt, ChangedBy)
      VALUES (
        NULLIF(@ID, 0), @Title, @ScreenDeviceName, @Left, @Top, @Width, @Height, @BorderColor, @BackgroundColor, @TextColor,
        @TitleBackgroundColor, @TitleTextColor, @Notes, @IsTopmost, @NameBlur, @SyncId, @SortKey, @ChangedAt, COALESCE(@ChangedBy, ''))";

    /// <summary>The order of the panels: by sort key, then SyncId.</summary>
    private const string Order = "SortKey ASC, SyncId ASC";

    private const string UpdateSql = @"
      UPDATE MDSHOWindows SET
        Title = @Title, ScreenDeviceName = @ScreenDeviceName, Left = @Left, Top = @Top, Width = @Width, Height = @Height,
        BorderColor = @BorderColor, BackgroundColor = @BackgroundColor, TextColor = @TextColor,
        TitleBackgroundColor = @TitleBackgroundColor, TitleTextColor = @TitleTextColor, Notes = @Notes, IsTopmost = @IsTopmost, NameBlur = @NameBlur,
        SortKey = CASE WHEN COALESCE(@SortKey, '') = '' THEN SortKey ELSE @SortKey END
      WHERE ID = @ID";

    private readonly IPanelCloneRepository clones;
    private readonly IDefaultColorsRepository defaultColors;

    public PanelRepository(IPanelCloneRepository clones, IDefaultColorsRepository defaultColors) {
      this.clones = clones;
      this.defaultColors = defaultColors;
    }

    #region LOAD
    public List<Panel> LoadAll() {
      return LoadAll(out _);
    }

    public List<Panel> LoadAll(out bool brandNew) {
      bool isNew = false;
      // One scope = one connection and one consistent snapshot for all the queries below.
      List<Panel> loaded = InTransaction(() => {
        List<Panel> windows = GetAll();
        if (windows.Count == 0) {
          // Screen setups survive an import that replaces the data, so an imported file without panels is not new.
          isNew = One<long>("SELECT (SELECT COUNT(*) FROM Shortcuts) + (SELECT COUNT(*) FROM ScreenSetups)") == 0;
          windows.Add(Create());
        }
        List<Shortcut> allShortcuts = Many<Shortcut>("SELECT " + ShortcutRepository.SelectColumns + " FROM Shortcuts ORDER BY " + ShortcutRepository.Order);
        List<PanelClone> allClones = clones.GetAll();

        // Build the tree in memory. The lists keep the order of the query.
        Dictionary<long, Shortcut> byId = allShortcuts.ToDictionary(s => s.ID);
        Dictionary<long, Panel> windowById = windows.ToDictionary(w => w.ID);
        foreach (Shortcut shortcut in allShortcuts) {
          if (shortcut.ParentShortcutID != null) {
            Shortcut parent;
            if (byId.TryGetValue(shortcut.ParentShortcutID.Value, out parent)) {
              parent.Shortcuts.Add(shortcut);
            }
          } else if (shortcut.ParentWindowID != null) {
            Panel window;
            if (windowById.TryGetValue(shortcut.ParentWindowID.Value, out window)) {
              window.RootShortcuts.Add(shortcut);
            }
          }
        }
        foreach (PanelClone clone in allClones) {
          Panel window;
          if (windowById.TryGetValue(clone.ParentWindowID, out window)) {
            clone.Shortcuts = window.RootShortcuts; // clones show the window's shortcuts
            window.Clones.Add(clone);
          }
        }
        return windows;
      });
      brandNew = isNew;
      return loaded;
    }
    #endregion LOAD

    #region CRUD
    public Panel Get(long id) {
      return One<Panel>("SELECT * FROM MDSHOWindows WHERE ID = @id", new { id });
    }

    public List<Panel> GetAll() {
      return Many<Panel>("SELECT * FROM MDSHOWindows ORDER BY " + Order);
    }

    public Panel Create(string screenDeviceName = "", long left = 0, long top = 0) {
      return InTransaction(() => {
        // The panel defaults saved with "Set as default", else MDSHO's own colours.
        ColorSet colors = this.defaultColors.Get(ColorSetKind.Window);
        Panel window = new Panel(
          title: "MDSHO", // (Multi Desktop Shortcut Organizer)
          screenDeviceName: screenDeviceName,
          left: left,
          top: top,
          width: AppConstants.InitialPanelWidth,
          height: AppConstants.InitialPanelHeight,
          borderColor: colors?.BorderColor ?? AppConstants.DefaultPanelBorderColor,
          backgroundColor: colors?.BackgroundColor ?? AppConstants.DefaultPanelBackgroundColor,
          textColor: colors?.TextColor ?? AppConstants.DefaultPanelTextColor,
          titleBackgroundColor: colors?.TitleBackgroundColor ?? AppConstants.DefaultPanelTitleBackgroundColor,
          titleTextColor: colors?.TitleTextColor ?? AppConstants.DefaultPanelTitleTextColor,
          notes: "Notes for this window.");
        return Get(Add(window));
      });
    }

    public long Add(Panel window) {
      return InTransaction(() => {
        if (string.IsNullOrEmpty(window.SyncId)) {
          window.SyncId = Guid.NewGuid().ToString();
        }
        if (!SortKeys.IsValid(window.SortKey)) {
          string last = null;
          foreach (string key in Many<string>("SELECT SortKey FROM MDSHOWindows")) {
            if (SortKeys.IsValid(key) && (last == null || string.CompareOrdinal(key, last) > 0)) {
              last = key;
            }
          }
          window.SortKey = SortKeys.Between(last, null);
        }
        window.ID = Insert(InsertSql, window);
        return window.ID;
      });
    }

    public void Update(Panel window) {
      Run(UpdateSql, window);
    }

    public void Delete(long id) {
      Run("DELETE FROM MDSHOWindows WHERE ID = @id", new { id });
    }
    #endregion CRUD

    #region PARTIAL UPDATES
    public void UpdateTitle(long id, string title) {
      Run("UPDATE MDSHOWindows SET Title = @title WHERE ID = @id;", new { id, title });
    }
    public void UpdateBorderColor(long id, string borderColor) {
      Run("UPDATE MDSHOWindows SET BorderColor = @borderColor WHERE ID = @id;", new { id, borderColor });
    }
    public void UpdateBackgroundColor(long id, string backgroundColor) {
      Run("UPDATE MDSHOWindows SET BackgroundColor = @backgroundColor WHERE ID = @id;", new { id, backgroundColor });
    }
    public void UpdateTextColor(long id, string textColor) {
      Run("UPDATE MDSHOWindows SET TextColor = @textColor WHERE ID = @id;", new { id, textColor });
    }
    public void UpdateTitleBackgroundColor(long id, string titleBackgroundColor) {
      Run("UPDATE MDSHOWindows SET TitleBackgroundColor = @titleBackgroundColor WHERE ID = @id;", new { id, titleBackgroundColor });
    }
    public void UpdateTitleTextColor(long id, string titleTextColor) {
      Run("UPDATE MDSHOWindows SET TitleTextColor = @titleTextColor WHERE ID = @id;", new { id, titleTextColor });
    }
    public void UpdateLeftTopHeight(long id, long left, long top, long height) {
      Run("UPDATE MDSHOWindows SET Left = @left, Top = @top, Height = @height WHERE ID = @id;", new { id, left, top, height });
    }
    public void UpdateLeftTopWidthHeight(long id, long left, long top, long width, long height) {
      Run("UPDATE MDSHOWindows SET Left = @left, Top = @top, Width = @width, Height = @height WHERE ID = @id;", new { id, left, top, width, height });
    }
    public void UpdateLeftTopScreenDeviceName(long id, long left, long top, string screenDeviceName) {
      Run("UPDATE MDSHOWindows SET Left = @left, Top = @top, ScreenDeviceName = @screenDeviceName WHERE ID = @id;", new { id, left, top, screenDeviceName });
    }
    public void UpdateWidthHeightScreenDeviceName(long id, long width, long height, string screenDeviceName) {
      Run("UPDATE MDSHOWindows SET Width = @width, Height = @height, ScreenDeviceName = @screenDeviceName WHERE ID = @id;", new { id, width, height, screenDeviceName });
    }
    public void UpdateIsTopmost(long id, bool isTopmost) {
      Run("UPDATE MDSHOWindows SET IsTopmost = @isTopmost WHERE ID = @id;", new { id, isTopmost });
    }
    public void UpdateNameBlur(long id, long nameBlur) {
      Run("UPDATE MDSHOWindows SET NameBlur = @nameBlur WHERE ID = @id;", new { id, nameBlur });
    }
    #endregion PARTIAL UPDATES
  }

}
