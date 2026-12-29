using MDSHO.Core;
using MDSHO.Data;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using MDSHO.Common;
using System.Collections;
using System.Linq;

namespace MDSHO.ViewModels {

  /// <summary>Builds view models from database records (and back) and creates new shortcuts, files included.</summary>
  public static class ViewModelFactory {


    #region Panel
    /// <summary>Builds the view model of a clone and adds it to its panel; the clone shares the panel's appearance and shortcuts.</summary>
    public static void ClonePanel(AppViewModel appViewModel, PanelViewModel parentPanel, PanelClone cloneRecord) {
      PanelViewModel clone = new PanelViewModel(
        appViewModel: appViewModel,
        id: cloneRecord.ID,
        parentWindowID: parentPanel.ID,
        isClone: true,
        screenDeviceName: cloneRecord.ScreenDeviceName,
        left: cloneRecord.Left,
        top: cloneRecord.Top,
        width: cloneRecord.Width,
        height: cloneRecord.Height,
        appearance: parentPanel.Appearance,
        isTopmost: cloneRecord.IsTopmost);
      clone.RootShortcuts = parentPanel.RootShortcuts;
      parentPanel.Clones.Add(clone);
    }
    /// <summary>Builds the view model of a panel with its shortcuts and clones.</summary>
    public static PanelViewModel PanelToViewModel(AppViewModel appViewModel, Panel panelRecord) {
      PanelAppearance appearance = new PanelAppearance(
        appViewModel: appViewModel,
        parentWindowID: panelRecord.ID,
        title: panelRecord.Title,
        borderColor: ColorConversions.NormalizeHex(panelRecord.BorderColor),
        backgroundColor: ColorConversions.NormalizeHex(panelRecord.BackgroundColor),
        textColor: ColorConversions.NormalizeHex(panelRecord.TextColor),
        titleBackgroundColor: ColorConversions.NormalizeHex(panelRecord.TitleBackgroundColor),
        titleTextColor: ColorConversions.NormalizeHex(panelRecord.TitleTextColor),
        notes: panelRecord.Notes) { NameBlur = panelRecord.NameBlur };

      PanelViewModel panel = new PanelViewModel(
        appViewModel: appViewModel,
        id: panelRecord.ID,
        parentWindowID: null,
        isClone: false,
        screenDeviceName: panelRecord.ScreenDeviceName,
        left: panelRecord.Left,
        top: panelRecord.Top,
        width: panelRecord.Width,
        height: panelRecord.Height,
        appearance: appearance,
        isTopmost: panelRecord.IsTopmost);

      panel.RootShortcuts = RootShortcutsToViewModels(appViewModel, panelRecord.RootShortcuts);

      foreach (PanelClone cloneRecord in panelRecord.Clones) {
        ClonePanel(appViewModel: appViewModel, parentPanel: panel, cloneRecord: cloneRecord);
      }
      return panel;
    }
    /// <summary>Builds the view models of several panels.</summary>
    public static ObservableCollection<PanelViewModel> PanelsToViewModels(AppViewModel appViewModel, List<Panel> panelRecords) {
      ObservableCollection<PanelViewModel> windows = new ObservableCollection<PanelViewModel>();
      foreach (Panel panelRecord in panelRecords) {
        PanelViewModel panel = PanelToViewModel(
          appViewModel: appViewModel,
          panelRecord: panelRecord);
        windows.Add(panel);
      }
      return windows;
    }
    #endregion Panel


