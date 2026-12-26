using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MDSHO.Helpers;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>
  /// The Run Command window: edits the name (in the title), program, working folder, arguments and options of one run
  /// command. Nothing is saved until Save; Cancel, the X button and Esc close it without saving.
  /// </summary>
  public partial class RunCommandWindow : Window, ICloseWithOwner {
    private readonly RunCommandViewModel viewModel;
    private readonly NameTitle nameTitle;
    private readonly TitleRename titleRename;

    /// <summary>What a double click on the title text does: maximise or restore, like the title bar. Tests replace it.</summary>
    public Action TitleDoubleClick { get; set; }

    /// <summary>The tooltip of the command's title.</summary>
    public const string RenameTitleToolTip = "Click twice slowly to rename the command";

    /// <summary>Creates the window for a run command.</summary>
    public RunCommandWindow(RunCommandViewModel viewModel) {
      InitializeComponent();
      this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
      this.DataContext = viewModel;
      // The title is the command's name; a rename from it is kept in the window until Save.
      this.nameTitle = new NameTitle(this, this.TextTitle, this.TextTitleBlur, viewModel.Shortcut, "Run command", () => this.viewModel.Name, TitleSuffix);
      this.nameTitle.Shown += viewModel.RefreshShownValues;
      viewModel.PropertyChanged += (s, e) => {
        if (e.PropertyName == nameof(RunCommandViewModel.Name)) { this.nameTitle.Show(); }
      };
      this.titleRename = new TitleRename(this, this.TextTitle, this.nameTitle, this.TextTitleEdit, RenameTitleToolTip,
        () => this.viewModel.Name, name => this.viewModel.Name = name,
        () => { if (this.IsActive) { this.ComboProgram.Focus(); } },
        () => (this.TitleDoubleClick ?? (() => TitleRename.ToggleMaximize(this)))());
      // The window icon is the run glyph of the command's window (solid or outline) and follows that setting while open.
      IconGlyphs icons = viewModel.Icons;
      this.Icon = GlyphIcon.Create(icons.Run);
      System.ComponentModel.PropertyChangedEventHandler iconsChanged = (s, e) => {
        if (e.PropertyName == nameof(IconGlyphs.Run)) {
          this.Icon = GlyphIcon.Create(icons.Run);
        }
      };
      icons.PropertyChanged += iconsChanged;
      this.Closed += (s, e) => icons.PropertyChanged -= iconsChanged;

      SetWrapText(viewModel.WrapText);
      viewModel.PropertyChanged += (s, e) => {
        if (e.PropertyName == nameof(RunCommandViewModel.WrapText)) { SetWrapText(this.viewModel.WrapText); }
      };
      this.ButtonWrap.Click += (s, e) => this.viewModel.ToggleWrapText();
      this.ButtonExamples.Click += (s, e) => ShowExamples();
      this.ButtonClose.Click += (s, e) => Close();
      this.ButtonBrowseProgram.Click += (s, e) => BrowseProgram();
      this.ButtonBrowseFolder.Click += (s, e) => BrowseFolder();
      this.ButtonTestRun.Click += (s, e) => this.viewModel.TestRun();
      this.ButtonSave.Click += ButtonSave_Click;
      this.ButtonCancel.Click += (s, e) => Close();
      this.PreviewKeyDown += Window_PreviewKeyDown;
      this.StateChanged += (s, e) => KeepContentInsideWhenMaximized();
      // Every outer margin of the fields and of the bottom bar equals the button height, like in Settings and the Note window.
      this.ButtonSave.SizeChanged += (s, e) => {
        Thickness margin = new Thickness(this.ButtonSave.ActualHeight);
        this.BodyContent.Margin = margin;
        this.FooterContent.Margin = margin;
      };
    }

    /// <summary>
    /// Wraps the arguments and Will run as at the box's edge (no sideways scrolling then), or not, with the Note window's
    /// look: the button shaded while on, its tooltip saying what a click does.
    /// </summary>
    private void SetWrapText(bool wrap) {
      foreach (TextBox box in new[] { this.TextArguments, this.TextPreview }) {
        box.TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        box.HorizontalScrollBarVisibility = wrap ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
      }
      string tip = wrap ? "Stop wrapping text" : "Wrap text";
      this.ButtonWrap.ToolTip = tip;
      System.Windows.Automation.AutomationProperties.SetName(this.ButtonWrap, tip);
      if (wrap) {
        this.ButtonWrap.SetResourceReference(BackgroundProperty, "Theme.TitleButtonPressed");
      } else {
        this.ButtonWrap.ClearValue(BackgroundProperty);
      }
    }

    /// <summary>True while the command's title is being renamed.</summary>
    public bool IsRenamingTitle => this.titleRename.IsRenaming;

    /// <summary>Opens the edit box over the title, with the name selected.</summary>
    public void BeginRenameTitle() {
      this.titleRename.Begin();
    }

    /// <summary>Closes the title's edit box; with <paramref name="save"/> a changed, non-blank name is kept until Save.</summary>
    public void EndRenameTitle(bool save) {
      this.titleRename.End(save);
    }

    /// <summary>The panel is gone: closes without saving and offers to copy what was changed.</summary>
    public bool CloseWithOwner() {
      EndRenameTitle(save: true);
      if (!this.Saved && this.viewModel.HasChanges && !TextEditWindow.IsExiting) {
        UnsavedText.Tell("Run command", "The changes to " + this.nameTitle.InText(this.viewModel.Name) + " were not saved, because the panel was closed.", this.viewModel.AsText, this.viewModel.Icons.SolidIcons);
      }
      Close();
      return true;
    }

    /// <summary>True when the user saved; false after Cancel, X or Esc.</summary>
    public bool Saved { get; private set; }

    /// <summary>
    /// Opens the window as a dialog for a run command, centred on the screen of the MDSHO window the command belongs to.
    /// </summary>
    /// <param name="shortcut">The run command.</param>
    /// <param name="isNewCommand">True when the command was just created (cmd.exe and "keep window open" are preset).</param>
    public static void ShowFor(ShortcutViewModel shortcut, bool isNewCommand) {
      try {
        ModalClickFeedback.ShowDialog(Create(shortcut, isNewCommand, FindOwner(shortcut)));
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }

    /// <summary>Whether a window is the active one. Tests replace it, since off-screen test windows are never activated.</summary>
    public static Func<Window, bool> IsActiveWindow = window => window.IsActive;

    /// <summary>
    /// The window to open over, which is the MDSHO window the user clicked in: the active one of the command's window and
    /// its clones (a clone shows the same buttons and can be on another screen). Else the command's own window, else any
    /// open clone of it, else the active window, else null.
    /// </summary>
    public static Window FindOwner(ShortcutViewModel shortcut) {
      Window[] open = Application.Current?.Windows.OfType<Window>().Where(w => w.IsVisible).ToArray() ?? new Window[0];
      PanelViewModel owningWindow = shortcut?.OwningPanel;
      if (owningWindow != null) {
        Window[] family = open.Where(w => w.DataContext is PanelViewModel vm && (vm == owningWindow || owningWindow.Clones.Contains(vm))).ToArray();
        Window found = family.FirstOrDefault(IsActiveWindow)
          ?? family.FirstOrDefault(w => w.DataContext == owningWindow)
          ?? family.FirstOrDefault();
        if (found != null) {
          return found;
        }
      }
      return open.FirstOrDefault(IsActiveWindow);
    }

    /// <summary>
    /// Creates the window for a run command without showing it. With an owner it is centred in the work area of the
    /// owner's screen; without one it is centred on the primary screen.
    /// </summary>
    public static RunCommandWindow Create(ShortcutViewModel shortcut, bool isNewCommand, Window owner) {
      RunCommandWindow window = new RunCommandWindow(new RunCommandViewModel(shortcut, isNewCommand));
      if (owner != null) {
        DialogPlacement.CenterOnScreenOf(window, owner);
      } else {
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
      }
      return window;
    }

    /// <summary>Creates the Examples popup, owned by this window and centred on this window's screen, without showing it.</summary>
    public RunCommandExamplesWindow CreateExamples() {
      RunCommandExamplesWindow examples = new RunCommandExamplesWindow(this.viewModel);
      // Centred on this window, at 80 % of its size (never below the popup's minimum size).
      DialogPlacement.CenterOnWindow(examples, this, ExamplesSizeRatio);
      return examples;
    }

    /// <summary>The Examples popup opens at this share of the Run command window's width and height.</summary>
    public const double ExamplesSizeRatio = 0.8;

#if DEBUG
    private const string TitleSuffix = " DEBUG";
#else
    private const string TitleSuffix = "";
#endif

    private void ButtonSave_Click(object sender, RoutedEventArgs e) {
      // A name still being typed in the title counts.
      EndRenameTitle(save: true);
      // Refused while there is a syntax error: the view model shows "Fix the error to save.".
      if (!this.viewModel.Save()) {
        return;
      }
      this.Saved = true;
      Close();
    }

    // A group value button: inserts its token at the caret of the arguments box and puts the focus back there.
    private void GroupValueButton_Click(object sender, RoutedEventArgs e) {
      if (!(sender is FrameworkElement element) || !(element.DataContext is Core.GroupValueItem item)) {
        return;
      }
      int caret = this.viewModel.InsertGroupValue(item, this.TextArguments.SelectionStart, this.TextArguments.SelectionLength);
      this.TextArguments.CaretIndex = caret;
      this.TextArguments.Focus();
    }

    // Esc works like Cancel (a ComboBox list that is open closes first). While renaming the title, Enter and Esc only
    // close the edit box.
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e) {
      if (this.titleRename.HandleKey(e)) {
        return;
      }
      if (e.Key == Key.Escape && !this.ComboProgram.IsDropDownOpen) {
        e.Handled = true;
        Close();
      }
    }

    // Maximising is a double-click on the title bar (there is no maximise button).
    private void KeepContentInsideWhenMaximized() {
      bool maximized = this.WindowState == WindowState.Maximized;
      // A maximised borderless window reaches past the screen edges by the resize border: keep the content inside.
      this.RootGrid.Margin = maximized ? new Thickness(7) : new Thickness(0);
    }

    private void ShowExamples() {
      ModalClickFeedback.ShowDialog(CreateExamples());
    }

    private void BrowseProgram() {
      Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog {
        Title = "Choose a program",
        Filter = "Programs (*.exe)|*.exe|All files (*.*)|*.*",
        CheckFileExists = true
      };
      if (dialog.ShowDialog(this) == true) {
        this.viewModel.Program = dialog.FileName;
      }
    }

    private void BrowseFolder() {
      Microsoft.Win32.OpenFolderDialog dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the working folder" };
      if (dialog.ShowDialog(this) == true) {
        this.viewModel.WorkingFolder = dialog.FolderName;
      }
    }
  }
}
