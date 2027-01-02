using System;
using System.Linq;
using System.Collections.ObjectModel;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Common;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;


namespace MDSHO.ViewModels {

  /// <summary>Which text of a button: a note's, a snippet's or the comment.</summary>
  public enum ShortcutTextKind {
    /// <summary>A note's text.</summary>
    Note,
    /// <summary>A snippet's text.</summary>
    Snippet,
    /// <summary>The comment.</summary>
    Comment
  }

  /// <summary>Which text field of a shortcut is being edited in place.</summary>
  public enum EditField {
    /// <summary>Nothing is being edited.</summary>
    None,
    /// <summary>The name.</summary>
    Name,
    /// <summary>The program of a command shortcut.</summary>
    ProcessFileName,
    /// <summary>The arguments of a command shortcut.</summary>
    ProcessArguments
  }

  /// <summary>What a shortcut points at; picks the glyph of its first icon (the colour is always the window text colour).</summary>
  public enum ShortcutTargetKind {
    /// <summary>A folder.</summary>
    Folder,
    /// <summary>A file, or a target that is still being checked (network, removable or optical drive).</summary>
    File,
    /// <summary>A web address.</summary>
    WebLink,
    /// <summary>Runs a command.</summary>
    Command,
    /// <summary>A group of shortcuts.</summary>
    Group,
    /// <summary>A note button: its text is the note.</summary>
    Note,
    /// <summary>A file or folder path that does not exist (any more).</summary>
    Missing,
    /// <summary>A snippet: pastes its text.</summary>
    Snippet,
    /// <summary>A hotkey: sends keys to an app.</summary>
    Hotkey
  }

  /// <summary>
  /// Represents the ViewModel of a Shortcut object.
  /// </summary>
  public partial class ShortcutViewModel : ObservableObject {
    /// <summary>Folder check; replaceable so tests need no real folders.</summary>
    public static Func<string, bool> DirectoryExists { get; set; } = Directory.Exists;
    /// <summary>File check; replaceable so tests need no real files.</summary>
    public static Func<string, bool> FileExists { get; set; } = File.Exists;
    /// <summary>Looks at a slow place (network path) that was just opened off the UI thread; replaceable for tests.</summary>
    public static Action<Action> BackgroundRunner { get; set; } = a => System.Threading.Tasks.Task.Run(a);
    /// <summary>True when a path may be slow to check (network/removable/optical drive, UNC); errors count as slow. Replaceable for tests.</summary>
    public static Func<string, bool> IsSlowPath { get; set; } = path => {
      if (path.StartsWith("\\\\") || path.StartsWith("//")) { return true; }
      try {
        DriveType type = new DriveInfo(Path.GetPathRoot(path)).DriveType;
        return type != DriveType.Fixed && type != DriveType.Ram;
      } catch {
        return true;
      }
    };
    /// <summary>
    /// True when a Linux system (WSL) of that name is on this PC; "" asks for any. The app sets it at startup; tests
    /// replace it.
    /// </summary>
    public static Func<string, bool> WslDistroInstalled { get; set; } = name => true;
    private ShortcutTargetKind pathKind = ShortcutTargetKind.File;
    private long targetState;
    private long id;
    // The database saves of the observable properties below still happen in ShortcutViewModel_PropertyChanged, except
    // IsGroupExpanded, which saves in OnIsGroupExpandedChanged.
    /// <summary>The group this shortcut is in; null for a shortcut at the window root.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResolvedProcessArguments), nameof(ToolTipText), nameof(RunCommandError), nameof(HasRunCommandError))]
    private ShortcutViewModel parentShortcut;
    /// <summary>ID of the window the shortcut sits directly in, or null.</summary>
    [ObservableProperty]
    private long? parentWindowID;
    /// <summary>The name. A view shows <see cref="NameShown"/>, which leaves out a blurred one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameShown), nameof(SpokenName), nameof(BlurStandIn))]
    private string name;
    private string target;
    private string ext;
    private string guid;
    private bool isGroup;
    /// <summary>True when the group is open in the tree; changes are saved at once.</summary>
    [ObservableProperty]
    private bool isGroupExpanded;
    /// <summary>True while the item is selected in the tree.</summary>
    [ObservableProperty]
    private bool isSelected;
    /// <summary>The comment on the shortcut, edited in the Comment window and shown in the tooltip.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasComment), nameof(ShowToolTipComment), nameof(CommentPreview), nameof(CommentMoreLines), nameof(HasToolTip), nameof(ShowCommentDivider))]
    private string comment;
    /// <summary>True when the comment has more than spaces and new lines; the view then shows the comment marker.</summary>
    public bool HasComment => !string.IsNullOrWhiteSpace(this.comment);
    /// <summary>True when the button can have a comment: every button and group.</summary>
    public bool ShowComment => true;
    /// <summary>How many lines of a note, snippet or comment the tooltip shows; past that, a grey "… N more lines".</summary>
    public const int CommentPreviewLines = 10;
    /// <summary>The comment for the tooltip: at most <see cref="CommentPreviewLines"/> lines; null without a comment.</summary>
    public string CommentPreview {
      get {
        if (!this.ShowToolTipComment) {
          return null;
        }
        return string.Join(Environment.NewLine, PreviewLines(this.comment).Take(CommentPreviewLines));
      }
    }
    /// <summary>"… N more lines" ("… 1 more line") when the comment has more than <see cref="CommentPreviewLines"/>; else null.</summary>
    public string CommentMoreLines => this.ShowToolTipComment ? MoreLines(PreviewLines(this.comment).Length) : null;
    // The lines of a text with the blank lines at its start and end left out; none for a text of only spaces.
    private static string[] PreviewLines(string text) {
      if (string.IsNullOrWhiteSpace(text)) {
        return Array.Empty<string>();
      }
      return text.Trim().Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
    }
    // "… N more lines" for the lines past CommentPreviewLines, or null.
    private static string MoreLines(int count) {
      int more = count - CommentPreviewLines;
      return more <= 0 ? null : "… " + more + (more == 1 ? " more line" : " more lines");
    }
    // At most CommentPreviewLines lines, then a grey "… N more lines".
    private static List<ToolTipLine> TipLines(string text) {
      string[] lines = PreviewLines(NoteImageText.AsWords(text));
      List<ToolTipLine> tip = lines.Take(CommentPreviewLines).Select(l => new ToolTipLine(l)).ToList();
      string more = MoreLines(lines.Length);
      if (more != null) {
        tip.Add(new ToolTipLine(more, true));
      }
      return tip;
    }
    /// <summary>The grey label before the target or command line: "Opens:" for a link, file or folder, "Runs:" for a run command; else null.</summary>
    public string ToolTipLabel {
      get {
        if (this.isGroup || this.isNote || this.isSnippet || string.IsNullOrEmpty(this.ToolTipValue)) {
          return null;
        }
        if (this.isHotkey) {
          return "Sends:";
        }
        return this.isProcessCommand ? "Runs:" : "Opens:";
      }
    }
    /// <summary>The target or command line after <see cref="ToolTipLabel"/>; null for notes, snippets and groups.</summary>
    public string ToolTipValue {
      get {
        if (this.isGroup || this.isNote || this.isSnippet || this.IsNameBlurred || this.HidesCommandLine) {
          return null;
        }
        if (this.isHotkey) {
          return HotkeyTip();
        }
        string value = this.isProcessCommand ? this.CommandLineText : this.Target;
        return string.IsNullOrEmpty(value) ? null : value;
      }
    }
    /// <summary>True when the tooltip starts with "Opens:" or "Runs:" and the target or command line.</summary>
    public bool ShowToolTipTarget => this.ToolTipLabel != null;
    /// <summary>A snippet's grey "Double-click to paste:" ("Click to paste:" when one click opens); else null.</summary>
    public string ToolTipHint => this.isSnippet && !this.isGroup && !this.IsNameBlurred ? this.PasteHint + ":" : null;
    /// <summary>
    /// A note's or snippet's lines for the tooltip (each cut to one row by the view): at most
    /// <see cref="CommentPreviewLines"/>, then a grey "… N more lines"; a grey "(empty)" for an empty snippet. Empty for
    /// other buttons.
    /// </summary>
    public IReadOnlyList<ToolTipLine> ToolTipLines {
      get {
        if (this.IsNameBlurred) {
          return Array.Empty<ToolTipLine>();
        }
        if (this.isNote) {
          return TipLines(MDSHO.Core.NoteRedactions.Cover(this.noteText, this.redactedWords));
        }
        if (this.isSnippet && !this.isGroup) {
          List<ToolTipLine> lines = TipLines(this.snippetText);
          return lines.Count > 0 ? lines : new List<ToolTipLine> { new ToolTipLine("(empty)", true) };
        }
        return Array.Empty<ToolTipLine>();
      }
    }
    /// <summary>True when the tooltip has something to show: the part before the comment, the run command error, or the comment.</summary>
    public bool HasToolTip => !string.IsNullOrEmpty(this.ToolTipText) || this.ShowToolTipComment || this.ShowToolTipCommandError;
    /// <summary>True when something comes before the comment in the tooltip, so a separator goes above it.</summary>
    public bool ShowCommentDivider => (!string.IsNullOrEmpty(this.ToolTipText) || this.ShowToolTipCommandError) && this.ShowToolTipComment;
    /// <summary>The whole tooltip of a blurred button: its target, text or comment could tell what it is.</summary>
    public const string BlurredToolTip = "Blurred. To show it, right-click and choose Unblur.";
    /// <summary><see cref="BlurredToolTip"/> while the name is blurred, else null.</summary>
    public string ToolTipBlurred => this.IsNameBlurred ? BlurredToolTip : null;
    /// <summary>True when the tooltip shows the comment.</summary>
    public bool ShowToolTipComment => this.HasComment && !this.IsNameBlurred;
    /// <summary>The run command's error for the tooltip, or null.</summary>
    public string ToolTipCommandError => this.IsNameBlurred ? null : this.RunCommandError;
    /// <summary>True when the tooltip shows the run command's error.</summary>
    public bool ShowToolTipCommandError => this.ToolTipCommandError != null;
    // A command can take values from the name of its group, so its command line would tell a blurred one.
    private bool HidesCommandLine => this.isProcessCommand && this.parentShortcut?.IsNameBlurred == true;
    /// <summary>True when the shortcut carries a colour mark.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowMark))]
    private bool isMarked;
    /// <summary>The mark colour.</summary>
    [ObservableProperty]
    private string markColor;
    private bool isProcessCommand;
    private bool isNote;
    private bool isSnippet;
    private bool isHotkey;
    private HotkeyButton hotkey = HotkeyButton.Empty;
    /// <summary>The text of a snippet (empty for other buttons). Saved at once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToolTipText))]
    [NotifyCanExecuteChangedFor(nameof(SetNameTheSameAsValueCommand))]
    private string snippetText;
    /// <summary>The text of a note button (empty for other buttons).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToolTipText))]
    private string noteText;
    /// <summary>Program run by a command shortcut.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Target), nameof(ResolvedProcessArguments), nameof(ToolTipText))]
    [NotifyCanExecuteChangedFor(nameof(SetNameTheSameAsValueCommand))]
    private string processFileName;
    /// <summary>Arguments of the program of a command shortcut.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Target), nameof(ResolvedProcessArguments), nameof(ToolTipText), nameof(RunCommandError), nameof(HasRunCommandError))]
    [NotifyCanExecuteChangedFor(nameof(SetNameTheSameAsValueCommand))]
    private string processArguments;
    /// <summary>True when the run command always starts as administrator; saved at once.</summary>
    [ObservableProperty]
    private bool processRunAsAdmin;
    /// <summary>True when the Run command window wraps the arguments and Will run as; saved at once.</summary>
    [ObservableProperty]
    private bool processWrapText;
    /// <summary>True when the run command hides its console window; saved at once.</summary>
    [ObservableProperty]
    private bool processRunHidden;
    private string processWorkingFolder = "";
    private ObservableCollection<ShortcutViewModel> shortcuts = new ObservableCollection<ShortcutViewModel>();
    private bool suppressParentSave;
    private EditField editField;
    /// <summary>Text being edited; the edit box binds to this. Written to the field only by CommitEdit.</summary>
    [ObservableProperty]
    private string editText;