    #region Shortcuts
    /// <summary>Builds the view model of a shortcut record, including the view models of all its children.</summary>
    public static ShortcutViewModel ShortcutToViewModel(AppViewModel appViewModel, ShortcutViewModel parentShortcut, Shortcut shortcutRecord) {
      ShortcutViewModel shortcut = new ShortcutViewModel(
        appViewModel: appViewModel,
        parentShortcut: parentShortcut,
        id: shortcutRecord.ID,
        parentWindowID: shortcutRecord.ParentWindowID,
        name: shortcutRecord.Name,
        target: shortcutRecord.Target,
        ext: shortcutRecord.Ext,
        guid: shortcutRecord.Guid,
        isGroup: Convert.ToBoolean(shortcutRecord.IsGroup),
        isGroupExpanded: Convert.ToBoolean(shortcutRecord.IsGroupExpanded),
        comment: shortcutRecord.Comment,
        isMarked: Convert.ToBoolean(shortcutRecord.IsMarked),
        markColor: ColorConversions.NormalizeHex(shortcutRecord.MarkColor),
        isProcessCommand: Convert.ToBoolean(shortcutRecord.IsProcessCommand),
        processFileName: shortcutRecord.ProcessFileName,
        processArguments: shortcutRecord.ProcessArguments,
        processRunAsAdmin: Convert.ToBoolean(shortcutRecord.ProcessRunAsAdmin),
        processWorkingFolder: shortcutRecord.ProcessWorkingFolder,
        processWrapText: shortcutRecord.ProcessWrapText == 1,
        processRunHidden: shortcutRecord.ProcessRunHidden == 1,
        isNote: Convert.ToBoolean(shortcutRecord.IsNote),
        noteText: shortcutRecord.NoteText,
        noteColors: new NoteColors(shortcutRecord.NoteBorderColor, shortcutRecord.NoteTitleBackgroundColor, shortcutRecord.NoteTitleTextColor,
          shortcutRecord.NoteBackgroundColor, shortcutRecord.NoteTextColor),
        isSnippet: Convert.ToBoolean(shortcutRecord.IsSnippet),
        snippetText: shortcutRecord.SnippetText,
        textFont: shortcutRecord.TextFont,
        commentFont: shortcutRecord.CommentFont,
        commentFontSize: shortcutRecord.CommentFontSize,
        textFontSize: shortcutRecord.TextFontSize,
        noteHighlights: shortcutRecord.NoteHighlights,
        noteRedactions: shortcutRecord.NoteRedactions,
        sameLengthBars: shortcutRecord.NoteSameLengthBars != 0,
        textViewOptions: new TextViewOptions(shortcutRecord.TextCurrentLine == 1, shortcutRecord.TextWholeWords == 1, shortcutRecord.TextMatchCase == 1, shortcutRecord.TextWrapText == 1, shortcutRecord.NoteShowMarks == 1),
        commentViewOptions: new TextViewOptions(shortcutRecord.CommentCurrentLine == 1, shortcutRecord.CommentWholeWords == 1, shortcutRecord.CommentMatchCase == 1, shortcutRecord.CommentWrapText == 1),
        isHotkey: shortcutRecord.IsHotkey == 1,
        hotkey: new HotkeyButton(shortcutRecord.HotkeyKeys ?? "", shortcutRecord.HotkeyApp ?? "", shortcutRecord.HotkeyWindowTitle ?? "",
          shortcutRecord.HotkeyWhenClosed == 1 ? HotkeyWhenClosed.StartIt : HotkeyWhenClosed.TellMe, shortcutRecord.HotkeyAppPath ?? ""));
      shortcut.SetNameBlurInMemory(shortcutRecord.NameBlur);
      shortcut.SetTargetStateInMemory(shortcutRecord.TargetState);
      foreach (Shortcut childRecord in shortcutRecord.Shortcuts) {
        ShortcutViewModel child = ShortcutToViewModel(appViewModel: appViewModel, parentShortcut: shortcut, shortcutRecord: childRecord);
        shortcut.Children.Add(child);
      }
      return shortcut;
    }
    /// <summary>Builds the view models of a panel's root shortcuts.</summary>
    public static ObservableCollection<ShortcutViewModel> RootShortcutsToViewModels(AppViewModel appViewModel, List<Shortcut> rootShortcutRecords) {
      ObservableCollection<ShortcutViewModel> rootShortcuts = new ObservableCollection<ShortcutViewModel>();
      foreach (Shortcut rootShortcutRecord in rootShortcutRecords) {
        ShortcutViewModel rootShortcut = ShortcutToViewModel(appViewModel: appViewModel, parentShortcut: null, shortcutRecord: rootShortcutRecord);
        rootShortcuts.Add(rootShortcut);
      }
      return rootShortcuts;
    }
    #endregion Shortcuts


