using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using MDSHO.Core;
using MDSHO.Data;


namespace MDSHO.ViewModels {

  /// <summary>
  /// The main ViewModel class.
  /// </summary>
  public class AppViewModel : ObservableObject {

    private ShortcutViewModel copiedShortcut;
    private ShortcutViewModel cutFromParentShortcut;
    private PanelViewModel cutFromParentPanel;
    private bool isCut;

    #region PROPERTIES
    /// <summary>True when something was cut or copied and can be pasted.</summary>
    public bool CanPaste {
      get {
        return copiedShortcut != null;
      }
    }
    /// <summary>All panels (not clones); each one holds its own clones.</summary>
    public ObservableCollection<PanelViewModel> Panels { get; set; } = new ObservableCollection<PanelViewModel>();
    /// <summary>The welcome note added on a brand-new database; null otherwise or once it was opened.</summary>
    public ShortcutViewModel FirstStartNote { get; set; }
    #endregion PROPERTIES

    /// <summary>Icons, Single click to open and Show version in title, the same for every panel.</summary>
    public GlobalLook Look { get; } = new GlobalLook();

    /// <summary>Creates an empty application view model.</summary>
    public AppViewModel() {
      // A look change shows on every open panel at once (clones share their panel's appearance).
      this.Look.PropertyChanged += (s, e) => {
        foreach (PanelViewModel window in this.Panels.ToList()) {
          window.Appearance?.LookChanged(e.PropertyName);
        }
      };
    }

    #region Methods
    /// <summary>Opens the welcome note of a brand-new database, once.</summary>
    public void OpenFirstStartNote() {
      ShortcutViewModel note = this.FirstStartNote;
      this.FirstStartNote = null;
      if (note != null) {
        ShortcutViewModel.OpenNoteEditor?.Invoke(note);
      }
    }
    /// <summary>Creates a new panel in the database, adds its view model to Panels and returns it.</summary>
    public PanelViewModel AddPanel(string screenDeviceName, long left, long top) {
      // Create the new MDSHO window into the database. While every panel is blurred, a new one is too.
      Panel panelRecord;
      using (ITransactionScope tx = DataStore.BeginTransaction()) {
        panelRecord = DataStore.Panels.Create(screenDeviceName, left, top);
        if (this.AreAllPanelsBlurred) {
          panelRecord.NameBlur = NameBlurs.Blurred;
          DataStore.Panels.UpdateNameBlur(panelRecord.ID, panelRecord.NameBlur);
        }
        tx.Commit();
      }
      // Get the view model for the newly created MDSHO window.
      PanelViewModel panel = ViewModelFactory.PanelToViewModel(this, panelRecord);
      // Add the view model into the AppViewModel Windows list.
      this.Panels.Add(panel);
      //
      return panel;
    }
    /// <summary>
    /// Bring panels to this screen: gathers every panel and clone to the middle of <paramref name="screen"/> at the
    /// initial size, each one slightly offset from the previous, so none is lost off screen.
    /// </summary>
    public void BringPanels(MDSHO.Common.ScreenInfo screen) {
      // Bounds in DIPs (screen bounds are physical pixels).
      MDSHO.Common.ScreenRect bounds = screen.BoundsDip;
      int offset = 0;
      const int offsetStep = 40;
      // Saved too (one transaction), so a restart opens them where they were found, not off screen again.
      using (ITransactionScope tx = DataStore.BeginTransaction()) {
        foreach (PanelViewModel panel in this.Panels) {
          PlaceFoundPanel(panel, bounds, offset, screen.DeviceName);
          offset += offsetStep;
          foreach (PanelViewModel clone in panel.Clones) {
            PlaceFoundPanel(clone, bounds, offset, screen.DeviceName);
            offset += offsetStep;
          }
        }
        tx.Commit();
      }
    }
    private static void PlaceFoundPanel(PanelViewModel window, MDSHO.Common.ScreenRect bounds, int offset, string screenDeviceName) {
      window.Width = MDSHO.Common.AppConstants.InitialPanelWidth;
      window.Height = MDSHO.Common.AppConstants.InitialPanelHeight;
      window.Left = (int)bounds.Left + (((int)bounds.Width - (int)window.Width) / 2) + offset;
      window.Top = (int)bounds.Top + (((int)bounds.Height - (int)window.Height) / 2) + offset;
      window.ScreenDeviceName = screenDeviceName;
      // The same saves as moving (position and screen) and centring (position and size) a window by hand.
      if (window.IsClone) {
        DataStore.Clones.UpdateLeftTopWidthHeight(window.ID, window.Left, window.Top, window.Width, window.Height);
        DataStore.Clones.UpdateLeftTopScreenDeviceName(window.ID, window.Left, window.Top, screenDeviceName);
      } else {
        DataStore.Panels.UpdateLeftTopWidthHeight(window.ID, window.Left, window.Top, window.Width, window.Height);
        DataStore.Panels.UpdateLeftTopScreenDeviceName(window.ID, window.Left, window.Top, screenDeviceName);
      }
    }
    /// <summary>
    /// Shows changes another PC sent (on the UI thread, after they are saved): a removed panel closes, an added one opens
    /// and a changed one shows its new look and buttons. Notes of buttons that are gone close; groups keep this PC's
    /// open or closed state.
    /// </summary>
    /// <param name="result">What the sync round changed.</param>
    /// <param name="show">Opens the view of a new panel.</param>
    /// <param name="close">Closes the view of a panel (and is called for each of its clones).</param>
    public void ApplySync(SyncResult result, System.Action<PanelViewModel> show, System.Action<PanelViewModel> close) {
      Dictionary<long, Panel> records = new Dictionary<long, Panel>();
      foreach (Panel record in DataStore.Panels.LoadAll()) {
        records[record.ID] = record;
      }
      HashSet<long> buttons = null;
      foreach (long id in result.RemovedPanels) {
        PanelViewModel window = FindPanel(id);
        if (window == null) {
          continue;
        }
        foreach (PanelViewModel clone in new List<PanelViewModel>(window.Clones)) {
          close(clone);
        }
        window.IsRemovedBySync = true;
        close(window);
        Panels.Remove(window);
        // Buttons that moved to another panel in the same round live on there: only the deleted ones close their notes.
        buttons = buttons ?? new HashSet<long>(DataStore.Shortcuts.GetAll().Select(s => s.ID));
        foreach (ShortcutViewModel gone in Tree(window.RootShortcuts)) {
          ForgetDeleted(gone);
          if (!buttons.Contains(gone.ID)) {
            ShortcutViewModel.NotesDeleted?.Invoke(gone);
          }
        }
      }
      foreach (long id in result.ChangedPanels) {
        PanelViewModel window = FindPanel(id);
        if (window != null && records.TryGetValue(id, out Panel record)) {
          Reload(window, record);
        }
      }
      foreach (long id in result.AddedPanels) {
        if (FindPanel(id) == null && records.TryGetValue(id, out Panel record)) {
          PanelViewModel window = ViewModelFactory.PanelToViewModel(this, record);
          Panels.Add(window);
          show(window);
        }
      }
      TellNameBlursChanged();
    }

