using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.Generic;
using System.Linq;
using MDSHO.Core;
using MDSHO.Data;

namespace MDSHO.ViewModels {

  /// <summary>
  /// The Run Command window: edits the name, program, working folder, arguments (one command per line), "keep window
  /// open", "hide the console window" and "run as administrator" of one run command. Nothing is written to the command until <see cref="Save"/>,
  /// except Wrap text, which is saved at once.
  /// </summary>
  public partial class RunCommandViewModel : ObservableObject {
    private readonly ShortcutViewModel shortcut;
    private string name;
    private string program;
    private string workingFolder;
    private string arguments;
    /// <summary>Keep the window open after it runs (cmd <c>/K</c>, PowerShell <c>-NoExit</c>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview))]
    private bool keepWindowOpen;
    /// <summary>Run the program as administrator.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview))]
    private bool runAsAdministrator;
    /// <summary>Run with no console window. Keep window open can't be ticked with it: ticking it unticks that.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(IsKeepOpenEnabled))]
    private bool hideConsole;
    partial void OnHideConsoleChanged(bool value) {
      if (value) {
        this.KeepWindowOpen = false;
      }
    }

    /// <summary>Loads the command into the window. A new command starts as <c>cmd.exe</c> with "keep window open" ticked.</summary>
    /// <param name="shortcut">The run command to edit.</param>
    /// <param name="isNewCommand">True when the command was just created.</param>
    public RunCommandViewModel(ShortcutViewModel shortcut, bool isNewCommand) {
      this.shortcut = shortcut ?? throw new ArgumentNullException(nameof(shortcut));
      this.name = shortcut.Name ?? "";
      this.program = shortcut.ProcessFileName ?? "";
      this.arguments = RunCommandLine.SplitKeepOpen(this.program, shortcut.ProcessArguments, out this.keepWindowOpen);
      if (isNewCommand) {
        if (string.IsNullOrWhiteSpace(this.program)) {
          this.program = RunCommandLine.DefaultProgram;
        }
        this.keepWindowOpen = true;
      }
      this.workingFolder = shortcut.ProcessWorkingFolder ?? "";
      this.runAsAdministrator = shortcut.ProcessRunAsAdmin;
      // A row with both (not made here): hidden wins, so a save drops the keep-open switch.
      this.hideConsole = shortcut.ProcessRunHidden;
      if (this.hideConsole) {
        this.keepWindowOpen = false;
      }
      this.GroupValues = shortcut.ParentGroupValues;
      this.opened = Fields();
    }

    /// <summary>True when the arguments and Will run as wrap (the command's own setting, off at first).</summary>
    public bool WrapText => this.shortcut.ProcessWrapText;
    /// <summary>
    /// Turns Wrap text on or off. Saved at once with the command, like the note's, so it stays also when the window is
    /// cancelled; not a change that Save writes.
    /// </summary>
    public void ToggleWrapText() {
      this.shortcut.ProcessWrapText = !this.shortcut.ProcessWrapText;
      OnPropertyChanged(nameof(this.WrapText));
    }

    // What the window showed when it opened.
    private readonly (string, string, string, string, bool, bool, bool) opened;
    private (string, string, string, string, bool, bool, bool) Fields() {
      return (this.name, this.program, this.workingFolder, this.arguments, this.keepWindowOpen, this.runAsAdministrator, this.hideConsole);
    }
    /// <summary>True when something was changed since the window opened.</summary>
    public bool HasChanges => this.opened != Fields();
    /// <summary>The program, the arguments and the working folder, for Copy text.</summary>
    public string AsText {
      get { return string.Join(Environment.NewLine, System.Linq.Enumerable.Where(new[] { this.program, this.arguments, this.workingFolder }, s => !string.IsNullOrWhiteSpace(s))); }
    }

