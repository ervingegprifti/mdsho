using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MDSHO.Common;
using MDSHO.Helpers;
using MDSHO.Infrastructure;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>
  /// The Edit hotkey window: the name (in the title), the keys, the app to send them to, an optional window title and
  /// what to do when the app isn't open. Nothing is saved until Save; Cancel, the X button and Esc close it without saving.
  /// </summary>
  public partial class HotkeyWindow : Window, ICloseWithOwner {
    private readonly NameTitle nameTitle;
    private readonly TitleRename titleRename;
    private bool showingApp;

    /// <summary>The tooltip of the hotkey's title.</summary>
    public const string RenameTitleToolTip = "Click twice slowly to rename the hotkey";

    /// <summary>The window's view model.</summary>
    public HotkeyEditViewModel ViewModel { get; }

    /// <summary>True when the user saved; false after Cancel, X or Esc.</summary>
    public bool Saved { get; private set; }

    /// <summary>The apps with a window now, one entry per program. Tests replace it.</summary>
    public static Func<IReadOnlyList<RunningApp>> RunningAppsProvider { get; set; } = FindRunningApps;

    /// <summary>Creates the window for a hotkey button.</summary>
    public HotkeyWindow(HotkeyEditViewModel viewModel) {
      InitializeComponent();
      this.ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
      this.DataContext = viewModel;
      this.nameTitle = new NameTitle(this, this.TextTitle, this.TextTitleBlur, viewModel.Shortcut, "Hotkey", () => this.ViewModel.Name, TitleSuffix);
      ShowApp();
      viewModel.PropertyChanged += (s, e) => {
        if (e.PropertyName == nameof(HotkeyEditViewModel.Name)) { this.nameTitle.Show(); }
        if (e.PropertyName == nameof(HotkeyEditViewModel.AppName)) { ShowApp(); }
      };
      this.titleRename = new TitleRename(this, this.TextTitle, this.nameTitle, this.TextTitleEdit, RenameTitleToolTip,
        () => this.ViewModel.Name, name => this.ViewModel.Name = name,
        () => { if (this.IsActive) { this.KeysBox.Focus(); } },
        () => TitleRename.ToggleMaximize(this));

      IconGlyphs icons = viewModel.Icons;
      this.Icon = GlyphIcon.Create(icons.Hotkey, null, IconGlyphs.HotkeyFont);

      // The keys box records while it has the focus; clicking it starts again.
      this.KeysBox.MouseLeftButtonDown += (s, e) => { this.KeysBox.Focus(); this.ViewModel.StartRecording(); e.Handled = true; };
      this.KeysBox.GotKeyboardFocus += (s, e) => this.ViewModel.StartRecording();
      this.KeysBox.LostKeyboardFocus += (s, e) => this.ViewModel.CancelRecording();

      this.ButtonOtherKeys.ContextMenu = BuildOtherKeysMenu();
      this.ButtonOtherKeys.Click += (s, e) => {
        ContextMenu menu = this.ButtonOtherKeys.ContextMenu;
        menu.PlacementTarget = this.ButtonOtherKeys;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
      };

      this.ComboApp.SelectionChanged += (s, e) => {
        if (!this.showingApp && this.ComboApp.SelectedItem is RunningApp app) {
          this.ViewModel.ChooseApp(app);
        }
      };
      this.ButtonBrowseApp.Click += (s, e) => BrowseApp();
      this.ButtonTest.Click += async (s, e) => {
        try {
          await this.ViewModel.TestAsync();
        } catch (Exception ex) {
          ErrorDialog.ShowDialog(ex);
        }
      };
      this.ButtonSave.Click += ButtonSave_Click;
      this.ButtonCancel.Click += (s, e) => Close();
      this.ButtonClose.Click += (s, e) => Close();
      this.PreviewKeyDown += Window_PreviewKeyDown;
      this.StateChanged += (s, e) => this.RootGrid.Margin = this.WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
      // Every outer margin of the fields and of the bottom bar equals the button height, like in the other edit windows.
      this.ButtonSave.SizeChanged += (s, e) => {
        Thickness margin = new Thickness(this.ButtonSave.ActualHeight);
        this.BodyContent.Margin = margin;
        this.FooterContent.Margin = margin;
      };
    }

    /// <summary>
    /// Opens the window as a dialog for a hotkey button, centred on the screen of the MDSHO window the button belongs to.
    /// </summary>
    public static void ShowFor(ShortcutViewModel shortcut, bool isNew) {
      try {
        ModalClickFeedback.ShowDialog(Create(shortcut, isNew, RunCommandWindow.FindOwner(shortcut), RunningAppsProvider()));
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }

    /// <summary>Creates the window without showing it; with an owner it is centred on the owner's screen.</summary>
    public static HotkeyWindow Create(ShortcutViewModel shortcut, bool isNew, Window owner, IReadOnlyList<RunningApp> runningApps) {
      HotkeyWindow window = new HotkeyWindow(new HotkeyEditViewModel(shortcut, isNew, runningApps ?? Array.Empty<RunningApp>()));
      if (owner != null) {
        DialogPlacement.CenterOnScreenOf(window, owner);
      } else {
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
      }
      return window;
    }

    /// <summary>The panel is gone: closes without saving and offers to copy what was changed.</summary>
    public bool CloseWithOwner() {
      this.titleRename.End(save: true);
      if (!this.Saved && this.ViewModel.HasChanges && !TextEditWindow.IsExiting) {
        UnsavedText.Tell("Hotkey", "The changes to " + this.nameTitle.InText(this.ViewModel.Name) + " were not saved, because the panel was closed.", this.ViewModel.AsText, this.ViewModel.Icons.SolidIcons);
      }
      Close();
      return true;
    }

    private static IReadOnlyList<RunningApp> FindRunningApps() {
      try {
        return new AppWindows().All()
          .Where(w => !string.IsNullOrEmpty(w.ExePath))
          .GroupBy(w => w.ExePath, StringComparer.OrdinalIgnoreCase)
          .Select(g => new RunningApp(g.Key, g.Count()))
          .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
          .ToList();
      } catch (Exception ex) {
        AppLog.Warning(ex, "Could not list the open apps");
        return Array.Empty<RunningApp>();
      }
    }

    private ContextMenu BuildOtherKeysMenu() {
      ContextMenu menu = new ContextMenu();
      MenuItem win = new MenuItem { Header = "Win", IsCheckable = true, ToolTip = "Adds or removes Win, which the box can't catch" };
      win.Click += (s, e) => this.ViewModel.ToggleWin();
      menu.Opened += (s, e) => win.IsChecked = this.ViewModel.HasWin;
      menu.Items.Add(win);
      menu.Items.Add(new Separator());
      MenuItem fKeys = new MenuItem { Header = "F13 … F24" };
      foreach (OtherKey other in HotkeyEditViewModel.OtherKeys) {
        MenuItem item = new MenuItem { Header = other.Label };
        int key = other.Key;
        item.Click += (s, e) => this.ViewModel.UseOtherKey(key);
        if (key >= 0x7C && key <= 0x87) {
          fKeys.Items.Add(item);
          if (fKeys.Parent == null) { menu.Items.Add(fKeys); }
        } else {
          menu.Items.Add(item);
        }
      }
      return menu;
    }

#if DEBUG
    private const string TitleSuffix = " DEBUG";
#else
    private const string TitleSuffix = "";
#endif

    // The box shows the app's name; choosing it in code must not count as the user choosing a running app.
    private void ShowApp() {
      this.showingApp = true;
      try {
        RunningApp running = this.ViewModel.RunningApps.FirstOrDefault(a => AppNames.Same(a.ExeName, this.ViewModel.AppName));
        this.ComboApp.SelectedItem = running;
        this.ComboApp.Text = this.ViewModel.AppDisplay;
      } finally {
        this.showingApp = false;
      }
    }

    private void BrowseApp() {
      Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog {
        Title = "Choose the app",
        Filter = "Programs (*.exe)|*.exe",
        CheckFileExists = true
      };
      if (dialog.ShowDialog(this) == true) {
        this.ViewModel.ChooseAppFile(dialog.FileName);
      }
    }

    private void ButtonSave_Click(object sender, RoutedEventArgs e) {
      this.titleRename.End(save: true);
      if (!this.ViewModel.Save()) {
        return;
      }
      this.Saved = true;
      Close();
    }

    // While the keys box records, every key goes to it (Alt and F10 arrive as System keys). Otherwise Esc closes.
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e) {
      if (this.titleRename.HandleKey(e)) {
        return;
      }
      if (this.ViewModel.IsRecording && this.KeysBox.IsKeyboardFocused) {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        e.Handled = this.ViewModel.KeyPressed(CurrentModifiers(), KeyInterop.VirtualKeyFromKey(key));
        if (!this.ViewModel.IsRecording) {
          // Done or cancelled: leave the box so Enter saves and Esc closes again.
          this.ButtonSave.Focus();
        }
        return;
      }
      if (e.Key == Key.Escape && !this.ComboApp.IsDropDownOpen) {
        e.Handled = true;
        Close();
      }
    }

    private static HotkeyModifiers CurrentModifiers() {
      ModifierKeys held = Keyboard.Modifiers;
      HotkeyModifiers modifiers = 0;
      if ((held & ModifierKeys.Control) != 0) { modifiers |= HotkeyModifiers.Control; }
      if ((held & ModifierKeys.Shift) != 0) { modifiers |= HotkeyModifiers.Shift; }
      if ((held & ModifierKeys.Alt) != 0) { modifiers |= HotkeyModifiers.Alt; }
      if ((held & ModifierKeys.Windows) != 0) { modifiers |= HotkeyModifiers.Win; }
      return modifiers;
    }
  }
}