    private PanelViewModel FindPanel(long id) {
      foreach (PanelViewModel window in Panels) {
        if (!window.IsClone && window.ID == id) {
          return window;
        }
      }
      return null;
    }

    /// <summary>The view models of a button in the panels: one, or none when it is not shown.</summary>
    public IEnumerable<ShortcutViewModel> FindButtons(long id) => Panels.Where(p => !p.IsClone).SelectMany(p => Tree(p.RootShortcuts)).Where(s => s.ID == id);

    // Every button of a tree.
    private static List<ShortcutViewModel> Tree(IEnumerable<ShortcutViewModel> roots) {
      List<ShortcutViewModel> all = new List<ShortcutViewModel>();
      Stack<ShortcutViewModel> todo = new Stack<ShortcutViewModel>(roots);
      while (todo.Count > 0) {
        ShortcutViewModel s = todo.Pop();
        all.Add(s);
        foreach (ShortcutViewModel child in s.Children) {
          todo.Push(child);
        }
      }
      return all;
    }

    // The panel's look from its record, and its buttons built again (the clones share the same list).
    private void Reload(PanelViewModel window, Panel record) {
      PanelAppearance a = window.Appearance;
      a.Title = record.Title;
      a.BorderColor = MDSHO.Common.ColorConversions.NormalizeHex(record.BorderColor);
      a.BackgroundColor = MDSHO.Common.ColorConversions.NormalizeHex(record.BackgroundColor);
      a.TextColor = MDSHO.Common.ColorConversions.NormalizeHex(record.TextColor);
      a.TitleBackgroundColor = MDSHO.Common.ColorConversions.NormalizeHex(record.TitleBackgroundColor);
      a.TitleTextColor = MDSHO.Common.ColorConversions.NormalizeHex(record.TitleTextColor);
      a.Notes = record.Notes;
      a.NameBlur = record.NameBlur;
      List<ShortcutViewModel> before = Tree(window.RootShortcuts);
      ObservableCollection<ShortcutViewModel> fresh = ViewModelFactory.RootShortcutsToViewModels(this, record.RootShortcuts);
      HashSet<long> still = new HashSet<long>();
      foreach (ShortcutViewModel s in Tree(fresh)) {
        still.Add(s.ID);
      }
      window.RootShortcuts.Clear();
      foreach (ShortcutViewModel s in fresh) {
        window.RootShortcuts.Add(s);
      }
      foreach (ShortcutViewModel old in before) {
        // A cut or copied button now has a new view model: forget it rather than paste an old one.
        ForgetDeleted(old);
        if (!still.Contains(old.ID)) {
          ShortcutViewModel.NotesDeleted?.Invoke(old);
        }
      }
    }