    // Name, Program, WorkingFolder and Arguments stay hand-written: they turn null into "" before storing, which a
    // generated property cannot do.
    /// <summary>The command's name, shown and renamed in the window's title.</summary>
    public string Name {
      get { return this.name; }
      set { SetProperty(ref this.name, value ?? ""); }
    }
    /// <summary>The program to run; anything can be typed.</summary>
    public string Program {
      get { return this.program; }
      set {
        if (SetProperty(ref this.program, value ?? "")) {
          OnPropertyChanged(nameof(this.IsKeepOpenEnabled));
          OnPropertyChanged(nameof(this.Preview));
        }
      }
    }
    /// <summary>The folder the program starts in; empty = none.</summary>
    public string WorkingFolder {
      get { return this.workingFolder; }
      set { if (SetProperty(ref this.workingFolder, value ?? "")) { RaiseTextChanged(); } }
    }
    /// <summary>The arguments as typed, one command per line, without the keep-open switch.</summary>
    public string Arguments {
      get { return this.arguments; }
      set { if (SetProperty(ref this.arguments, value ?? "")) { RaiseTextChanged(); } }
    }
    // The arguments or folder changed: the preview and the error follow, and a fixed error clears the footer message.
    private void RaiseTextChanged() {
      OnPropertyChanged(nameof(this.Preview));
      OnPropertyChanged(nameof(this.Error));
      OnPropertyChanged(nameof(this.HasError));
      OnPropertyChanged(nameof(this.IsNoGroupValuesError));
      if (this.FooterError != null && !this.HasError) {
        this.FooterError = null;
      }
    }
    /// <summary>The values of the command's group, for the values line.</summary>
    public IReadOnlyList<GroupValueItem> GroupValues { get; }
    /// <summary>
    /// The values as the window shows them: only their numbers while the group's name is blurred, since they are part of it.
    /// </summary>
    public IReadOnlyList<GroupValueItem> ShownGroupValues => this.HidesValues ? this.GroupValues.Select(v => new GroupValueItem(v.Number, null, "")).ToList() : this.GroupValues;
    private bool HidesValues => (this.shortcut.InPanel ?? this.shortcut).ParentShortcut?.IsNameBlurred == true;
    /// <summary>Shows or hides the values again after a blur changed.</summary>
    public void RefreshShownValues() {
      OnPropertyChanged(nameof(this.ShownGroupValues));
      OnPropertyChanged(nameof(this.Preview));
    }
    /// <summary>The run command this window edits.</summary>
    public ShortcutViewModel Shortcut => this.shortcut;
    /// <summary>True when the group has values; otherwise the window shows <see cref="NoGroupValuesText"/>.</summary>
    public bool HasGroupValues => this.GroupValues.Count > 0;
    /// <summary>The text before the values.</summary>
    public const string GroupValuesLabel = "Group values: click one to insert it";
    /// <summary>The text shown when the group has no values.</summary>
    public const string NoGroupValuesText = "This group has no values. Put them in braces in its name.";
    /// <summary>True when the group has no values but the arguments or folder use one; the hint is then red.</summary>
    public bool IsNoGroupValuesError => !this.HasGroupValues && (GroupValue.UsesValues(this.arguments) || GroupValue.UsesValues(this.workingFolder));
    /// <summary>The group-value syntax error of the arguments or working folder, or null.</summary>
    public string Error => GroupValue.FindError(this.arguments, this.workingFolder, this.GroupValues);
    /// <summary>True when there is a syntax error; Save and Test run then refuse.</summary>
    public bool HasError => this.Error != null;
    /// <summary>"Fix the error to save." or "Fix the error to run." after a refused Save or Test run; null otherwise.</summary>
    [ObservableProperty]
    private string footerError;
    /// <summary>The footer text after Save is refused.</summary>
    public const string FixToSaveText = "Fix the error to save.";
    /// <summary>The footer text after Test run is refused.</summary>
    public const string FixToRunText = "Fix the error to run.";

    /// <summary>Puts a value's token in the arguments at the caret, over any selected text.</summary>
    /// <returns>The caret position after the token.</returns>
    public int InsertGroupValue(GroupValueItem item, int caretIndex, int selectionLength) {
      int start = Math.Clamp(caretIndex, 0, this.arguments.Length);
      int length = Math.Clamp(selectionLength, 0, this.arguments.Length - start);
      this.Arguments = this.arguments.Substring(0, start) + item.Token + this.arguments.Substring(start + length);
      return start + item.Token.Length;
    }
    /// <summary>True when the program has a keep-open switch (cmd or PowerShell) and the console isn't hidden; otherwise the checkbox is disabled.</summary>
    public bool IsKeepOpenEnabled {
      get { return RunCommandLine.SupportsKeepOpen(this.program) && !this.hideConsole; }
    }
    /// <summary>The arguments as they will be saved: the keep-open switch put back in front.</summary>
    public string StoredArguments {
      get { return RunCommandLine.ApplyKeepOpen(this.program, this.arguments, this.keepWindowOpen); }
    }
    /// <summary>
    /// The "Will run as" text: the final command line with the group values filled in (left unfilled while there is an
    /// error, and while the group's name is blurred), plus the folder and administrator lines.
    /// </summary>
    public string Preview {
      get { return RunCommandLine.Describe(this.program, this.StoredArguments, this.HasError || this.HidesValues ? null : this.GroupValues, this.workingFolder, this.runAsAdministrator, this.hideConsole); }
    }
    /// <summary>The programs offered in the Program list.</summary>
    public IReadOnlyList<RunCommandProgram> Programs { get { return RunCommandLine.KnownPrograms; } }
    /// <summary>The examples offered by the star button.</summary>
    public IReadOnlyList<RunCommandExample> Examples { get { return RunCommandExamples.All; } }
    /// <summary>The icon glyphs of the command's window (they follow its Solid icons setting).</summary>
    public IconGlyphs Icons {
      get { return this.shortcut.OwningPanel?.Appearance?.Icons ?? fallbackIcons; }
    }
    private static readonly IconGlyphs fallbackIcons = new IconGlyphs(true);
    /// <summary>True when the user has typed arguments or a working folder.</summary>
    public bool HasTypedSomething {
      get { return !string.IsNullOrWhiteSpace(this.arguments) || !string.IsNullOrWhiteSpace(this.workingFolder); }
    }

