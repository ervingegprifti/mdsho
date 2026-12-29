using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MDSHO.Core {

  /// <summary>
  /// Represents an Shortcut database Shortcuts table record.
  /// </summary>
  public class Shortcut {
    #region PROPERTIES
    /// <summary>Database ID (primary key).</summary>
    public long ID { get; set; }
    /// <summary>
    /// The parent Shortcut ID of this Shortcut. If NULL then this is a Root Shortcut.
    /// </summary>
    public long? ParentShortcutID { get; set; }
    /// <summary>
    /// The window this Shortcut sits in directly (a root shortcut), otherwise NULL (database column ParentMDSHOWindowID, also the name used in export files).
    /// </summary>
    [JsonPropertyName("parentMDSHOWindowID")]
    public long? ParentWindowID { get; set; }
    /// <summary>The name shown for the shortcut.</summary>
    public string Name { get; set; }
    /// <summary>The file, folder, web address or command the shortcut opens.</summary>
    public string Target { get; set; }
    /// <summary>Extension of the shortcut file in the shortcuts folder (.lnk or .url).</summary>
    public string Ext { get; set; }
    /// <summary>Unique name (without extension) of the shortcut file in the shortcuts folder.</summary>
    public string Guid { get; set; }
    /// <summary>1 for a group (folder of shortcuts), otherwise 0.</summary>
    public long IsGroup { get; set; }
    /// <summary>1 when the group is open in the tree.</summary>
    public long IsGroupExpanded { get; set; }
    /// <summary>The comment on the shortcut, shown in its tooltip and edited in the Comment window.</summary>
    public string Comment { get; set; }
    /// <summary>1 when the shortcut is marked with a colour.</summary>
    public long IsMarked { get; set; }
    /// <summary>The mark colour as #AARRGGBB text.</summary>
    public string MarkColor { get; set; }
    /// <summary>
    /// Order among the siblings: a text sort key (see MDSHO.Common.SortKeys), compared ordinally; equal keys are ordered
    /// by <see cref="SyncId"/>. Empty in older export files, which carry a Position number instead.
    /// </summary>
    public string SortKey { get; set; } = "";
    /// <summary>1 when the shortcut runs a command instead of opening a file.</summary>
    public long IsProcessCommand { get; set; }
    /// <summary>Program to run for a command shortcut.</summary>
    public string ProcessFileName { get; set; }
    /// <summary>Arguments for the program of a command shortcut.</summary>
    public string ProcessArguments { get; set; }
    /// <summary>1 when the run command starts as administrator, otherwise 0 (also 0 when an older export file has no value).</summary>
    public long ProcessRunAsAdmin { get; set; }
    /// <summary>Folder the run command starts in; empty = none (also empty when an older export file has no value).</summary>
    public string ProcessWorkingFolder { get; set; } = "";
    /// <summary>1 when the Run command window wraps the arguments and Will run as, otherwise 0 (also 0 when an older export file has no value).</summary>
    public long ProcessWrapText { get; set; }
    /// <summary>1 when the run command hides its console window, otherwise 0 (also 0 when an older export file has no value).</summary>
    public long ProcessRunHidden { get; set; }
    /// <summary>1 when the button is a note (its text is <see cref="NoteText"/>), otherwise 0 (also 0 when an older export file has no value).</summary>
    public long IsNote { get; set; }
    /// <summary>The text of a note button; empty for other buttons (also empty when an older export file has no value).</summary>
    public string NoteText { get; set; } = "";
    /// <summary>Border colour of the note's window (#AARRGGBB); empty = the default colour. Also empty in older export files.</summary>
    public string NoteBorderColor { get; set; } = "";
    /// <summary>Title bar background colour of the note's window; empty = the default colour.</summary>
    public string NoteTitleBackgroundColor { get; set; } = "";
    /// <summary>Title text colour of the note's window; empty = the default colour.</summary>
    public string NoteTitleTextColor { get; set; } = "";
    /// <summary>Background colour of the note's window; empty = the default colour.</summary>
    public string NoteBackgroundColor { get; set; } = "";
    /// <summary>Text colour of the note's window; empty = the default colour.</summary>
    public string NoteTextColor { get; set; } = "";
    /// <summary>1 when the button is a snippet (its text is <see cref="SnippetText"/>), otherwise 0 (also 0 when an older export file has no value).</summary>
    public long IsSnippet { get; set; }
    /// <summary>The text a snippet pastes; empty for other buttons (also empty when an older export file has no value).</summary>
    public string SnippetText { get; set; } = "";
    /// <summary>1 when the button is a hotkey (it sends <see cref="HotkeyKeys"/> to <see cref="HotkeyApp"/>), otherwise 0 (also 0 when an older export file has no value).</summary>
    public long IsHotkey { get; set; }
    /// <summary>The keys a hotkey sends, as text such as "Alt+O"; empty for none and for other buttons.</summary>
    public string HotkeyKeys { get; set; } = "";
    /// <summary>The app a hotkey sends its keys to, by program name such as "scrcpy.exe"; empty for other buttons.</summary>
    public string HotkeyApp { get; set; } = "";
    /// <summary>A part of the title of the hotkey's window, to pick one of the app's windows; empty = its most recent one.</summary>
    public string HotkeyWindowTitle { get; set; } = "";
    /// <summary>What a hotkey does when its app isn't open: 0 = tell me, 1 = start it, then send.</summary>
    public long HotkeyWhenClosed { get; set; }
    /// <summary>Where the hotkey's app is on this PC (to start it); empty when not known. Never synced.</summary>
    public string HotkeyAppPath { get; set; } = "";
    /// <summary>The font of a note's or snippet's text (see <see cref="NoteFonts"/>); Courier New also when an older export file has no value.</summary>
    public string TextFont { get; set; } = NoteFonts.Default;
    /// <summary>The font of the comment's text (Courier New by default).</summary>
    public string CommentFont { get; set; } = NoteFonts.Default;
    /// <summary>The size of the comment's text in whole points; 0 = 12 pt.</summary>
    public long CommentFontSize { get; set; }
    /// <summary>The size of a snippet's text in whole points; 0 = 12 pt (a note keeps its size with its window).</summary>
    public long TextFontSize { get; set; }
    /// <summary>A note's saved colour highlights: terms and colours as JSON, "" for none (see NoteHighlights in MDSHO.Common).</summary>
    public string NoteHighlights { get; set; } = "";
    /// <summary>A note's redacted words as a JSON list, "" for none (see <see cref="Core.NoteRedactions"/>); its text stays as it is.</summary>
    public string NoteRedactions { get; set; } = "";
    /// <summary>1 when the bars over the redacted words are all the same length, so they don't tell how long a word is (on for new notes and older export files).</summary>
    public long NoteSameLengthBars { get; set; } = 1;
    /// <summary>1 when the note's or snippet's window shades the caret's line (on for new items and older export files).</summary>
    public long TextCurrentLine { get; set; } = 1;
    /// <summary>1 when the note's or snippet's highlights match whole words only.</summary>
    public long TextWholeWords { get; set; }
    /// <summary>1 when the note's or snippet's highlights match the case.</summary>
    public long TextMatchCase { get; set; }
    /// <summary>1 when the snippet's text wraps (a note keeps its wrap with its window place).</summary>
    public long TextWrapText { get; set; }
    /// <summary>1 when the Comment window shades the caret's line (on for new items and older export files).</summary>
    public long CommentCurrentLine { get; set; } = 1;
    /// <summary>1 when the comment's highlights match whole words only.</summary>
    public long CommentWholeWords { get; set; }
    /// <summary>1 when the comment's highlights match the case.</summary>
    public long CommentMatchCase { get; set; }
    /// <summary>1 when the comment's text wraps.</summary>
    public long CommentWrapText { get; set; }
    /// <summary>1 when the note's window shows paragraph marks (· space, → tab, ¶ line end, ↵ wrapped line); only notes have them.</summary>
    public long NoteShowMarks { get; set; }
    /// <summary>Whether the name is blurred on this PC (see <see cref="NameBlurs"/>).</summary>
    public long NameBlur { get; set; }
    /// <summary>What is known on this PC about the file or folder it opens (see <see cref="TargetStates"/>).</summary>
    public long TargetState { get; set; }
    /// <summary>The fixed ID that names this button on every PC (a GUID); it never changes. Empty in older export files.</summary>
    public string SyncId { get; set; } = "";
    /// <summary>When a synced field last changed: UTC milliseconds since 1970 (0 in older export files).</summary>
    public long ChangedAt { get; set; }
    /// <summary>The DeviceId of the PC that made that change.</summary>
    public string ChangedBy { get; set; } = "";
    /// <summary>
    /// Children shortcuts.
    /// </summary>
    public List<Shortcut> Shortcuts { get; set; } = new List<Shortcut>();
    #endregion PROPERTIES

    /// <summary>Parameterless constructor for the data layer (row mapping) and serialization.</summary>
    public Shortcut() { }

    /// <summary>Creates a shortcut record (the first overload gets a new ID from the database, the second keeps the given ID).</summary>
    public Shortcut(long? parentShortcutID, long? parentWindowID, string name, string target, string ext, string guid, long isGroup, long isGroupExpanded, string comment, long isMarked, string markColor, long isProcessCommand, string processFileName, string processArguments, long processRunAsAdmin = 0, string processWorkingFolder = "", long isNote = 0, string noteText = "") :
      this (id: 0, parentShortcutID, parentWindowID, name, target, ext, guid, isGroup, isGroupExpanded, comment, isMarked, markColor, isProcessCommand, processFileName, processArguments, processRunAsAdmin, processWorkingFolder, isNote, noteText) { }

    /// <summary>Creates a shortcut record (the first overload gets a new ID from the database, the second keeps the given ID).</summary>
    public Shortcut(long id, long? parentShortcutID, long? parentWindowID, string name, string target, string ext, string guid, long isGroup, long isGroupExpanded, string comment, long isMarked, string markColor, long isProcessCommand, string processFileName, string processArguments, long processRunAsAdmin = 0, string processWorkingFolder = "", long isNote = 0, string noteText = "") {
      this.ID = id;
      this.ParentShortcutID = parentShortcutID;
      this.ParentWindowID = parentWindowID;
      this.Name = name;
      this.Target = target;
      this.Ext = ext;
      this.Guid = guid;
      this.IsGroup = isGroup;
      this.IsGroupExpanded = isGroupExpanded;
      this.Comment = comment;
      this.IsMarked = isMarked;
      this.MarkColor = markColor;
      this.IsProcessCommand = isProcessCommand;
      this.ProcessFileName = processFileName;
      this.ProcessArguments = processArguments;
      this.ProcessRunAsAdmin = processRunAsAdmin;
      this.ProcessWorkingFolder = processWorkingFolder;
      this.IsNote = isNote;
      this.NoteText = noteText ?? "";
    }
  }

}