    #region DEEP CLONE
    /// <summary>Copies a shortcut (and all its children) into the database and returns the view model of the copy. The caller owns the transaction.</summary>
    public static ShortcutViewModel DeepCloneShortcut(ShortcutViewModel shortcut, ShortcutViewModel parentShortcut, PanelViewModel parentPanel, Action<string> fileCreated = null) {
      return DeepCloneShortcut(shortcut, parentShortcut, parentPanel, null, fileCreated);
    }
    // The copy of a name that is blurred stays blurred; what is inside a group keeps its own values.
    private static ShortcutViewModel DeepCloneShortcut(ShortcutViewModel shortcut, ShortcutViewModel parentShortcut, PanelViewModel parentPanel, long? nameBlur, Action<string> fileCreated) {
      Shortcut copyRecord = CreateShortcutCopy(shortcut, parentShortcut, parentPanel, fileCreated, nameBlur);
      ShortcutViewModel copy = ShortcutToViewModel(shortcut.AppViewModel, parentShortcut, copyRecord);
      foreach (ShortcutViewModel child in shortcut.Children) {
        ShortcutViewModel childCopy = DeepCloneShortcut(child, copy, null, child.NameBlur, fileCreated);
        copy.Children.Add(childCopy);
      }
      return copy;
    }
    /// <summary>
    /// Deep clones (copy/paste) a shortcut or group as ONE database transaction. The physical files copied for the clone are
    /// removed again if anything fails, so a failed copy leaves neither rows nor orphan files.
    /// </summary>
    public static ShortcutViewModel CopyShortcut(ShortcutViewModel shortcut, ShortcutViewModel parentShortcut, PanelViewModel parentPanel) {
      List<string> createdFiles = new List<string>();
      try {
        using (var tx = DataStore.BeginTransaction()) {
          ShortcutViewModel deepCloneShortcut = DeepCloneShortcut(shortcut, parentShortcut, parentPanel, createdFiles.Add);
          tx.Commit();
          return deepCloneShortcut;
        }
      } catch (Exception) {
        foreach (string file in createdFiles) {
          try { System.IO.File.Delete(file); } catch (Exception) { }
        }
        throw;
      }
    }
    #endregion DEEP CLONE