    /// <summary>True when every panel is blurred.</summary>
    public bool AreAllPanelsBlurred => this.Panels.Count > 0 && this.Panels.All(p => p.IsNameBlurred);
    /// <summary>Raised after names were blurred, unblurred or moved, or sync changed the panels. Windows with a name follow it.</summary>
    public event System.Action NameBlursChanged;
    internal void TellNameBlursChanged() => NameBlursChanged?.Invoke();
    /// <summary>The menu text for all panels: "Blur" while any panel is not blurred, else "Unblur".</summary>
    public string BlurAllMenuText => ShortcutViewModel.BlurText(this.AreAllPanelsBlurred);
    /// <summary>Blur or Unblur on every panel.</summary>
    public void SetAllPanelsBlurred(bool blurred) => PanelViewModel.SetNamesBlurred(this.Panels.ToList(), blurred);

    /// <summary>Number of panels (clones not counted).</summary>
    public int CountPanels() {
      int counter = 0;
      foreach (PanelViewModel panel in Panels) {
        if (!panel.IsClone) {
          counter += 1;
        }
      }
      return counter;
    }
    /// <summary>Remembers a shortcut to move on the next paste, and where it came from.</summary>
    public void CutShortcut(ShortcutViewModel copiedShortcut, ShortcutViewModel cutFromParentShortcut, PanelViewModel cutFromParentPanel) {
      this.copiedShortcut = copiedShortcut;
      this.cutFromParentShortcut = cutFromParentShortcut;
      this.cutFromParentPanel = cutFromParentPanel;
      this.isCut = true;
      NotifyPasteTargetsChanged();
    }
    /// <summary>Remembers a shortcut to copy on the next paste.</summary>
    public void CopyShortcut(ShortcutViewModel copiedShortcut) {
      this.copiedShortcut = copiedShortcut;
      this.isCut = false;
      NotifyPasteTargetsChanged();
    }
    /// <summary>True when the remembered shortcut may be pasted into the given group (a cut group cannot go into itself or its own children).</summary>
    public bool CanPasteTo(ShortcutViewModel pasteToParentShortcut) {
      if (this.copiedShortcut == null) {
        return false;
      }
      // A cut shortcut cannot be pasted into itself or into one of its descendants (it would create a cycle).
      if (this.isCut && pasteToParentShortcut != null && IsSelfOrDescendant(this.copiedShortcut, pasteToParentShortcut)) {
        return false;
      }
      return true;
    }
    /// <summary>
    /// Forgets the cut or copied shortcut when it, or a group it is in, was just deleted, so Paste cannot bring back a
    /// deleted item (or copy one whose files are gone).
    /// </summary>
    public void ForgetDeleted(ShortcutViewModel deleted) {
      if (this.copiedShortcut == null || deleted == null || !IsSelfOrDescendant(deleted, this.copiedShortcut)) {
        return;
      }
      this.copiedShortcut = null;
      this.cutFromParentShortcut = null;
      this.cutFromParentPanel = null;
      this.isCut = false;
      NotifyPasteTargetsChanged();
    }
    private static bool IsSelfOrDescendant(ShortcutViewModel rootShortcut, ShortcutViewModel shortcut) {
      // Walk the subtree of rootShortcut (iteratively, any depth) looking for shortcut.
      Stack<ShortcutViewModel> stack = new Stack<ShortcutViewModel>();
      stack.Push(rootShortcut);
      while (stack.Count > 0) {
        ShortcutViewModel current = stack.Pop();
        if (ReferenceEquals(current, shortcut) || current.ID == shortcut.ID) {
          return true;
        }
        foreach (ShortcutViewModel child in current.Children) {
          stack.Push(child);
        }
      }
      return false;
    }
    /// <summary>Pastes the remembered shortcut into a group or onto a panel root: moves it after a cut, copies it (with its files) after a copy.</summary>
    public void PasteShortcut(ShortcutViewModel pasteToParentShortcut, PanelViewModel pasteToParentPanel) {
      if (!this.CanPasteTo(pasteToParentShortcut)) {
        // Invalid target (e.g. cut group pasted into itself or a descendant): do nothing and keep the clipboard.
        return;
      }
      if (this.copiedShortcut != null) {
        if (this.isCut) {
          // Cut: the parent change and the position renumbering are one transaction; the collections change only after it committed.
          // Where the item is now: it may have been dragged elsewhere since it was cut.
          IList sourceList = (IList)this.copiedShortcut.ParentShortcut?.Children ?? this.copiedShortcut.ParentPanel?.RootShortcuts;
          if (sourceList != null) {
            // Found from the item itself.
          } else if (cutFromParentShortcut != null && cutFromParentPanel == null) {
            sourceList = cutFromParentShortcut.Children;
          } else if (cutFromParentShortcut == null && cutFromParentPanel != null) {
            sourceList = cutFromParentPanel.RootShortcuts;
          }
          ShortcutViewModel[] moved = new[] { this.copiedShortcut };
          if (pasteToParentShortcut != null && pasteToParentPanel == null) {
            // Paste to Shortcut.
            ViewModelFactory.ApplyShortcutMove(sourceList, pasteToParentShortcut.Children, pasteToParentShortcut.Children.Count, pasteToParentShortcut, null, moved, null);
          } else if (pasteToParentShortcut == null && pasteToParentPanel != null) {
            // Paste to Window (a clone pastes into its parent window).
            PanelViewModel targetPanel = (pasteToParentPanel.IsClone) ? pasteToParentPanel.ParentPanel : pasteToParentPanel;
            ViewModelFactory.ApplyShortcutMove(sourceList, pasteToParentPanel.RootShortcuts, pasteToParentPanel.RootShortcuts.Count, null, targetPanel, moved, null);
          }
        } else {
          // Copy: the whole subtree is inserted in one transaction; it is added to the collection only after it committed.
          if (pasteToParentShortcut != null && pasteToParentPanel == null) {
            // Paste to Shortcut.
            ShortcutViewModel deepCloneShortcut;
            using (var tx = DataStore.BeginTransaction()) {
              deepCloneShortcut = ViewModelFactory.CopyShortcut(copiedShortcut, pasteToParentShortcut, pasteToParentPanel);
              tx.Commit();
            }
            pasteToParentShortcut.Children.Add(deepCloneShortcut);
          } else if (pasteToParentShortcut == null && pasteToParentPanel != null) {
            // Paste to Window.
            PanelViewModel toParentPanel = (pasteToParentPanel.IsClone) ? pasteToParentPanel.ParentPanel : pasteToParentPanel;
            ShortcutViewModel deepCloneShortcut;
            using (var tx = DataStore.BeginTransaction()) {
              deepCloneShortcut = ViewModelFactory.CopyShortcut(copiedShortcut, pasteToParentShortcut, toParentPanel);
              tx.Commit();
            }
            toParentPanel.RootShortcuts.Add(deepCloneShortcut);
          }
        }
      }
      // Reset.
      this.copiedShortcut = null;
      this.cutFromParentShortcut = null;
      this.cutFromParentPanel = null;
      this.isCut = false;
      NotifyPasteTargetsChanged();
    }
    /// <summary>
    /// Puts a copy of a button or group (with what is in it) right below it, in the same group or panel. What was cut or
    /// copied stays ready to paste.
    /// </summary>
    public void DuplicateShortcut(ShortcutViewModel shortcut) {
      ShortcutViewModel group = shortcut.ParentShortcut;
      PanelViewModel panel = group == null ? shortcut.ParentPanel : null;
      IList list = (IList)group?.Children ?? panel?.RootShortcuts;
      int index = list?.IndexOf(shortcut) ?? -1;
      if (index < 0) {
        // Deleted meanwhile.
        return;
      }
      ViewModelFactory.ApplyShortcutMove(null, list, index + 1, group, panel, new ShortcutViewModel[0],
        created => created.Add(ViewModelFactory.CopyShortcut(shortcut, group, panel)));
    }
    /// <summary>
    /// Tells every Paste command (each panel, clone and group) to ask again whether it can run. Called when the cut or
    /// copied shortcut changes and after a move, so Paste menu items enable and disable at once.
    /// </summary>
    public void NotifyPasteTargetsChanged() {
      Stack<ShortcutViewModel> groups = new Stack<ShortcutViewModel>();
      foreach (PanelViewModel window in this.Panels) {
        window.PasteShortcutCommand.NotifyCanExecuteChanged();
        foreach (PanelViewModel clone in window.Clones) {
          clone.PasteShortcutCommand.NotifyCanExecuteChanged();
        }
        foreach (ShortcutViewModel shortcut in window.RootShortcuts) {
          groups.Push(shortcut);
        }
      }
      while (groups.Count > 0) {
        ShortcutViewModel shortcut = groups.Pop();
        if (!shortcut.IsGroup) {
          continue;
        }
        shortcut.PasteShortcutCommand.NotifyCanExecuteChanged();
        foreach (ShortcutViewModel child in shortcut.Children) {
          groups.Push(child);
        }
      }
    }
    #endregion Methods


  }

}