    /// <summary>
    /// Writes the name (unless blank), program, arguments (switch included), working folder, administrator and hide
    /// choices to the command, in one transaction. Refused while there is a syntax error.
    /// </summary>
    /// <returns>True when saved.</returns>
    public bool Save() {
      if (this.HasError) {
        this.FooterError = FixToSaveText;
        return false;
      }
      string storedArguments = this.StoredArguments;
      using (ITransactionScope tx = DataStore.BeginTransaction()) {
        if (!string.IsNullOrWhiteSpace(this.name) && this.shortcut.Name != this.name) {
          this.shortcut.Name = this.name;
        }
        if (this.shortcut.ProcessFileName != this.program) {
          this.shortcut.ProcessFileName = this.program;
        }
        if (this.shortcut.ProcessArguments != storedArguments) {
          this.shortcut.ProcessArguments = storedArguments;
        }
        this.shortcut.ProcessWorkingFolder = this.workingFolder;
        this.shortcut.ProcessRunAsAdmin = this.runAsAdministrator;
        this.shortcut.ProcessRunHidden = this.hideConsole;
        tx.Commit();
      }
      return true;
    }

    /// <summary>
    /// Starts what is on screen (not saved), with the group values, through <see cref="ShortcutViewModel.ProcessStarter"/>;
    /// a declined administrator prompt is ignored. Refused while there is a syntax error. TestRunCommand runs it.
    /// </summary>
    [RelayCommand]
    public void TestRun() {
      using (this.shortcut?.PanelIcons()) {
        TestRunInPanel();
      }
    }
    private void TestRunInPanel() {
      if (this.HasError) {
        this.FooterError = FixToRunText;
        return;
      }
      if (string.IsNullOrWhiteSpace(this.program)) {
        // No program chosen yet: the same plain hint as running the command, not an error.
        Dialogs.ShowMessage(ShortcutViewModel.NoProgramMessage, ShortcutViewModel.NoProgramCaption);
        return;
      }
      try {
        ShortcutViewModel.StartRunCommand(ShortcutViewModel.CreateRunCommandStartInfo(
          this.program, this.StoredArguments, this.workingFolder, this.runAsAdministrator, this.GroupValues, this.hideConsole));
      } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException) {
        // StartRunCommand has logged it; a short plain reason here.
        Dialogs.ShowError("Test run", ShortcutViewModel.CouldNotStartText, ShortcutViewModel.FailureDetail(ex, ShortcutViewModel.CheckProgramText));
      }
    }

    /// <summary>
    /// Fills every field from an example. When the user has typed something, asks "Replace what you've typed?" first.
    /// </summary>
    /// <returns>True when the example was used, false when the user said No.</returns>
    public bool UseExample(RunCommandExample example) {
      if (example == null) {
        return false;
      }
      if (this.HasTypedSomething) {
        bool replace;
        using (this.shortcut?.PanelIcons()) {
          replace = Dialogs.Confirm("Replace what you've typed?", "Examples");
        }
        if (!replace) {
          return false;
        }
      }
      this.Program = example.ProgramFileName;
      this.WorkingFolder = example.WorkingFolder;
      this.Arguments = example.Arguments;
      this.HideConsole = example.HideConsole;
      this.KeepWindowOpen = example.KeepWindowOpen;
      this.RunAsAdministrator = example.RunAsAdministrator;
      return true;
    }
  }
}