    #region PROPERTIES
    /// <summary>The application view model this shortcut belongs to.</summary>
    public AppViewModel AppViewModel { get; private set; }
    /// <summary>The window this shortcut sits directly in; null when it is inside a group.</summary>
    public PanelViewModel ParentPanel {
      get {
        if (parentWindowID != null) {
          foreach (PanelViewModel panel in this.AppViewModel.Panels) {
            if (panel.ID == this.parentWindowID) {
              return panel;
            }
          }
        }
        return null;
      }
    }
    /// <summary>The real window the shortcut belongs to, found by walking up through its groups.</summary>
    public PanelViewModel OwningPanel {
      get {
        return ViewModelFactory.GetOwningPanel(this);
      }
    }
    /// <summary>Database ID.</summary>
    public long ID { get { return id; } set { id = value; } }
    partial void OnNameChanged(string value) {
      if (this.isSnippet) {
        // The tooltip starts with the name.
        OnPropertyChanged(nameof(this.ToolTipText));
      }
      if (this.isGroup) {
        // The group value may have changed: the commands directly inside resolve their arguments again.
        foreach (ShortcutViewModel child in this.shortcuts) {
          child.RaiseCommandLineChanged();
        }
      }
    }
    /// <summary>What the shortcut opens; for a command shortcut the program and arguments as text.</summary>
    public string Target {
      get {
        if (this.isProcessCommand) {
          string fileName = string.IsNullOrEmpty(this.ProcessFileName) ? "ProcessFileName" : this.ProcessFileName;
          string arguments = string.IsNullOrEmpty(this.ProcessArguments) ? "ProcessArguments" : this.ProcessArguments;
          return $"{fileName} -> {arguments}";
        } else {
          return this.target;
        }
      }
      // Hand-written: the getter is worked out for a command shortcut, and nothing is known about a new target yet.
      set {
        if (SetProperty(ref this.target, value)) {
          SetTargetStateInMemory(TargetStates.Unknown);
        }
      }
    }
    /// <summary>The target as stored in the database (for a run command not the "program -> arguments" text of <see cref="Target"/>).</summary>
    internal string StoredTarget { get { return this.target; } }
    /// <summary>What the shortcut points at: folder, file, web link, command or group.</summary>
    public ShortcutTargetKind TargetKind {
      get {
        if (this.isGroup) { return ShortcutTargetKind.Group; }
        if (this.isNote) { return ShortcutTargetKind.Note; }
        if (this.isSnippet) { return ShortcutTargetKind.Snippet; }
        if (this.isHotkey) { return ShortcutTargetKind.Hotkey; }
        if (this.isProcessCommand) { return ShortcutTargetKind.Command; }
        if (this.IsWebAddress) { return ShortcutTargetKind.WebLink; }
        return this.pathKind;
      }
    }
    // A .url file, or a .lnk whose target is a web address: no file system check.
    private bool IsWebAddress {
      get {
        if (string.Equals(this.ext, ".url", StringComparison.OrdinalIgnoreCase)) { return true; }
        return Uri.TryCreate(this.target?.Trim(), UriKind.Absolute, out Uri uri)
          && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeFtp);
      }
    }
    /// <summary>What is known on this PC about the file or folder it opens (see <see cref="TargetStates"/>).</summary>
    public long TargetState => this.targetState;
    /// <summary>Takes a state that is already saved.</summary>
    internal void SetTargetStateInMemory(long state) {
      this.targetState = state;
      UpdatePathKind();
    }
    // Remembers what was learned. It never stops the user: a failed save is only logged.
    private void LearnTargetState(long state) {
      if (state == this.targetState) {
        return;
      }
      try {
        DataStore.Shortcuts.UpdateTargetState(this.ID, state);
      } catch (Exception ex) {
        AppLog.Warning(ex, "What a button opens could not be saved");
      }
      SetTargetStateInMemory(state);
    }
    // The icon kind from what is remembered, else from the name. Nothing looks at the target here (see TargetStates).
    private void UpdatePathKind() {
      ShortcutTargetKind kind;
      switch (this.targetState) {
        case TargetStates.File: kind = ShortcutTargetKind.File; break;
        case TargetStates.Folder: kind = ShortcutTargetKind.Folder; break;
        case TargetStates.Missing: kind = ShortcutTargetKind.Missing; break;
        default: kind = TargetStates.LooksLikeFolder(this.target) ? ShortcutTargetKind.Folder : ShortcutTargetKind.File; break;
      }
      if (this.pathKind == kind) {
        return;
      }
      this.pathKind = kind;
      OnPropertyChanged(nameof(TargetKind));
    }
    // The target is MDSHO's copy of a dropped .lnk file: the place it opens is written in that file.
    private bool IsLinkCopy => (this.target ?? "").TrimEnd().EndsWith(AppConstants.LnkExtension, StringComparison.OrdinalIgnoreCase);
    // The file or folder a click opens; "" for a web link, a command or when it can't be told. It doesn't look at the place.
    private string PlaceToOpen() {
      if (this.isGroup || this.isProcessCommand || this.IsWebAddress || string.IsNullOrWhiteSpace(this.target)) {
        return "";
      }
      try {
        string path = this.IsLinkCopy ? ShortcutFileService.LinkWriter.ReadTarget(Paths.GetShortcutFilePath(this.Guid, this.Ext)) : this.target;
        return Environment.ExpandEnvironmentVariables((path ?? "").Trim());
      } catch (Exception ex) {
        AppLog.Warning(ex, "The target of a shortcut file could not be read: {File}", this.Guid + this.Ext);
        return "";
      }
    }
    /// <summary>
    /// Learns whether a button the user just made opens a file or a folder. Only a place on a fixed drive is looked at;
    /// any other goes by its name until it is used.
    /// </summary>
    internal void LearnNewTarget() {
      string path = this.IsLinkCopy ? "" : PlaceToOpen();
      if (path.Length > 0 && !IsSlowPath(path)) {
        LearnTargetState(StateOf(path, TargetStates.Unknown));
      }
    }
    // After a click that worked: learns what was opened when it is not known, or was gone the last time. A slow place is
    // looked at in the background.
    private void LearnFromOpened(string path) {
      if (path.Length == 0 || this.targetState == TargetStates.File || this.targetState == TargetStates.Folder) {
        return;
      }
      if (this.IsLinkCopy) {
        LearnTargetState(TargetStates.File);
        return;
      }
      if (!IsSlowPath(path)) {
        LearnTargetState(StateOf(path, TargetStates.Unknown));
        return;
      }
      string openedTarget = this.target;
      SynchronizationContext ui = SynchronizationContext.Current;
      BackgroundRunner(() => {
        long state = StateOf(path, TargetStates.Unknown);
        void Learn() {
          if (this.target == openedTarget) {
            LearnTargetState(state);
          }
        }
        if (ui == null) {
          Learn();
        } else {
          ui.Post(_ => Learn(), null);
        }
      });
    }
    // After a click that failed: true when the place is gone, and the button remembers it.
    private bool LearnMissing(string path) {
      if (path.Length == 0 || StateOf(path, TargetStates.Missing) != TargetStates.Missing) {
        return false;
      }
      LearnTargetState(TargetStates.Missing);
      return true;
    }
    // Looks at the place; only for one the user just added or opened. A path ending in a separator can only be a folder.
    // A failing check counts as a file (no warning icon).
    private static long StateOf(string path, long whenGone) {
      try {
        if (DirectoryExists(path)) { return TargetStates.Folder; }
        bool folderOnly = path.EndsWith("\\") || path.EndsWith("/");
        return !folderOnly && FileExists(path) ? TargetStates.File : whenGone;
      } catch {
        return TargetStates.File;
      }
    }
    /// <summary>Extension of the shortcut file (.lnk or .url).</summary>
    public string Ext { get { return this.ext; } set { this.ext = value; } }
    /// <summary>Unique name of the shortcut file in the shortcuts folder.</summary>
    public string Guid { get { return this.guid; } set { this.guid = value; } }
    /// <summary>True for a group.</summary>
    public bool IsGroup {
      get { return this.isGroup; }
      set {
        this.isGroup = value;
        // Only a group can get new items or a paste.
        this.NewGroupShortcutCommand.NotifyCanExecuteChanged();
        this.NewProcessCommandShortcutCommand.NotifyCanExecuteChanged();
        this.NewSnippetShortcutCommand.NotifyCanExecuteChanged();
        this.NewHotkeyShortcutCommand.NotifyCanExecuteChanged();
        this.PasteShortcutCommand.NotifyCanExecuteChanged();
      }
    }
    partial void OnIsGroupExpandedChanged(bool value) {
      DataStore.Shortcuts.UpdateIsGroupExpanded(this.ID, value);
    }
    /// <summary>The field whose edit box is open (None = not editing). Only one field at a time.</summary>
    public EditField EditField {
      // Hand-written: the setter is private, which a generated property cannot be.
      get { return this.editField; }
      private set {
        if (SetProperty(ref this.editField, value)) {
          OnPropertyChanged(nameof(IsEditing));
        }
      }
    }
    /// <summary>True while a name/process edit box of this item is open.</summary>
    public bool IsEditing { get { return this.editField != EditField.None; } }
    /// <summary>Replaceable so tests do not start processes.</summary>
    public Action<ShortcutViewModel, bool> StartProcessAction { get; set; }
    /// <summary>
    /// Starts a process for a shortcut or run command. The app sets it at startup (the Infrastructure shell launcher);
    /// tests replace it so no real process starts. Until it is set it throws.
    /// </summary>
    public static Action<ProcessStartInfo> ProcessStarter { get; set; } = psi =>
      throw new InvalidOperationException("ShortcutViewModel.ProcessStarter is not set.");
    /// <summary>Puts text on the clipboard. The app sets it at startup; tests replace it. Until it is set it throws.</summary>
    public static Action<string> CopyText { get; set; } = text =>
      throw new InvalidOperationException("ShortcutViewModel.CopyText is not set.");
    /// <summary>
    /// Opens the Run Command window for a run command: (command, isNewCommand). Set by the app at startup; null (nothing
    /// opens) in tests unless a test sets it.
    /// </summary>
    public static Action<ShortcutViewModel, bool> OpenRunCommandEditor { get; set; }
    /// <summary>Opens the Comment window for a button or group (set by the app; tests replace it).</summary>
    public static Action<ShortcutViewModel> OpenCommentEditor { get; set; }
    /// <summary>Opens the Note window for a note button (set by the app; tests replace it).</summary>
    public static Action<ShortcutViewModel> OpenNoteEditor { get; set; }
    /// <summary>
    /// Called after a button opens something. The app uses it to send raised panels back.
    /// </summary>
    public static Action Opened { get; set; }
    /// <summary>
    /// Opens the Note window for a note button, or closes it when it is open: triggering the button (click or double click,
    /// or Enter) shows and hides its note. Set by the app; when null, <see cref="OpenNoteEditor"/> is used.
    /// </summary>
    public static Action<ShortcutViewModel> ToggleNoteEditor { get; set; }
    /// <summary>
    /// Called after a button, group or panel was deleted, with each deleted top item: closes the open note windows of the
    /// notes in it (set by the app), so nothing is typed into a note that is gone.
    /// </summary>
    public static Action<ShortcutViewModel> NotesDeleted { get; set; }
    /// <summary>
    /// The Windows error code when the user answers No to the administrator (UAC) prompt. Windows also returns it, without
    /// showing anything, for a shortcut whose target is missing (.NET starts with SEE_MASK_FLAG_NO_UI).
    /// </summary>
    public const int ErrorCancelled = 1223;
    /// <summary>
    /// The start information of a run command: the arguments with the group values filled in and the lines joined for the
    /// program, "runas" when elevated, and the working folder (values filled in) only when one is set.
    /// Hidden: the keep-open switch is dropped. A program Windows can start itself runs without the shell and with no
    /// console (its own windows still show); as administrator the shell starts it with a hidden window; anything else
    /// (a document, a link) opens through the shell as usual, as it makes no console.
    /// </summary>
    public static ProcessStartInfo CreateRunCommandStartInfo(string fileName, string storedArguments, string workingFolder, bool runAsAdministrator, IReadOnlyList<GroupValueItem> groupValues, bool hidden = false) {
      if (hidden) {
        storedArguments = RunCommandLine.ApplyKeepOpen(fileName, RunCommandLine.SplitKeepOpen(fileName, storedArguments, out _), false);
      }
      ProcessStartInfo startInfo = new ProcessStartInfo {
        UseShellExecute = true,
        FileName = fileName,
        Arguments = RunCommandLine.JoinLines(fileName, GroupValue.Fill(storedArguments, groupValues))
      };
      if (runAsAdministrator) {
        startInfo.Verb = "runas";
        if (hidden) {
          startInfo.WindowStyle = ProcessWindowStyle.Hidden;
        }
      } else if (hidden && RunCommandLine.CanStartWithoutShell(fileName)) {
        startInfo.UseShellExecute = false;
        startInfo.CreateNoWindow = true;
        // CreateProcess wants the bare path; .NET puts quotes around it again when needed.
        startInfo.FileName = fileName.Trim().Trim('"');
      }
      if (!string.IsNullOrWhiteSpace(workingFolder)) {
        startInfo.WorkingDirectory = GroupValue.Fill(workingFolder.Trim(), groupValues);
      }
      return startInfo;
    }
    /// <summary>
    /// Starts a run command through <see cref="ProcessStarter"/>; a declined administrator prompt is ignored silently.
    /// A hidden program not found without the shell is started again through the shell.
    /// A failure is logged with the program name only (never the arguments or working folder, which can hold passwords
    /// or server names, and which .NET copies into the exception message) and rethrown.
    /// </summary>
    public static void StartRunCommand(ProcessStartInfo startInfo) {
      try {
        ProcessStarter(startInfo);
      } catch (System.ComponentModel.Win32Exception ex) when (!startInfo.UseShellExecute && ex.NativeErrorCode == 2) {
        // Hidden, but not found without the shell (it doesn't look in App Paths): the shell finds it, with its console.
        Common.AppLog.Information("Run command {Program} was not found without the shell; starting it through the shell", startInfo.FileName);
        startInfo.UseShellExecute = true;
        startInfo.CreateNoWindow = false;
        StartRunCommand(startInfo);
      } catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled) {
        // The user said No to the UAC prompt: nothing to do.
        Common.AppLog.Information("Run command {Program} was not started: the administrator prompt was declined", startInfo.FileName);
      } catch (System.ComponentModel.Win32Exception ex) {
        // The Windows text for the code alone, not ex.Message (it contains the working folder).
        Common.AppLog.Warning(null, "Run command {Program} could not be started: error {ErrorCode} {Error}",
          startInfo.FileName, ex.NativeErrorCode, new System.ComponentModel.Win32Exception(ex.NativeErrorCode).Message);
        throw;
      } catch (Exception ex) {
        Common.AppLog.Warning(null, "Run command {Program} could not be started: {ErrorType}", startInfo.FileName, ex.GetType().FullName);
        throw;
      }
    }
    /// <summary>The folder the run command starts in (group values are filled in); empty = none. Saved at once.</summary>
    public string ProcessWorkingFolder {
      get {
        return this.processWorkingFolder;
      }
      // Hand-written: null is stored as "", which a generated property cannot do.
      set {
        if (SetProperty(ref this.processWorkingFolder, value ?? "")) {
          OnPropertyChanged(nameof(this.RunCommandError));
          OnPropertyChanged(nameof(this.HasRunCommandError));
        }
      }
    }
    /// <summary>The values of the direct parent group (see <see cref="GroupValue"/>); empty when there are none.</summary>
    public IReadOnlyList<GroupValueItem> ParentGroupValues {
      get {
        if (this.parentShortcut != null && this.parentShortcut.IsGroup) {
          return GroupValue.Parse(this.parentShortcut.Name);
        }
        return System.Array.Empty<GroupValueItem>();
      }
    }
    /// <summary>The group-value syntax error of a run command's arguments or working folder, or null.</summary>
    public string RunCommandError {
      get {
        if (!this.isProcessCommand || this.isGroup) {
          return null;
        }
        return GroupValue.FindError(this.ProcessArguments, this.ProcessWorkingFolder, this.ParentGroupValues);
      }
    }
    /// <summary>True when the run command has a syntax error; it then does not run.</summary>
    public bool HasRunCommandError => this.RunCommandError != null;
    /// <summary>The line below the error when a run command with an error is started.</summary>
    public const string RunCommandNotRunText = "The command did not run. Right-click it and choose Edit run command... to fix it.";
    /// <summary>
    /// The arguments a run command starts with: its stored arguments with the values of its direct parent group filled in
    /// (none while it has an error), and the lines joined for the program (see <see cref="RunCommandLine.JoinLines"/>).
    /// </summary>
    public string ResolvedProcessArguments {
      get {
        IReadOnlyList<GroupValueItem> values = this.HasRunCommandError ? null : this.ParentGroupValues;
        return RunCommandLine.JoinLines(this.ProcessFileName, GroupValue.Fill(this.ProcessArguments, values));
      }
    }
    /// <summary>
    /// The part of the tooltip before the comment as plain text, without the "Opens:" or "Runs:" label: for a run command
    /// the command line that will run (program, quoted when it contains a space, then the resolved arguments); for a note
    /// its lines; for a snippet how to paste, then its lines; for anything else the target. The view shows it from
    /// <see cref="ToolTipLabel"/>, <see cref="ToolTipValue"/>, <see cref="ToolTipHint"/> and <see cref="ToolTipLines"/>.
    /// </summary>
    public string ToolTipText {
      get {
        if (this.IsNameBlurred) {
          return BlurredToolTip;
        }
        if (this.isNote) {
          IReadOnlyList<ToolTipLine> lines = this.ToolTipLines;
          return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines.Select(l => MDSHO.Core.NoteRedactions.Read(l.Text)));
        }
        if (this.isSnippet && !this.isGroup) {
          return this.ToolTipHint + Environment.NewLine + string.Join(Environment.NewLine, this.ToolTipLines.Select(l => l.Text));
        }
        if (this.isHotkey && !this.isGroup) {
          return HotkeyTip();
        }
        if (!this.isProcessCommand || this.isGroup) {
          return this.Target;
        }
        return this.HidesCommandLine ? null : this.CommandLineText;
      }
    }
    /// <summary>
    /// A run command's command line as its tooltip shows it and "Copy command text" copies it: the program (quoted
    /// when it contains a space), then the resolved arguments. Null when it is not a run command or the line is empty.
    /// </summary>
    public string CommandLineText {
      get {
        if (!this.isProcessCommand || this.isGroup) {
          return null;
        }
        string commandLine = RunCommandLine.CommandLine(this.ProcessFileName, this.ResolvedProcessArguments);
        return commandLine.Length == 0 ? null : commandLine;
      }
    }
    /// <summary>Its own blur value (see <see cref="NameBlurs"/>).</summary>
    public long NameBlur => this.nameBlur;
    private long nameBlur;
    /// <summary>True when the name is blurred, by itself or by a group or the panel it is in.</summary>
    public bool IsNameBlurred => NameBlurs.IsBlurred(this.nameBlur, this.IsParentBlurred);
    /// <summary>The name for the view: empty while it is blurred, so the view never holds it.</summary>
    public string NameShown => this.IsNameBlurred ? "" : this.Name;
    /// <summary>What a screen reader says: the name, or only the kind while it is blurred ("Blurred note").</summary>
    public string SpokenName => this.IsNameBlurred ? "Blurred " + this.KindText : this.Name;
    /// <summary>The title of an error message about a button with a blurred name.</summary>
    public const string BlurredCaption = "This button";
    private string ErrorCaption => this.IsNameBlurred ? BlurredCaption : this.Name;
    // Messages say "this button" for null.
    private string NameInMessage => this.IsNameBlurred ? null : this.Name;
    private string KindText => this.isGroup ? "group" : this.isNote ? "note" : this.isSnippet ? "snippet" : this.isHotkey ? "hotkey" : this.isProcessCommand ? "command" : "button";
    /// <summary>The made-up letters shown blurred instead of the name, or null while it shows.</summary>
    public string BlurStandIn => this.IsNameBlurred ? NameBlurs.StandIn(this.Name, this.id) : null;
    /// <summary>The menu text: "Blur", or "Unblur" while the name is blurred.</summary>
    public string BlurMenuText => BlurText(this.IsNameBlurred);
    internal static string BlurText(bool blurred) => blurred ? "Unblur" : "Blur";
    /// <summary>Blur, or Unblur while the name is blurred.</summary>
    [RelayCommand]
    private void ToggleNameBlur() => SetNameBlurred(!this.IsNameBlurred);
    // The group it is in, else its panel.
    private bool IsParentBlurred => this.parentShortcut != null ? this.parentShortcut.IsNameBlurred : this.ParentPanel?.IsNameBlurred == true;
    /// <summary>
    /// Blur or Unblur on the button, or on the group and every name in it. Names shown by themselves inside follow the
    /// group again; names blurred by themselves stay blurred. The database first, then memory.
    /// </summary>
    public void SetNameBlurred(bool blurred) {
      long own = blurred ? NameBlurs.Blurred : this.IsParentBlurred ? NameBlurs.Shown : NameBlurs.NotSet;
      List<ShortcutViewModel> shown = this.ShownInside(false).ToList();
      using (ITransactionScope tx = DataStore.BeginTransaction()) {
        DataStore.Shortcuts.UpdateNameBlur(this.ID, own);
        SaveFollowing(shown);
        tx.Commit();
      }
      shown.ForEach(s => s.SetNameBlurInMemory(NameBlurs.NotSet));
      SetNameBlurInMemory(own);
      RaiseNameBlurChanged();
      this.AppViewModel?.TellNameBlursChanged();
    }
    // The buttons inside (and this one) that are shown by themselves.
    internal IEnumerable<ShortcutViewModel> ShownInside(bool withThis) {
      IEnumerable<ShortcutViewModel> inside = this.shortcuts.SelectMany(s => s.ShownInside(true));
      return withThis && this.nameBlur == NameBlurs.Shown ? inside.Prepend(this) : inside;
    }
    internal static void SaveFollowing(IEnumerable<ShortcutViewModel> buttons) {
      foreach (ShortcutViewModel button in buttons) {
        DataStore.Shortcuts.UpdateNameBlur(button.ID, NameBlurs.NotSet);
      }
    }
    /// <summary>The own blur value the button gets in another group or panel (exactly one of the two).</summary>
    internal long NameBlurAt(ShortcutViewModel newParentShortcut, PanelViewModel newParentPanel) =>
      NameBlurs.AfterMove(this.nameBlur, this.IsNameBlurred, newParentShortcut != null ? newParentShortcut.IsNameBlurred : newParentPanel.IsNameBlurred);
    /// <summary>Takes a value that is saved already, without telling the views (<see cref="RaiseNameBlurChanged"/> does).</summary>
    internal void SetNameBlurInMemory(long value) => this.nameBlur = value;
    /// <summary>Tells the views of this button and of everything in it to look at the blur again.</summary>
    internal void RaiseNameBlurChanged() {
      OnPropertyChanged(nameof(this.IsNameBlurred));
      OnPropertyChanged(nameof(this.NameShown));
      OnPropertyChanged(nameof(this.BlurStandIn));
      OnPropertyChanged(nameof(this.SpokenName));
      OnPropertyChanged(nameof(this.BlurMenuText));
      OnPropertyChanged(nameof(this.ToolTipBlurred));
      OnPropertyChanged(nameof(this.ToolTipCommandError));
      OnPropertyChanged(nameof(this.ShowToolTipCommandError));
      OnPropertyChanged(nameof(this.ShowToolTipComment));
      OnPropertyChanged(nameof(this.CommentPreview));
      OnPropertyChanged(nameof(this.CommentMoreLines));
      OnPropertyChanged(nameof(this.ToolTipText));
      foreach (ShortcutViewModel child in this.shortcuts.ToList()) {
        child.RaiseNameBlurChanged();
      }
    }
    // The values above depend on the parent group's name, the parent itself and the command fields.
    private void RaiseCommandLineChanged() {
      OnPropertyChanged(nameof(this.ResolvedProcessArguments));
      OnPropertyChanged(nameof(this.ToolTipText));
      OnPropertyChanged(nameof(this.RunCommandError));
      OnPropertyChanged(nameof(this.HasRunCommandError));
      this.SetNameTheSameAsValueCommand.NotifyCanExecuteChanged();
    }
    /// <summary>Opens the edit box of one field (a field being edited is committed first) and selects the item.</summary>
    public void BeginEdit(EditField field) {
      if (field == EditField.None) { return; }
      CommitEdit();
      this.EditText = GetField(field);
      this.IsSelected = true;
      this.EditField = field;
    }
    /// <summary>Saves the edited text into the field (and the database) and closes the edit box.</summary>
    [RelayCommand]
    public void CommitEdit() {
      EditField field = this.editField;
      if (field == EditField.None) { return; }
      this.EditField = EditField.None;
      if ((GetField(field) ?? "") != (this.editText ?? "")) {
        if (field == EditField.Name) { this.Name = this.editText; }
        else if (field == EditField.ProcessFileName) { this.ProcessFileName = this.editText; }
        else { this.ProcessArguments = this.editText; }
      }
      // The closed edit box keeps no name.
      this.EditText = "";
    }
    /// <summary>Closes the edit box and discards the edited text.</summary>
    [RelayCommand]
    public void CancelEdit() {
      this.EditField = EditField.None;
      this.EditText = "";
    }
    private string GetField(EditField field) {
      return field == EditField.Name ? this.Name : field == EditField.ProcessFileName ? this.ProcessFileName : this.ProcessArguments;
    }
    /// <summary>Single click: runs / toggles only in single-click mode, never while editing.</summary>
    public void Click(bool singleClickToOpen) {
      if (singleClickToOpen) { Activate(); }
    }
    /// <summary>Double click: runs / toggles only in double-click mode, never while editing.</summary>
    public void DoubleClick(bool singleClickToOpen) {
      if (!singleClickToOpen) { Activate(); }
    }
    private void Activate() {
      if (IsEditing) { return; }
      if (this.IsGroup) {
        this.IsGroupExpanded = !this.IsGroupExpanded;
      } else {
        this.Run();
      }
    }
    /// <summary>Order among the siblings, counting from 0.</summary>
    /// <summary>True when the shortcut runs a command.</summary>
    public bool IsProcessCommand { get { return this.isProcessCommand; } set { this.isProcessCommand = value; } }
    /// <summary>True for a note button.</summary>
    public bool IsNote { get { return this.isNote; } }
    /// <summary>The colours of the note's window (all defaults for other buttons).</summary>
    public NoteColors NoteColors { get; }
    /// <summary>Saves the colours of the note's window (a default colour is saved as empty).</summary>
    public void SaveNoteColors() {
      var stored = this.NoteColors.Stored;
      DataStore.Shortcuts.UpdateNoteColors(this.ID, stored.Border, stored.TitleBackground, stored.TitleText, stored.Background, stored.Text);
    }
    /// <summary>The shortcuts inside a group (empty for a normal shortcut).</summary>
    public ObservableCollection<ShortcutViewModel> Children { get { return shortcuts; } set { shortcuts = value; } }
    // Shown or hidden (the views turn these into Visibility).
    /// <summary>True for a group.</summary>
    public bool ShowGroup => this.isGroup;
    /// <summary>True for a file, folder or web link shortcut.</summary>
    public bool ShowSetNameTheSameAsTarget => this.ShowShortcut;
    /// <summary>True for a file, folder or web link shortcut.</summary>
    public bool ShowCopyTarget => this.ShowShortcut;
    /// <summary>True for a run command.</summary>
    public bool ShowCopyCommandText => this.ShowCommand;
    /// <summary>True for a file, folder or web link shortcut (not for groups and commands).</summary>
    public bool ShowShortcut => !this.isGroup && !this.isProcessCommand && !this.isNote && !this.isSnippet && !this.isHotkey;
    /// <summary>True for a note button.</summary>
    public bool ShowNote => !this.isGroup && this.isNote;
    /// <summary>True when the shortcut is marked.</summary>
    public bool ShowMark => this.isMarked;
    /// <summary>True for a command shortcut.</summary>
    public bool ShowCommand => !this.isGroup && this.isProcessCommand;
    /// <summary>True for a group (only groups can get new items).</summary>
    public bool ShowNewShortcut => this.isGroup;
    /// <summary>True for a snippet.</summary>
    public bool IsSnippet { get { return this.isSnippet; } }
    /// <summary>True for a snippet.</summary>
    public bool ShowSnippet => !this.isGroup && this.isSnippet;
    /// <summary>True for a snippet.</summary>
    public bool ShowCopySnippetText => this.ShowSnippet;
    /// <summary>True for a hotkey.</summary>
    public bool IsHotkey { get { return this.isHotkey; } }
    /// <summary>True for a hotkey.</summary>
    public bool ShowHotkey => !this.isGroup && this.isHotkey;
    /// <summary>A hotkey's settings (empty for other buttons).</summary>
    public HotkeyButton Hotkey => this.hotkey;
    // "Alt + O to scrcpy" for the tooltip; null without keys or an app. The keys never show after the name.
    private string HotkeyTip() {
      if (!KeyCombo.TryParse(this.hotkey.Keys, out KeyCombo keys) || string.IsNullOrWhiteSpace(this.hotkey.AppName)) {
        return null;
      }
      return keys.DisplayText + " to " + AppNames.Display(this.hotkey.AppName);
    }
    /// <summary>True for a snippet or a run command.</summary>
    public bool ShowSetNameTheSameAsValue => this.ShowSnippet || this.ShowCommand;
    // The first non-blank line of the snippet text, trimmed; null when the text is blank.
    private string SnippetFirstLine() {
      foreach (string line in (this.snippetText ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')) {
        if (!string.IsNullOrWhiteSpace(line)) {
          return line.Trim();
        }
      }
      return null;
    }
    // The name Set name the same as value gives: a snippet's first line, or a run command's command line. Null when there is none.
    private string ValueForName() {
      if (this.isGroup) { return null; }
      if (this.isSnippet) { return SnippetFirstLine(); }
      if (this.isProcessCommand) { return string.IsNullOrWhiteSpace(this.CommandLineText) ? null : this.CommandLineText.Trim(); }
      return null;
    }
    private bool CanSetNameTheSameAsValue() {
      return ValueForName() != null;
    }
    /// <summary>Renames a snippet to the first non-blank line of its text, or a run command to its command line (as its tooltip shows it).</summary>
    [RelayCommand(CanExecute = nameof(CanSetNameTheSameAsValue))]
    private void SetNameTheSameAsValue() {
      string value = ValueForName();
      if (value != null) {
        this.Name = value;
      }
    }
    /// <summary>
    /// Pastes a snippet's text into the window the user came from (the app's <see cref="ClipboardPaster"/>).
    /// Set by the app at startup; tests replace it. Until it is set it throws.
    /// </summary>
    public static Func<string, System.Threading.Tasks.Task<PasteOutcome>> PasteValue { get; set; } = value =>
      throw new InvalidOperationException("ShortcutViewModel.PasteValue is not set.");
    /// <summary>Opens the Edit snippet window for a snippet (set by the app; tests replace it).</summary>
    public static Action<ShortcutViewModel> OpenSnippetEditor { get; set; }
    /// <summary>The error when a paste failed.</summary>
    public const string CouldNotPasteText = "MDSHO could not paste the snippet.";
    /// <summary>The line below <see cref="CouldNotPasteText"/>.</summary>
    public const string CopySnippetInsteadText = "Try again, or right-click the button, choose Copy snippet text, then press Ctrl+V.";
    /// <summary>The tooltip's last line: how to paste in this button's panel.</summary>
    public string PasteHint => this.SingleClickToOpen ? "Click to paste" : "Double-click to paste";
    // The Single click to open setting of the panel this button is in.
    private bool SingleClickToOpen => this.OwningPanel?.Appearance?.SingleClickToOpen ?? false;
    /// <summary>Prompts raised by this button use its panel's icon set (clones share their parent's setting).</summary>
    internal IDisposable PanelIcons() {
      return Dialogs.UseIcons(this.OwningPanel?.Appearance?.SolidIcons ?? true);
    }
    /// <summary>Tells the tooltips of the snippets in this button or group that the click setting changed.</summary>
    public void RaisePasteHintChanged() {
      if (this.isSnippet) {
        OnPropertyChanged(nameof(this.PasteHint));
        OnPropertyChanged(nameof(this.ToolTipText));
      }
      foreach (ShortcutViewModel child in this.shortcuts) {
        child.RaisePasteHintChanged();
      }
    }
    // Commands: generated from the [RelayCommand] methods below (NewGroupShortcutCommand, NewProcessCommandShortcutCommand,
    // EditRunCommandCommand, RenameCommand, SetNameTheSameAsTargetCommand, CopyTargetCommand, CutShortcutCommand,
    // CopyShortcutCommand, PasteShortcutCommand, MarkShortcutCommand, DeleteShortcutCommand, CommitEditCommand, CancelEditCommand).
    #endregion PROPERTIES

    /// <summary>Creates the view model of a shortcut from its stored values.</summary>
    public ShortcutViewModel(AppViewModel appViewModel, ShortcutViewModel parentShortcut, long id, long? parentWindowID, string name, string target, string ext, string guid, bool isGroup, bool isGroupExpanded, string comment, bool isMarked, string markColor, bool isProcessCommand, string processFileName, string processArguments, bool processRunAsAdmin = false, string processWorkingFolder = "", bool processWrapText = false, bool isNote = false, string noteText = "", NoteColors noteColors = null, bool isSnippet = false, string snippetText = "", string textFont = NoteFonts.Default, string commentFont = NoteFonts.Default, long commentFontSize = 0, long textFontSize = 0, string noteHighlights = "", TextViewOptions textViewOptions = null, TextViewOptions commentViewOptions = null, bool isHotkey = false, HotkeyButton hotkey = null, bool processRunHidden = false, string noteRedactions = "", bool sameLengthBars = true) {
      this.AppViewModel = appViewModel;
      this.ParentShortcut = parentShortcut;
      this.id = id;
      this.parentWindowID = parentWindowID;
      this.name = name;
      this.target = target;
      this.ext = ext;
      this.guid = guid;
      this.isGroup = isGroup;
      this.isGroupExpanded = isGroupExpanded;
      this.comment = comment;
      this.isMarked = isMarked;
      this.markColor = markColor;
      this.isProcessCommand = isProcessCommand;
      this.processFileName = processFileName;
      this.processArguments = processArguments;
      this.processRunAsAdmin = processRunAsAdmin;
      this.processWorkingFolder = processWorkingFolder ?? "";
      this.processWrapText = processWrapText;
      this.processRunHidden = processRunHidden;
      this.isNote = isNote;
      this.noteText = noteText ?? "";
      this.isSnippet = isSnippet;
      this.snippetText = snippetText ?? "";
      this.isHotkey = isHotkey;
      this.hotkey = hotkey ?? HotkeyButton.Empty;
      this.textFont = textFont ?? NoteFonts.Default;
      this.commentFont = commentFont ?? NoteFonts.Default;
      this.commentFontSize = commentFontSize;
      this.textFontSize = textFontSize;
      this.noteHighlights = noteHighlights ?? "";
      this.noteRedactions = noteRedactions ?? "";
      this.redactedWords = MDSHO.Core.NoteRedactions.Parse(this.noteRedactions);
      this.sameLengthBars = sameLengthBars;
      this.textViewOptions = textViewOptions ?? TextViewOptions.Default;
      this.commentViewOptions = commentViewOptions ?? TextViewOptions.Default;
      this.NoteColors = noteColors ?? new NoteColors();
      UpdatePathKind();
      // Events.
      this.PropertyChanged += ShortcutViewModel_PropertyChanged;
    }


    #region EVENTS
    /// <summary>Updates the parent in memory only (UI notifications, no database write). Used after the database was already updated in a transaction.</summary>
    public void SetParentInMemory(ShortcutViewModel parentShortcut, long? parentWindowID) {
      this.suppressParentSave = true;
      try {
        this.ParentShortcut = parentShortcut;
        this.ParentWindowID = parentWindowID;
      } finally {
        this.suppressParentSave = false;
      }
    }
    // True while SaveNoteText sets the text it already wrote to the database.
    private bool savingNoteText;

    /// <summary>
    /// Saves the note text: the database first, then memory. A failed write throws and leaves the old text in both, so
    /// the new text still counts as unsaved and the next save tries again.
    /// </summary>
    /// <summary>Takes a text that sync already saved, without saving it again.</summary>
    public void ShowSyncedText(ShortcutTextKind kind, string value) {
      value ??= "";
      switch (kind) {
        case ShortcutTextKind.Note:
          this.savingNoteText = true;
          try { this.NoteText = value; } finally { this.savingNoteText = false; }
          break;
        case ShortcutTextKind.Snippet:
          this.savingSnippetText = true;
          try { this.SnippetText = value; } finally { this.savingSnippetText = false; }
          break;
        default:
          this.savingComment = true;
          try { this.Comment = value; } finally { this.savingComment = false; }
          break;
      }
    }

    /// <summary>
    /// Writes a text to the database only, and may be called on any thread; <see cref="ShowSyncedText"/> then shows it
    /// on the UI thread. Throws when the write fails.
    /// </summary>
    public void WriteText(ShortcutTextKind kind, string value) {
      value ??= "";
      switch (kind) {
        case ShortcutTextKind.Note: DataStore.Shortcuts.UpdateNoteText(this.ID, value); break;
        case ShortcutTextKind.Snippet: DataStore.Shortcuts.UpdateSnippetText(this.ID, value); break;
        default: DataStore.Shortcuts.UpdateComment(this.ID, value); break;
      }
    }

    public void SaveNoteText(string value) {
      value ??= "";
      DataStore.Shortcuts.UpdateNoteText(this.ID, value);
      this.savingNoteText = true;
      try {
        this.NoteText = value;
      } finally {
        this.savingNoteText = false;
      }
    }
    private void ShortcutViewModel_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) {
      if (this.suppressParentSave) {
        return;
      }
      // Update the database.
      if (e.PropertyName == nameof(this.ParentShortcut)) {
        DataStore.Shortcuts.UpdateParentShortcutID(this.ID, this.ParentShortcut == null ? null : this.ParentShortcut.ID);
      } else if (e.PropertyName == nameof(this.ParentWindowID)) {
        DataStore.Shortcuts.UpdateParentWindowID(this.ID, this.ParentWindowID);
      } else if (e.PropertyName == nameof(this.Name)) {
        DataStore.Shortcuts.UpdateName(this.ID, this.Name);
      } else if (e.PropertyName == nameof(this.ProcessFileName)) {
        DataStore.Shortcuts.UpdateProcessFileName(this.ID, this.ProcessFileName);
      } else if (e.PropertyName == nameof(this.ProcessArguments)) {
        DataStore.Shortcuts.UpdateProcessArguments(this.ID, this.ProcessArguments);
      } else if (e.PropertyName == nameof(this.ProcessRunAsAdmin)) {
        DataStore.Shortcuts.UpdateProcessRunAsAdmin(this.ID, this.ProcessRunAsAdmin);
      } else if (e.PropertyName == nameof(this.ProcessWorkingFolder)) {
        DataStore.Shortcuts.UpdateProcessWorkingFolder(this.ID, this.ProcessWorkingFolder);
      } else if (e.PropertyName == nameof(this.ProcessWrapText)) {
        DataStore.Shortcuts.UpdateProcessWrapText(this.ID, this.ProcessWrapText);
      } else if (e.PropertyName == nameof(this.ProcessRunHidden)) {
        DataStore.Shortcuts.UpdateProcessRunHidden(this.ID, this.ProcessRunHidden);
      } else if (e.PropertyName == nameof(this.IsMarked)) {
        DataStore.Shortcuts.UpdateIsMarked(this.ID, this.IsMarked);
      } else if (e.PropertyName == nameof(this.MarkColor)) {
        DataStore.Shortcuts.UpdateMarkColor(this.ID, this.MarkColor);
      } else if (e.PropertyName == nameof(this.Comment)) {
        if (!this.savingComment) {
          DataStore.Shortcuts.UpdateComment(this.ID, this.Comment ?? "");
        }
      } else if (e.PropertyName == nameof(this.SnippetText)) {
        if (!this.savingSnippetText) {
          DataStore.Shortcuts.UpdateSnippetText(this.ID, this.SnippetText ?? "");
        }
        OnPropertyChanged(nameof(this.HasToolTip));
      } else if (e.PropertyName == nameof(this.NoteText)) {
        if (!this.savingNoteText) {
          DataStore.Shortcuts.UpdateNoteText(this.ID, this.NoteText ?? "");
        }
      } else if (e.PropertyName == nameof(this.ToolTipText) || e.PropertyName == nameof(this.HasRunCommandError)) {
        OnPropertyChanged(nameof(this.HasToolTip));
        OnPropertyChanged(nameof(this.ShowCommentDivider));
        if (e.PropertyName == nameof(this.HasRunCommandError)) {
          OnPropertyChanged(nameof(this.ToolTipCommandError));
          OnPropertyChanged(nameof(this.ShowToolTipCommandError));
        }
        if (e.PropertyName == nameof(this.ToolTipText)) {
          // The parts the tooltip shows are worked out from the same values.
          OnPropertyChanged(nameof(this.ToolTipLabel));
          OnPropertyChanged(nameof(this.ToolTipValue));
          OnPropertyChanged(nameof(this.ShowToolTipTarget));
          OnPropertyChanged(nameof(this.ToolTipHint));
          OnPropertyChanged(nameof(this.ToolTipLines));
        }
      }
    }
    #endregion EVENTS


    #region METHODS
    // Can Methods
    private bool CanExecuteNewGroupShortcut() {
      return this.isGroup;
    }
    private bool CanExecuteNewProcessCommandShortcut() {
      return this.isGroup;
    }
    private bool CanExecutePasteShortcut() {
      if (this.AppViewModel.CanPaste) {
        if (IsGroup && this.AppViewModel.CanPasteTo(this)) {
          return true;
        }
      }
      return false;
    }
    // Methods
    /// <summary>Opens the shortcut (or runs the command) as the normal user.</summary>
    public void Run() {
      this.RunShortcut(false);
    }
    /// <summary>Adds a new group inside this group.</summary>
    [RelayCommand(CanExecute = nameof(CanExecuteNewGroupShortcut))]
    private void NewGroupShortcut() {
      // This is not a Root Command Shortcut.
      ShortcutViewModel parentShortcut = this;
      PanelViewModel shortcutParentPanel = null;
      ShortcutViewModel shortcut = ViewModelFactory.NewGroupShortcut(this.AppViewModel, parentShortcut, shortcutParentPanel);
      parentShortcut.Children.Add(shortcut);
    }
    /// <summary>Adds a new command shortcut inside this group.</summary>
    [RelayCommand(CanExecute = nameof(CanExecuteNewProcessCommandShortcut))]
    private void NewProcessCommandShortcut() {
      // This is not a Root Command Shortcut.
      ShortcutViewModel parentShortcut = this;
      PanelViewModel shortcutParentPanel = null;
      ShortcutViewModel shortcut = ViewModelFactory.NewProcessCommandShortcut(this.AppViewModel, parentShortcut, shortcutParentPanel);
      parentShortcut.Children.Add(shortcut);
      // A new command opens the Run Command window; on Cancel the new command stays.
      OpenRunCommandEditor?.Invoke(shortcut, true);
    }
    /// <summary>Adds a new note inside this group and opens the Note window; on Cancel the new note stays.</summary>
    [RelayCommand(CanExecute = nameof(CanExecuteNewProcessCommandShortcut))]
    private void NewNoteShortcut() {
      ShortcutViewModel note = ViewModelFactory.NewNoteShortcut(this.AppViewModel, this, null);
      this.Children.Add(note);
      OpenNoteEditor?.Invoke(note);
    }
    /// <summary>Adds a new snippet inside this group and starts its rename.</summary>
    [RelayCommand(CanExecute = nameof(CanExecuteNewProcessCommandShortcut))]
    private void NewSnippetShortcut() {
      ShortcutViewModel clip = ViewModelFactory.NewSnippetShortcut(this.AppViewModel, this, null);
      this.IsGroupExpanded = true;
      this.Children.Add(clip);
      clip.BeginEdit(EditField.Name);
    }
    /// <summary>Adds a new hotkey inside this group and opens the Edit hotkey window; on Cancel the new hotkey stays.</summary>
    [RelayCommand(CanExecute = nameof(CanExecuteNewProcessCommandShortcut))]
    private void NewHotkeyShortcut() {
      ShortcutViewModel button = ViewModelFactory.NewHotkeyShortcut(this.AppViewModel, this, null);
      this.IsGroupExpanded = true;
      this.Children.Add(button);
      OpenHotkeyEditor?.Invoke(button, true);
    }
    /// <summary>Opens the Edit hotkey window for this hotkey.</summary>
    [RelayCommand]
    private void EditHotkey() {
      if (this.isHotkey) {
        OpenHotkeyEditor?.Invoke(this, false);
      }
    }
    /// <summary>
    /// Sends a hotkey's keys to its app (the app's <see cref="HotkeySender"/>). Set by the app at startup; tests replace
    /// it. Until it is set it throws.
    /// </summary>
    public static Func<HotkeyButton, System.Threading.Tasks.Task<HotkeyResult>> SendHotkey { get; set; } = button =>
      throw new InvalidOperationException("ShortcutViewModel.SendHotkey is not set.");
    /// <summary>Opens the Edit hotkey window: (hotkey, isNew). Set by the app; tests replace it.</summary>
    public static Action<ShortcutViewModel, bool> OpenHotkeyEditor { get; set; }
    /// <summary>Saves a hotkey's settings: the database first, then memory.</summary>
    public void SaveHotkey(HotkeyButton value) {
      value ??= HotkeyButton.Empty;
      DataStore.Shortcuts.UpdateHotkey(this.ID, value.Keys, value.AppName, value.TitleFilter, (long)value.WhenClosed, value.AppPath);
      SetHotkey(value);
    }
    private void SetHotkey(HotkeyButton value) {
      this.hotkey = value;
      OnPropertyChanged(nameof(this.Hotkey));
      OnPropertyChanged(nameof(this.ToolTipText));
    }
    /// <summary>
    /// Sends the keys to the app and says why when it can't. Without keys or an app it opens Edit hotkey instead. The
    /// path the app runs from is kept for this PC, so Start it can start it later.
    /// </summary>
    public async System.Threading.Tasks.Task SendHotkeyForUserAsync() {
      if (!KeyCombo.TryParse(this.hotkey.Keys, out _) || string.IsNullOrWhiteSpace(this.hotkey.AppName)) {
        OpenHotkeyEditor?.Invoke(this, false);
        return;
      }
      bool singleClick = this.SingleClickToOpen;
      // Panels brought to front go back first.
      Opened?.Invoke();
      HotkeyResult result;
      try {
        result = await SendHotkey(this.hotkey);
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "A hotkey could not send its keys");
        using (PanelIcons()) {
          Dialogs.ShowError(this.ErrorCaption, HotkeyMessage.CouldNotSendText, HotkeyMessage.TryAgainText);
        }
        return;
      }
      string seen = result.SeenAppPath ?? "";
      if (this.isHotkey && seen.Length > 0 && !string.Equals(seen, this.hotkey.AppPath, StringComparison.OrdinalIgnoreCase)) {
        DataStore.Shortcuts.UpdateHotkeyAppPath(this.ID, seen);
        SetHotkey(this.hotkey with { AppPath = seen });
      }
      HotkeyMessage message = HotkeyMessage.For(result.Outcome, this.hotkey, this.NameInMessage, singleClick);
      if (message != null) {
        using (PanelIcons()) {
          Dialogs.ShowInfo(HotkeyMessage.Caption, message.Heading, message.Text);
        }
      }
    }
    /// <summary>Opens the Edit snippet window for this snippet.</summary>
    [RelayCommand]
    private void EditSnippet() {
      if (this.isSnippet) {
        OpenSnippetEditor?.Invoke(this);
      }
    }
    /// <summary>Copies the value to the clipboard and leaves it there (a normal copy). Group values are not filled in.</summary>
    [RelayCommand]
    private void CopySnippetText() {
      if (this.isSnippet && !string.IsNullOrEmpty(this.snippetText)) {
        CopyText(this.snippetText);
      }
    }
    private string textFont = NoteFonts.Default;
    /// <summary>The font of a note's or snippet's text (Courier New by default).</summary>
    public string TextFont => this.textFont;
    /// <summary>Saves the font: the database first, then memory. A font not in the list is saved as Courier New.</summary>
    public void SaveTextFont(string font) {
      font = NoteFonts.OrDefault(font);
      DataStore.Shortcuts.UpdateTextFont(this.ID, font);
      if (font != this.textFont) {
        this.textFont = font;
        OnPropertyChanged(nameof(TextFont));
      }
    }
    private string commentFont = NoteFonts.Default;
    /// <summary>The font of the comment's text (Courier New by default).</summary>
    public string CommentFont => this.commentFont;
    /// <summary>Saves the comment's font: the database first, then memory. A font not in the list is saved as Courier New.</summary>
    public void SaveCommentFont(string font) {
      font = NoteFonts.OrDefault(font);
      DataStore.Shortcuts.UpdateCommentFont(this.ID, font);
      if (font != this.commentFont) {
        this.commentFont = font;
        OnPropertyChanged(nameof(CommentFont));
      }
    }
    private long commentFontSize;
    /// <summary>The comment's text size in whole points; 0 = <see cref="NoteWindowPlace.DefaultFontSize"/>.</summary>
    public long CommentFontSize => this.commentFontSize;
    /// <summary>Saves the comment's text size in whole points: the database first, then memory.</summary>
    public void SaveCommentFontSize(long points) {
      DataStore.Shortcuts.UpdateCommentFontSize(this.ID, points);
      if (points != this.commentFontSize) {
        this.commentFontSize = points;
        OnPropertyChanged(nameof(CommentFontSize));
      }
    }
    private long textFontSize;
    /// <summary>The snippet's text size in whole points; 0 = <see cref="NoteWindowPlace.DefaultFontSize"/>.</summary>
    public long TextFontSize => this.textFontSize;
    /// <summary>Saves the snippet's text size in whole points: the database first, then memory.</summary>
    public void SaveTextFontSize(long points) {
      DataStore.Shortcuts.UpdateTextFontSize(this.ID, points);
      if (points != this.textFontSize) {
        this.textFontSize = points;
        OnPropertyChanged(nameof(TextFontSize));
      }
    }
    private string noteHighlights = "";
    /// <summary>A note's saved colour highlights (see <see cref="MDSHO.Common.NoteHighlights"/>); "" for none.</summary>
    public string NoteHighlights => this.noteHighlights;
    /// <summary>Saves a note's colour highlights, apart from its text: the database first, then memory.</summary>
    public void SaveNoteHighlights(string stored) {
      stored ??= "";
      DataStore.Shortcuts.UpdateNoteHighlights(this.ID, stored);
      ShowNoteHighlights(stored);
    }
    /// <summary>Takes colour highlights that are saved already.</summary>
    public void ShowNoteHighlights(string stored) {
      stored ??= "";
      if (stored != this.noteHighlights) {
        this.noteHighlights = stored;
        OnPropertyChanged(nameof(NoteHighlights));
      }
    }
    private string noteRedactions = "";
    private IReadOnlyList<string> redactedWords = Array.Empty<string>();
    private bool sameLengthBars = true;
    /// <summary>A note's redacted words as stored (see <see cref="MDSHO.Core.NoteRedactions"/>); "" when it never had any.</summary>
    public string NoteRedactions => this.noteRedactions;
    /// <summary>A note's redacted words, in the order they were added.</summary>
    public IReadOnlyList<string> RedactedWords => this.redactedWords;
    /// <summary>True when the bars over a note's redacted words are all the same length.</summary>
    public bool SameLengthBars => this.sameLengthBars;
    /// <summary>Redacts the selected or typed text: one word (or phrase) per line.</summary>
    public void AddRedactions(string text) => ChangeRedactions(stored => MDSHO.Core.NoteRedactions.With(stored, text));
    /// <summary>Takes a word off the redacted ones.</summary>
    public void RemoveRedaction(string word) => ChangeRedactions(stored => MDSHO.Core.NoteRedactions.Without(stored, word));
    /// <summary>Takes every redacted word off.</summary>
    public void ClearRedactions() => ChangeRedactions(stored => MDSHO.Core.NoteRedactions.Emptied);
    // Starts from the saved list, so words that sync brought since are not lost.
    private void ChangeRedactions(Func<string, string> change) {
      string next = change(DataStore.Shortcuts.Get(this.ID)?.NoteRedactions ?? this.noteRedactions);
      DataStore.Shortcuts.UpdateNoteRedactions(this.ID, next);
      ShowRedactions(next);
      foreach (ShortcutViewModel other in Others()) {
        other.ShowRedactions(next);
      }
    }
    // The same button in the panel, when sync built it again while this one's note is open.
    private List<ShortcutViewModel> Others() => this.AppViewModel?.FindButtons(this.ID).Where(s => s != this).ToList() ?? new List<ShortcutViewModel>();
    /// <summary>This button as the panel has it now (sync can have built it again), or null when it is in no panel.</summary>
    public ShortcutViewModel InPanel => this.AppViewModel?.FindButtons(this.ID).FirstOrDefault();
    /// <summary>Takes a list that is saved already.</summary>
    public void ShowRedactions(string stored) {
      stored ??= "";
      if (stored != this.noteRedactions) {
        this.noteRedactions = stored;
        this.redactedWords = MDSHO.Core.NoteRedactions.Parse(stored);
        OnPropertyChanged(nameof(NoteRedactions));
        OnPropertyChanged(nameof(RedactedWords));
        OnPropertyChanged(nameof(ToolTipText));
      }
    }
    /// <summary>Saves whether a note's bars are all the same length.</summary>
    public void SaveSameLengthBars(bool sameLength) {
      DataStore.Shortcuts.UpdateNoteSameLengthBars(this.ID, sameLength);
      ShowSameLengthBars(sameLength);
      foreach (ShortcutViewModel other in Others()) {
        other.ShowSameLengthBars(sameLength);
      }
    }
    /// <summary>Takes a bar length that is saved already.</summary>
    public void ShowSameLengthBars(bool sameLength) {
      if (sameLength != this.sameLengthBars) {
        this.sameLengthBars = sameLength;
        OnPropertyChanged(nameof(SameLengthBars));
      }
    }
    private TextViewOptions textViewOptions = TextViewOptions.Default;
    /// <summary>The More options settings of the note's or snippet's window.</summary>
    public TextViewOptions TextViewOptions => this.textViewOptions;
    private TextViewOptions commentViewOptions = TextViewOptions.Default;
    /// <summary>The More options settings of the Comment window.</summary>
    public TextViewOptions CommentViewOptions => this.commentViewOptions;
    /// <summary>Saves the More options settings of the text or the comment: the database first, then memory.</summary>
    public void SaveViewOptions(bool comment, TextViewOptions options) {
      options ??= TextViewOptions.Default;
      DataStore.Shortcuts.UpdateViewOptions(this.ID, comment, options);
      if (comment && options != this.commentViewOptions) {
        this.commentViewOptions = options;
        OnPropertyChanged(nameof(CommentViewOptions));
      } else if (!comment && options != this.textViewOptions) {
        this.textViewOptions = options;
        OnPropertyChanged(nameof(TextViewOptions));
      }
    }
    /// <summary>The earlier copies of the text (<see cref="HistoryFields.Text"/>) or comment, newest first.</summary>
    public IReadOnlyList<HistoryEntry> History(string field) {
      return DataStore.History.Get(this.ID, field);
    }

    /// <summary>
    /// Keeps a copy of the text (blank text counts as empty) with the time, unless the history is off (keep 0) or the
    /// newest copy is the same text; then drops the oldest copies beyond the setting. Returns the new copy, or null.
    /// </summary>
    public HistoryEntry KeepHistory(string field, string text, DateTime now) {
      int keep = TextHistorySetting.Keep;
      if (keep == 0) {
        return null;
      }
      text = string.IsNullOrWhiteSpace(text) ? "" : text;
      HistoryEntry newest = DataStore.History.Get(this.ID, field).FirstOrDefault();
      if (newest != null && newest.Text == text) {
        return null;
      }
      HistoryEntry entry = new HistoryEntry { ShortcutID = this.ID, Field = field, Text = text, KeptAt = TextHistory.Stamp(now) };
      using (ITransactionScope tx = DataStore.BeginTransaction()) {
        DataStore.History.Add(entry);
        DataStore.History.Trim(this.ID, field, keep);
        tx.Commit();
      }
      return entry;
    }

    /// <summary>
    /// A pick from the history, in one transaction and never trimming, so no copy is lost or moved: puts
    /// <paramref name="restore"/> (the last picked copy, when the text is still that pick) back with its own time, or
    /// else keeps <paramref name="current"/> by the same rules as <see cref="KeepHistory"/>; then deletes the picked copy.
    /// Returns the copy added, or null.
    /// </summary>
    public HistoryEntry SwapHistory(string field, string current, HistoryEntry restore, long pickedID, DateTime now) {
      HistoryEntry added = null;
      if (restore != null) {
        added = new HistoryEntry { ShortcutID = this.ID, Field = field, Text = restore.Text ?? "", KeptAt = restore.KeptAt };
      } else if (TextHistorySetting.Keep > 0) {
        string text = string.IsNullOrWhiteSpace(current) ? "" : current;
        HistoryEntry newest = DataStore.History.Get(this.ID, field).FirstOrDefault();
        if (newest == null || newest.Text != text) {
          added = new HistoryEntry { ShortcutID = this.ID, Field = field, Text = text, KeptAt = TextHistory.Stamp(now) };
        }
      }
      using (ITransactionScope tx = DataStore.BeginTransaction()) {
        if (added != null) {
          DataStore.History.Add(added);
        }
        DataStore.History.Delete(pickedID);
        tx.Commit();
      }
      return added;
    }

    /// <summary>Deletes one copy.</summary>
    public void DeleteHistory(long id) {
      DataStore.History.Delete(id);
    }

    /// <summary>Deletes every copy of the text or the comment.</summary>
    public void ClearHistory(string field) {
      DataStore.History.Clear(this.ID, field);
    }
    // True while SaveSnippetText sets the text it already wrote to the database.
    private bool savingSnippetText;
    /// <summary>Saves the value: the database first, then memory (a failed write throws and keeps the old value).</summary>
    /// <summary>Saves the comment: the database first, then memory, so a failed save leaves the old comment in both.</summary>
    public void SaveComment(string value) {
      value ??= "";
      DataStore.Shortcuts.UpdateComment(this.ID, value);
      this.savingComment = true;
      try {
        this.Comment = value;
      } finally {
        this.savingComment = false;
      }
    }
    // True while SaveComment sets the comment it already wrote to the database.
    private bool savingComment;
    public void SaveSnippetText(string value) {
      value ??= "";
      DataStore.Shortcuts.UpdateSnippetText(this.ID, value);
      this.savingSnippetText = true;
      try {
        this.SnippetText = value;
      } finally {
        this.savingSnippetText = false;
      }
    }
    /// <summary>
    /// Pastes the text into the window the user came from and says why when it can't. An empty snippet opens Edit snippet
    /// instead. The value is used as it is (no group values) and is never logged.
    /// </summary>
    public async System.Threading.Tasks.Task PasteForUserAsync() {
      if (string.IsNullOrEmpty(this.snippetText)) {
        OpenSnippetEditor?.Invoke(this);
        return;
      }
      bool singleClick = this.SingleClickToOpen;
      // Panels brought to front go back first.
      Opened?.Invoke();
      PasteOutcome outcome;
      try {
        outcome = await PasteValue(this.snippetText);
      } catch (Exception ex) {
        // The type only: a message could hold the value.
        Common.AppLog.Warning(null, "A snippet could not paste: {ErrorType}", ex.GetType().FullName);
        using (PanelIcons()) {
          Dialogs.ShowError(this.ErrorCaption, CouldNotPasteText, CopySnippetInsteadText);
        }
        return;
      }
      ClipboardPasteMessage message = ClipboardPasteMessage.For(outcome, this.NameInMessage, singleClick);
      if (message != null) {
        using (PanelIcons()) {
          Dialogs.ShowInfo(ClipboardPasteMessage.Caption, message.Heading, message.Text);
        }
      }
    }
    /// <summary>Opens the Note window for this note.</summary>
    [RelayCommand]
    private void EditNote() {
      if (this.isNote) {
        OpenNoteEditor?.Invoke(this);
      }
    }
    /// <summary>Opens the Comment window for this button or group.</summary>
    [RelayCommand]
    private void EditComment() {
      OpenCommentEditor?.Invoke(this);
    }
    /// <summary>Opens the Run Command window for this run command.</summary>
    [RelayCommand]
    private void EditRunCommand() {
      OpenRunCommandEditor?.Invoke(this, false);
    }
    /// <summary>Starts renaming the shortcut.</summary>
    [RelayCommand]
    private void Rename() {
      this.BeginEdit(EditField.Name);
    }
    /// <summary>Renames the shortcut to the name of its target.</summary>
    [RelayCommand]
    private void SetNameTheSameAsTarget() {
      if (!string.IsNullOrEmpty(this.Target)) {
        this.Name = this.Target;
      }
    }
    /// <summary>Copies the target text to the clipboard.</summary>
    [RelayCommand]
    private void CopyTarget() {
      if (!string.IsNullOrEmpty(this.Target)) {
        CopyText(this.Target);
      }
    }
    /// <summary>Copies a run command's command line, as its tooltip shows it.</summary>
    [RelayCommand]
    private void CopyCommandText() {
      string commandLine = this.CommandLineText;
      if (!string.IsNullOrEmpty(commandLine)) {
        CopyText(commandLine);
      }
    }
    /// <summary>Cuts the shortcut so it can be pasted elsewhere.</summary>
    [RelayCommand]
    private void CutShortcut() {
      this.AppViewModel.CutShortcut(copiedShortcut: this, cutFromParentShortcut: this.ParentShortcut, cutFromParentPanel: this.ParentPanel);
    }
    /// <summary>Copies the shortcut so a copy can be pasted elsewhere.</summary>
    [RelayCommand]
    private void CopyShortcut() {
      this.AppViewModel.CopyShortcut(this);
    }
    /// <summary>Pastes the cut or copied shortcut into this group.</summary>
    [RelayCommand(CanExecute = nameof(CanExecutePasteShortcut))]
    private void PasteShortcut() {
      this.AppViewModel.PasteShortcut(pasteToParentShortcut: this, pasteToParentPanel: null);
    }
    /// <summary>Puts a copy of this button or group right below it.</summary>
    [RelayCommand]
    private void DuplicateShortcut() {
      this.AppViewModel.DuplicateShortcut(this);
    }
    /// <summary>Marks or unmarks the shortcut.</summary>
    [RelayCommand]
    private void MarkShortcut(object parameter) {
      // The colour as "#AARRGGBB" (the mark menu item's Tag); empty = no mark.
      string colorString = parameter as string;
      if (string.IsNullOrEmpty(colorString)) {
        // UnMark the Shortcut.
        this.IsMarked = false;
      } else {
        // Mark the Shortcut.
        this.IsMarked = true;
        this.MarkColor = Common.ColorConversions.NormalizeHex(colorString);
      }
    }
    /// <summary>Deletes the shortcut (and its children) after asking.</summary>
    [RelayCommand]
    private void DeleteShortcut() {
      IList<ShortcutViewModel> siblings;
      if (this.ParentShortcut == null && this.ParentPanel != null) {
        // This is a root shortcut.
        siblings = this.ParentPanel.RootShortcuts;
      } else if (this.ParentShortcut != null && this.ParentPanel == null) {
        // This is not a root shortcut.
        siblings = this.ParentShortcut.Children;
      } else {
        throw new Exception("ParentShortcut and ParentPanel cannot be null or not null at the same time.");
      }
      string message, caption;
      if (this.IsGroup) {
        int shortcutCount = 0, groupCount = 0;
        CountDescendants(this, ref shortcutCount, ref groupCount);
        string group = this.IsNameBlurred ? "this group" : $"group '{this.Name}'";
        message = shortcutCount + groupCount == 0
          ? $"Delete {group}? It is empty."
          : $"Delete {group} and everything in it ({shortcutCount} {(shortcutCount == 1 ? "shortcut" : "shortcuts")}, {groupCount} {(groupCount == 1 ? "group" : "groups")})?";
        caption = "Delete group confirmation";
      } else {
        message = this.IsNameBlurred ? "Delete this button?" : $"Delete shortcut '{this.Name}'?";
        caption = "Delete shortcut confirmation";
      }
      bool delete;
      using (PanelIcons()) {
        delete = Dialogs.Confirm(message, caption);
      }
      if (!delete) {
        return;
      }
      // Delete from the database (everything inside goes with it). The others keep their sort keys.
      using (var tx = DataStore.BeginTransaction()) {
        DataStore.Shortcuts.Delete(this.ID);
        tx.Commit();
      }
      // Committed: update the view model, then delete the physical file/s.
      siblings.Remove(this);
      this.AppViewModel.ForgetDeleted(this);
      NotesDeleted?.Invoke(this);
      ShortcutFileService.DeleteShortcutFiles(this);
    }
    private static void CountDescendants(ShortcutViewModel parent, ref int shortcutCount, ref int groupCount) {
      foreach (ShortcutViewModel child in parent.Children) {
        if (child.IsGroup) {
          groupCount++;
        } else {
          shortcutCount++;
        }
        CountDescendants(child, ref shortcutCount, ref groupCount);
      }
    }
    /// <summary>The message shown when a run command without a program is run.</summary>
    public const string NoProgramMessage = "Set a program first. Use Set Run Command... to choose one.";
    /// <summary>The caption of <see cref="NoProgramMessage"/>.</summary>
    public const string NoProgramCaption = "Run command";
    /// <summary>
    /// Opens the shortcut or runs the command, optionally elevated; shows a message when Windows cannot open it, with the
    /// panel's icon set.
    /// </summary>
    public void RunShortcut(bool runAsAdministrator) {
      using (PanelIcons()) {
        RunShortcutInPanel(runAsAdministrator);
      }
    }
    private void RunShortcutInPanel(bool runAsAdministrator) {
      if (this.IsEditing) {
        return;
      }
      if (this.isSnippet) {
        // A snippet pastes its text into the window the user came from.
        _ = PasteForUserAsync();
        return;
      }
      if (this.isHotkey) {
        // A hotkey sends its keys to its app.
        _ = SendHotkeyForUserAsync();
        return;
      }
      if (this.isNote) {
        // A note runs nothing: triggering it shows the note, or hides it when it is open.
        (ToggleNoteEditor ?? OpenNoteEditor)?.Invoke(this);
        Opened?.Invoke();
        return;
      }
      string place = PlaceToOpen();
      if (WslPath.TryGetDistro(place, out string distro) && !WslDistroInstalled(distro)) {
        // Opening it would make Windows offer to install WSL.
        Dialogs.ShowError(this.ErrorCaption, WslNotInstalledText(distro), WslNotInstalledDetail);
        return;
      }
      if (this.StartProcessAction != null) {
        this.StartProcessAction(this, runAsAdministrator);
        Opened?.Invoke();
        return;
      }
      try {
        // Started through the shell (UseShellExecute) so control panel items and any file type open like in Explorer;
        // a plain Process.Start(path) does not work on .NET.
        if (this.IsGroup) {
          // Do nothing.
        } else {
          if (this.IsProcessCommand) {
            if (string.IsNullOrWhiteSpace(this.ProcessFileName)) {
              // Nothing went wrong: the user has not chosen a program yet. A plain hint, not an error.
              Dialogs.ShowMessage(NoProgramMessage, NoProgramCaption);
              return;
            }
            string error = this.RunCommandError;
            if (error != null) {
              Dialogs.ShowError(this.ErrorCaption, error, RunCommandNotRunText);
              return;
            }
            // Resolved now, so a renamed group takes effect at the next run.
            StartRunCommand(CreateRunCommandStartInfo(this.ProcessFileName, this.ProcessArguments, this.ProcessWorkingFolder,
              runAsAdministrator || this.ProcessRunAsAdmin, this.ParentGroupValues, this.ProcessRunHidden));
            Opened?.Invoke();
          } else {
            string shortcutsPath = Common.Paths.GetShortcutFilePath(this.Guid, this.Ext);
            ProcessStarter(new ProcessStartInfo { UseShellExecute = true, FileName = shortcutsPath });
            LearnFromOpened(place);
            Opened?.Invoke();
          }
        }
      } catch (System.ComponentModel.Win32Exception ex) when (!this.IsProcessCommand && ex.NativeErrorCode == ErrorCancelled) {
        // Windows shows no box here (SEE_MASK_FLAG_NO_UI). Its own box isn't turned on: it offers Delete, which would
        // delete MDSHO's .lnk file.
        if (LearnMissing(place)) {
          Common.AppLog.Warning(null, "Shortcut file {File} was not opened: its target can't be found", this.Guid + this.Ext);
          Dialogs.ShowError(this.ErrorCaption, CouldNotOpenText, TargetNotFoundText + "\n" + CheckTargetText);
        } else {
          // The target exists, so the user said No to the administrator prompt: nothing to say.
          Common.AppLog.Information("Shortcut file {File} was not opened: the administrator prompt was declined", this.Guid + this.Ext);
        }
      } catch (Exception ex) {
        // A short plain message; the details go to the log. A run command was already logged by StartRunCommand
        // (without its arguments, which can hold passwords).
        if (this.IsProcessCommand) {
          Dialogs.ShowError(this.ErrorCaption, CouldNotStartText, FailureDetail(ex, CheckProgramText));
        } else {
          Common.AppLog.Warning(ex, "Shortcut file {File} could not be opened", this.Guid + this.Ext);
          LearnMissing(place);
          Dialogs.ShowError(this.ErrorCaption, CouldNotOpenText, FailureDetail(ex, CheckTargetText));
        }
      }
    }
    /// <summary>The bold first line when Windows can't open a shortcut's file.</summary>
    public const string CouldNotOpenText = "Windows could not open this file.";
    /// <summary>The bold first line when Windows can't start a run command's program.</summary>
    public const string CouldNotStartText = "Windows could not start the program.";
    /// <summary>The lines below the first one: the reason, then what to check.</summary>
    public static string FailureDetail(Exception ex, string check) {
      return RunFailureReason(ex) + "\n" + check;
    }
    /// <summary>The reason when a shortcut's target is gone.</summary>
    public const string TargetNotFoundText = "The file or folder it points to can't be found.";
    /// <summary>The line below a shortcut that can't be opened.</summary>
    public const string CheckTargetText = "Check that the file or folder it points to still exists.";
    /// <summary>The bold first line when the Linux system (WSL) a button points into is not on this PC.</summary>
    public static string WslNotInstalledText(string distro) {
      return (distro.Length > 0 ? distro : "Windows Subsystem for Linux") + " is not installed on this PC.";
    }
    /// <summary>The line below <see cref="WslNotInstalledText"/>.</summary>
    public const string WslNotInstalledDetail = "This button opens a place inside it. It still works on your PCs that have it.";
    /// <summary>The line below a run command that can't start.</summary>
    public const string CheckProgramText = "Check that the program and its folder are correct.";
    /// <summary>
    /// A short reason for a failed start: plain words for the common Windows codes, else the Windows text for the code
    /// (not ex.Message, which can hold the working folder), or the message of any other exception. Never the HRESULT or a
    /// stack trace.
    /// </summary>
    public static string RunFailureReason(Exception ex) {
      if (ex is System.ComponentModel.Win32Exception win32) {
        switch (win32.NativeErrorCode) {
          case 2: // file not found
          case 3: // path not found
            return "The file or folder is missing.";
          case 5: // access denied
            return "Windows doesn't allow MDSHO to open it.";
          case 1155: // no application is associated
            return "No app is set to open this kind of file.";
          default:
            return new System.ComponentModel.Win32Exception(win32.NativeErrorCode).Message;
        }
      }
      return ex.Message;
    }
    #endregion METHODS
  }

}