    #region HIERARCHY
    /// <summary>Loads everything from the database and builds the application view model.</summary>
    public static AppViewModel CreateAppViewModel() {
      return CreateAppViewModel(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
    }
    /// <summary>Loads everything and builds the app view model; a brand-new database first gets the first-start samples.</summary>
    public static AppViewModel CreateAppViewModel(string documentsFolder) {
      AppViewModel appViewModel = new AppViewModel();
      List<Panel> panelRecords = null;
      long? welcomeNoteID = null;
      string errorMessage = "";
      try {
        panelRecords = DataStore.Panels.LoadAll(out bool brandNew);
        if (brandNew) {
          welcomeNoteID = FirstStartSamples.AddTo(panelRecords[0].ID, documentsFolder);
          panelRecords = DataStore.Panels.LoadAll();
        }
      } catch (Exception ex) {
        errorMessage = ex.ToString();
      }
      if (panelRecords == null) {
        throw new Exception("Database must be updated. " + errorMessage);
      } else {
        appViewModel.Panels = PanelsToViewModels(appViewModel: appViewModel, panelRecords: panelRecords);
        if (welcomeNoteID != null) {
          appViewModel.FirstStartNote = appViewModel.Panels.SelectMany(w => w.RootShortcuts).SelectMany(g => g.Children)
            .FirstOrDefault(s => s.ID == welcomeNoteID);
        }
      }
      return appViewModel;
    }
    /// <summary>The panel a shortcut belongs to: the panel of its top level shortcut or group (null if that is not attached to a panel).</summary>
    public static PanelViewModel GetOwningPanel(ShortcutViewModel shortcut) {
      ShortcutViewModel rootShortcut = GetRootShortcut(shortcut);
      if (rootShortcut != null) {
        return rootShortcut.ParentPanel;
      }
      return null;
    }
    /// <summary>Walks up through the groups to the top level shortcut or group (the shortcut itself when it is top level).</summary>
    public static ShortcutViewModel GetRootShortcut(ShortcutViewModel shortcut) {
      while (shortcut.ParentShortcut != null) {
        shortcut = shortcut.ParentShortcut;
      }
      return shortcut;
    }
    #endregion HIERARCHY


    #region NEW
    /// <summary>Inserts a copy of a shortcut (new GUID, last position) under a group or panel and copies its file; the caller owns the transaction.</summary>
    public static Shortcut CreateShortcutCopy(ShortcutViewModel shortcut, ShortcutViewModel parentShortcut, PanelViewModel parentPanel, Action<string> fileCreated = null, long? nameBlur = null) {
      RequireOneParent(parentShortcut, parentPanel);
      long? parentShortcutID = parentShortcut?.ID;
      long? parentWindowID = parentPanel?.ID;
      // The copy gets its own Guid and is appended as the last child of the new parent.
      Shortcut template = new Shortcut(
        parentShortcutID: parentShortcutID,
        parentWindowID: parentWindowID,
        name: shortcut.Name,
        target: shortcut.StoredTarget ?? "",
        ext: shortcut.Ext,
        guid: Identifiers.NewGuid(),
        isGroup: Convert.ToInt64(shortcut.IsGroup),
        isGroupExpanded: Convert.ToInt64(shortcut.IsGroupExpanded),
        comment: shortcut.Comment,
        isMarked: Convert.ToInt64(shortcut.IsMarked),
        markColor: shortcut.MarkColor,
        isProcessCommand: Convert.ToInt64(shortcut.IsProcessCommand),
        processFileName: shortcut.ProcessFileName,
        processArguments: shortcut.ProcessArguments,
        processRunAsAdmin: Convert.ToInt64(shortcut.ProcessRunAsAdmin),
        processWorkingFolder: shortcut.ProcessWorkingFolder,
        isNote: Convert.ToInt64(shortcut.IsNote),
        noteText: shortcut.NoteText ?? "");
      template.TargetState = shortcut.TargetState;
      template.ProcessWrapText = shortcut.ProcessWrapText ? 1 : 0;
      template.ProcessRunHidden = shortcut.ProcessRunHidden ? 1 : 0;
      var colors = shortcut.NoteColors.Stored;
      template.NoteBorderColor = colors.Border;
      template.NoteTitleBackgroundColor = colors.TitleBackground;
      template.NoteTitleTextColor = colors.TitleText;
      template.NoteBackgroundColor = colors.Background;
      template.NoteTextColor = colors.Text;
      template.IsSnippet = Convert.ToInt64(shortcut.IsSnippet);
      template.SnippetText = shortcut.SnippetText ?? "";
      template.IsHotkey = shortcut.IsHotkey ? 1 : 0;
      template.HotkeyKeys = shortcut.Hotkey.Keys ?? "";
      template.HotkeyApp = shortcut.Hotkey.AppName ?? "";
      template.HotkeyWindowTitle = shortcut.Hotkey.TitleFilter ?? "";
      template.HotkeyWhenClosed = (long)shortcut.Hotkey.WhenClosed;
      template.HotkeyAppPath = shortcut.Hotkey.AppPath ?? "";
      template.TextFont = shortcut.TextFont;
      template.CommentFont = shortcut.CommentFont;
      template.CommentFontSize = shortcut.CommentFontSize;
      template.TextFontSize = shortcut.TextFontSize;
      template.NoteHighlights = shortcut.NoteHighlights;
      template.NoteRedactions = shortcut.NoteRedactions;
      template.NoteSameLengthBars = shortcut.SameLengthBars ? 1 : 0;
      template.TextCurrentLine = shortcut.TextViewOptions.CurrentLine ? 1 : 0;
      template.TextWholeWords = shortcut.TextViewOptions.WholeWords ? 1 : 0;
      template.TextMatchCase = shortcut.TextViewOptions.MatchCase ? 1 : 0;
      template.TextWrapText = shortcut.TextViewOptions.WrapText ? 1 : 0;
      template.CommentCurrentLine = shortcut.CommentViewOptions.CurrentLine ? 1 : 0;
      template.CommentWholeWords = shortcut.CommentViewOptions.WholeWords ? 1 : 0;
      template.CommentMatchCase = shortcut.CommentViewOptions.MatchCase ? 1 : 0;
      template.CommentWrapText = shortcut.CommentViewOptions.WrapText ? 1 : 0;
      template.NoteShowMarks = shortcut.TextViewOptions.ShowMarks ? 1 : 0;
      template.NameBlur = nameBlur ?? shortcut.NameBlurAt(parentShortcut, parentPanel);
      // A copied button starts with no text history.
      Shortcut savedRecord = DataStore.Shortcuts.Append(template);
      // Copy the physical file after the insert, so a failed insert (rollback) never leaves an orphan file behind.
      // Notes, snippets, hotkeys, groups and run commands have no shortcut file.
      if (!shortcut.IsGroup && !shortcut.IsProcessCommand && !shortcut.IsNote && !shortcut.IsSnippet && !shortcut.IsHotkey) {
        string shortcutPath = Paths.GetShortcutFilePath(shortcut.Guid, shortcut.Ext);
        if (System.IO.File.Exists(shortcutPath)) {
          string copyPath = Paths.GetShortcutFilePath(savedRecord.Guid, savedRecord.Ext);
          System.IO.File.Copy(shortcutPath, copyPath);
          fileCreated?.Invoke(copyPath);
        }
      }
      return savedRecord;
    }
    // A new shortcut goes either into a group or to a window root, never both or neither.
    private static void RequireOneParent(ShortcutViewModel parentShortcut, PanelViewModel parentPanel) {
      if (parentShortcut == null && parentPanel == null) {
        throw new Exception("Both parentShortcut and parentPanel cannot be null.");
      } else if (parentShortcut != null && parentPanel != null) {
        throw new Exception("Both parentShortcut and parentPanel cannot be NOT null.");
      }
    }
    /// <summary>Creates a new empty group under a group or panel root.</summary>
    public static ShortcutViewModel NewGroupShortcut(AppViewModel appViewModel, ShortcutViewModel parentShortcut, PanelViewModel parentPanel) {
      RequireOneParent(parentShortcut, parentPanel);
      long? parentShortcutID = parentShortcut?.ID;
      long? parentWindowID = parentPanel?.ID;
      Shortcut shortcutRecord = DataStore.Shortcuts.CreateGroup(parentShortcutID, parentWindowID);
      ShortcutViewModel shortcut = ShortcutToViewModel(appViewModel, parentShortcut, shortcutRecord);
      return shortcut;
    }
    /// <summary>Creates a new shortcut and its .lnk or .url file under a group or panel root.</summary>
    public static ShortcutViewModel NewShortcut(AppViewModel appViewModel, ShortcutViewModel parentShortcut, PanelViewModel parentPanel, string name, string target, string ext, string guid) {
      RequireOneParent(parentShortcut, parentPanel);
      long? parentShortcutID = parentShortcut?.ID;
      long? parentWindowID = parentPanel?.ID;
      Shortcut shortcutRecord = DataStore.Shortcuts.Create(parentShortcutID, parentWindowID, name, target, ext, guid);
      ShortcutViewModel shortcut = ShortcutToViewModel(appViewModel, parentShortcut, shortcutRecord);

      // IMPORTANT INFO
      // In case of control panel items we first create the link
      // then COPY the link in Shortcuts folder and execute from there
      // In case of normal cases we CREATE the link in Shortcuts folder and execute from there
      // If the target does not exists then there is nothing to create in the Shortcuts folder
      // (we are talking not in the case of a drag androp event, but in just opening the application and the shortcut in Shortcuts folder has been deleted)

      // Write the shortcut (not groups) to physical user local folder C:\Users\USER_NAME\AppData\Local.
      // LocalApplicationData (applies to current user - local only). No need for Administrator access to write on that folder.
      // File.Exists & Directory.Exists are time consuming in case of \\server... For that reason we just let it fail silently.

      try {
        if (shortcut.Ext.Equals(AppConstants.LnkExtension, StringComparison.OrdinalIgnoreCase)) {
          ShortcutFileService.CreateLnkFile(shortcut.Guid, shortcut.Target);
        } else if (ext.Equals(AppConstants.UrlExtension, StringComparison.OrdinalIgnoreCase)) {
          ShortcutFileService.CreateUrlFile(shortcut.Guid, shortcut.Target);
        }
      } catch (Exception) {
        // Let it fail silently.
      }
      shortcut.LearnNewTarget();
      return shortcut;
    }
    /// <summary>Creates a new run-command shortcut under a group or panel root.</summary>
    public static ShortcutViewModel NewProcessCommandShortcut(AppViewModel appViewModel, ShortcutViewModel parentShortcut, PanelViewModel parentPanel) {
      RequireOneParent(parentShortcut, parentPanel);
      long? parentShortcutID = parentShortcut?.ID;
      long? parentWindowID = parentPanel?.ID;
      Shortcut shortcutRecord = DataStore.Shortcuts.CreateProcessCommand(parentShortcutID, parentWindowID);
      ShortcutViewModel shortcut = ShortcutToViewModel(appViewModel, parentShortcut, shortcutRecord);
      return shortcut;
    }
    /// <summary>
    /// Creates a new empty note named "New note" under a group or a panel (exactly one of the two). It starts with the
    /// note defaults saved with "Set as default", if any.
    /// </summary>
    public static ShortcutViewModel NewNoteShortcut(AppViewModel appViewModel, ShortcutViewModel parentShortcut, PanelViewModel parentPanel) {
      RequireOneParent(parentShortcut, parentPanel);
      using (ITransactionScope tx = DataStore.BeginTransaction()) {
        Shortcut shortcutRecord = DataStore.Shortcuts.CreateNote(parentShortcut?.ID, parentPanel?.ID);
        ShortcutViewModel note = ShortcutToViewModel(appViewModel, parentShortcut, shortcutRecord);
        if (DataStore.DefaultColors.Get(ColorSetKind.Note) != null) {
          note.NoteColors.ResetToDefaults();
          note.SaveNoteColors();
        }
        tx.Commit();
        return note;
      }
    }
    /// <summary>Creates a new empty snippet named "New snippet" under a group or a panel (exactly one of the two).</summary>
    public static ShortcutViewModel NewSnippetShortcut(AppViewModel appViewModel, ShortcutViewModel parentShortcut, PanelViewModel parentPanel) {
      RequireOneParent(parentShortcut, parentPanel);
      Shortcut shortcutRecord = DataStore.Shortcuts.CreateSnippet(parentShortcut?.ID, parentPanel?.ID);
      return ShortcutToViewModel(appViewModel, parentShortcut, shortcutRecord);
    }
    /// <summary>Creates a new hotkey named "New hotkey" under a group or a panel (exactly one of the two).</summary>
    public static ShortcutViewModel NewHotkeyShortcut(AppViewModel appViewModel, ShortcutViewModel parentShortcut, PanelViewModel parentPanel) {
      RequireOneParent(parentShortcut, parentPanel);
      Shortcut shortcutRecord = DataStore.Shortcuts.CreateHotkey(parentShortcut?.ID, parentPanel?.ID);
      return ShortcutToViewModel(appViewModel, parentShortcut, shortcutRecord);
    }
    #endregion NEW


    #region Update Shortcuts Position
    /// <summary>Saves the list order (only the sort keys that must change).</summary>
    public static void UpdateShortcutsPosition(IList shortcuts) {
      DataStore.Shortcuts.UpdatePositions(shortcuts.OfType<ShortcutViewModel>().Select(s => s.ID));
    }
    /// <summary>
    /// Moves/reorders shortcuts (and/or inserts newly created ones) as ONE database transaction, then applies the
    /// in-memory collection changes. If anything fails nothing is committed, the collections and the view models are untouched
    /// and the files of newly created shortcuts are removed.
    /// </summary>
    /// <param name="sourceList">The list the moved shortcuts currently live in (null if none).</param>
    /// <param name="destinationList">The list the shortcuts are moved or added to.</param>
    /// <param name="insertIndex">Index in destinationList BEFORE the moved items are removed from it.</param>
    /// <param name="newParentShortcut">The group the shortcuts go into (null when they go to a panel root).</param>
    /// <param name="newParentPanel">The panel whose root the shortcuts go to (null when they go into a group).</param>
    /// <param name="moved">The existing shortcuts that are moved.</param>
    /// <param name="create">Optional: creates new shortcuts (DB rows + files) and adds them to the given list.</param>
    public static void ApplyShortcutMove(IList sourceList, IList destinationList, int insertIndex, ShortcutViewModel newParentShortcut, PanelViewModel newParentPanel, IList<ShortcutViewModel> moved, Action<List<ShortcutViewModel>> create) {
      List<ShortcutViewModel> created = new List<ShortcutViewModel>();
      // Work out the final order on copies, without touching the real collections.
      List<object> finalDest = destinationList.Cast<object>().ToList();
      bool sameList = sourceList != null && ReferenceEquals(sourceList, destinationList);
      List<object> finalSource = (sourceList != null && !sameList) ? sourceList.Cast<object>().ToList() : null;
      List<object> workSource = sameList ? finalDest : finalSource;
      List<ShortcutViewModel> removals = new List<ShortcutViewModel>();
      foreach (ShortcutViewModel m in moved) {
        int index = workSource == null ? -1 : workSource.IndexOf(m);
        if (index != -1) {
          workSource.RemoveAt(index);
          removals.Add(m);
          if (sameList && index < insertIndex) {
            --insertIndex;
          }
        }
      }
      bool setParent = (newParentShortcut == null) != (newParentPanel == null);
      // A blurred name that would show at its new place gets a blur of its own. A reorder in the same list changes nothing.
      Dictionary<ShortcutViewModel, long> blurs = new Dictionary<ShortcutViewModel, long>();
      if (setParent) {
        foreach (ShortcutViewModel m in moved.Where(m => m.ParentShortcut != newParentShortcut || m.ParentWindowID != newParentPanel?.ID)) {
          blurs[m] = m.NameBlurAt(newParentShortcut, newParentPanel);
        }
      }
      List<ShortcutViewModel> toAdd;
      try {
        using (var tx = DataStore.BeginTransaction()) {
          create?.Invoke(created);
          toAdd = moved.Concat(created).ToList();
          int at = insertIndex;
          foreach (ShortcutViewModel vm in toAdd) {
            finalDest.Insert(at++, vm);
          }
          if (setParent) {
            foreach (ShortcutViewModel m in moved) {
              DataStore.Shortcuts.UpdateParentShortcutIDAndParentWindowID(m.ID, newParentShortcut?.ID, newParentPanel?.ID);
            }
            foreach (KeyValuePair<ShortcutViewModel, long> blur in blurs.Where(b => b.Value != b.Key.NameBlur)) {
              DataStore.Shortcuts.UpdateNameBlur(blur.Key.ID, blur.Value);
            }
          }
          DataStore.Shortcuts.UpdatePositions(finalDest.OfType<ShortcutViewModel>().Select(s => s.ID));
          if (finalSource != null) {
            DataStore.Shortcuts.UpdatePositions(finalSource.OfType<ShortcutViewModel>().Select(s => s.ID));
          }
          tx.Commit();
        }
      } catch (Exception) {
        // Rolled back: remove the files created for the new shortcuts.
        foreach (ShortcutViewModel c in created) {
          try { ShortcutFileService.DeleteShortcutFiles(c); } catch (Exception) { }
        }
        throw;
      }
      // Committed: apply the in-memory changes (none of them writes to the database). The blur and the parent first, so
      // the row drawn at the new place never shows a blurred name.
      foreach (KeyValuePair<ShortcutViewModel, long> blur in blurs) {
        blur.Key.SetNameBlurInMemory(blur.Value);
      }
      if (setParent) {
        foreach (ShortcutViewModel m in moved) {
          m.SetParentInMemory(newParentShortcut, newParentPanel?.ID);
        }
      }
      foreach (ShortcutViewModel m in blurs.Keys) {
        m.RaiseNameBlurChanged();
      }
      foreach (ShortcutViewModel m in removals) {
        sourceList.Remove(m);
      }
      int insertAt = insertIndex;
      foreach (ShortcutViewModel vm in toAdd) {
        destinationList.Insert(insertAt++, vm);
      }
      // A move can change where a cut group may be pasted (not into itself or its own children).
      moved.FirstOrDefault()?.AppViewModel?.NotifyPasteTargetsChanged();
      moved.FirstOrDefault()?.AppViewModel?.TellNameBlursChanged();
    }
    #endregion Update Shortcuts Position


  }

}