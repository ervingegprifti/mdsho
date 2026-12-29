using System.Collections.Generic;

namespace MDSHO.Core {

  /// <summary>
  /// Persistence of <see cref="Shortcut"/> (Shortcuts table). A shortcut belongs either to a window (root shortcut:
  /// ParentWindowID set) or to a group (ParentShortcutID set), never both. Siblings are ordered by SortKey, then SyncId.
  /// Returned entities have an empty <see cref="Shortcut.Shortcuts"/> list; whole trees come from <see cref="IPanelRepository.LoadAll()"/>.
  /// </summary>
  public interface IShortcutRepository {
    /// <summary>The shortcut row or null.</summary>
    Shortcut Get(long id);
    /// <summary>All shortcut rows (flat, without children).</summary>
    List<Shortcut> GetAll();
    /// <summary>Root shortcuts of a window in order (SortKey, then SyncId).</summary>
    List<Shortcut> GetRoots(long parentWindowID);
    /// <summary>Children of a group in order (SortKey, then SyncId).</summary>
    List<Shortcut> GetChildren(long parentShortcutID);

    /// <summary>Inserts the shortcut exactly as given (its ID, SyncId, SortKey and change record too when set, e.g. on import; otherwise a new ID and SyncId, a key after the last sibling and a new change record), sets <see cref="Shortcut.ID"/> and returns it.</summary>
    long Add(Shortcut shortcut);
    /// <summary>Inserts a copy of all the fields of the template as the last sibling under its parent (the template's ID, SyncId, SortKey and change record are ignored).</summary>
    Shortcut Append(Shortcut template);
    /// <summary>Appends a new empty group named "New group".</summary>
    Shortcut CreateGroup(long? parentShortcutID, long? parentWindowID);
    /// <summary>Appends a new shortcut.</summary>
    Shortcut Create(long? parentShortcutID, long? parentWindowID, string name, string target, string ext, string guid);
    /// <summary>Appends a new run-command shortcut named "New command".</summary>
    Shortcut CreateProcessCommand(long? parentShortcutID, long? parentWindowID);
    /// <summary>Appends a new empty note named "New note".</summary>
    Shortcut CreateNote(long? parentShortcutID, long? parentWindowID);
    /// <summary>Adds an empty snippet named "New snippet" as the last child.</summary>
    Shortcut CreateSnippet(long? parentShortcutID, long? parentWindowID);
    /// <summary>Adds a new hotkey named "New hotkey" (no keys, no app, tell me when closed) as the last child of the parent.</summary>
    Shortcut CreateHotkey(long? parentShortcutID, long? parentWindowID);
    /// <summary>Writes every column of the row.</summary>
    void Update(Shortcut shortcut);
    /// <summary>Deletes the shortcut; its descendants are deleted by the database (cascade).</summary>
    void Delete(long id);

    /// <summary>Moves the shortcut into a group (null = not in a group).</summary>
    void UpdateParentShortcutID(long id, long? parentShortcutID);
    /// <summary>Moves the shortcut to the root of a window (null = not at a window root).</summary>
    void UpdateParentWindowID(long id, long? parentWindowID);
    /// <summary>Moves the shortcut in one statement; exactly one of the two parents must be set.</summary>
    void UpdateParentShortcutIDAndParentWindowID(long id, long? parentShortcutID, long? parentWindowID);
    /// <summary>Saves the name.</summary>
    void UpdateName(long id, string name);
    /// <summary>Saves whether the group is open.</summary>
    void UpdateIsGroupExpanded(long id, bool isGroupExpanded);
    /// <summary>Saves whether the shortcut is marked.</summary>
    void UpdateIsMarked(long id, bool isMarked);
    /// <summary>Saves the mark colour.</summary>
    void UpdateMarkColor(long id, string markColor);
    /// <summary>Saves the comment.</summary>
    void UpdateComment(long id, string comment);
    /// <summary>Saves the text of a note.</summary>
    void UpdateNoteText(long id, string noteText);
    /// <summary>Saves the text of a snippet (null is saved as empty).</summary>
    void UpdateSnippetText(long id, string snippetText);
    /// <summary>Saves a hotkey's keys, app, window title part, what to do when closed (0 tell me, 1 start it) and its path on this PC.</summary>
    void UpdateHotkey(long id, string keys, string app, string windowTitle, long whenClosed, string appPath);
    /// <summary>Saves only where the hotkey's app is on this PC (a local column: no change of the button).</summary>
    void UpdateHotkeyAppPath(long id, string appPath);
    /// <summary>Saves the font of a note's or snippet's text (null = Courier New).</summary>
    void UpdateTextFont(long id, string font);
    /// <summary>Saves the font of a button's comment; null means Courier New.</summary>
    void UpdateCommentFont(long id, string font);
    /// <summary>Saves the text size of a button's comment in whole points (0 = 12 pt).</summary>
    void UpdateCommentFontSize(long id, long points);
    /// <summary>Saves the text size of a snippet in whole points (0 = 12 pt).</summary>
    void UpdateTextFontSize(long id, long points);
    /// <summary>Saves a note's colour highlights, kept apart from its text (null = none).</summary>
    void UpdateNoteHighlights(long id, string highlights);
    /// <summary>Saves a note's redacted words (see <see cref="NoteRedactions"/>).</summary>
    void UpdateNoteRedactions(long id, string redactions);
    /// <summary>Saves whether a note's bars are all the same length.</summary>
    void UpdateNoteSameLengthBars(long id, bool sameLength);
    /// <summary>Saves whether the name is blurred (see <see cref="NameBlurs"/>).</summary>
    void UpdateNameBlur(long id, long nameBlur);
    /// <summary>Saves what is known about the file or folder it opens (see <see cref="TargetStates"/>).</summary>
    void UpdateTargetState(long id, long targetState);
    /// <summary>Saves the More options settings of the note's or snippet's text, or of the comment.</summary>
    void UpdateViewOptions(long id, bool comment, TextViewOptions options);
    /// <summary>Saves the five colours of a note's window (empty = the default colour).</summary>
    void UpdateNoteColors(long id, string border, string titleBackground, string titleText, string background, string text);
    /// <summary>
    /// Saves the list as the order of these siblings in one transaction (all or nothing). Only the keys that must
    /// change do: the longest run already in order keeps its keys, every other button gets a key between its neighbours.
    /// </summary>
    void UpdatePositions(IEnumerable<long> orderedShortcutIDs);
    /// <summary>Saves the program of a command shortcut.</summary>
    void UpdateProcessFileName(long id, string processFileName);
    /// <summary>Saves the arguments of a command shortcut.</summary>
    void UpdateProcessArguments(long id, string processArguments);
    /// <summary>Saves whether a command shortcut runs as administrator.</summary>
    void UpdateProcessRunAsAdmin(long id, bool processRunAsAdmin);
    /// <summary>Saves the working folder of a command shortcut (empty = none).</summary>
    void UpdateProcessWorkingFolder(long id, string processWorkingFolder);
    /// <summary>Saves whether the Run command window wraps the command's arguments and Will run as.</summary>
    void UpdateProcessWrapText(long id, bool processWrapText);
    /// <summary>Saves whether a command shortcut hides its console window.</summary>
    void UpdateProcessRunHidden(long id, bool processRunHidden);
  }

}
