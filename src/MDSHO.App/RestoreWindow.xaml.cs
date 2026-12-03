using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using MDSHO.Helpers;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>
  /// Restore (Settings > Backups > Restore...): a table of the backups that can be restored (When, Who: the PC that made it,
  /// Where, Reason, Size), newest first, from this PC's backup folder and, when sync is on, every PC's backups in the sync place. Restore replaces this
  /// PC's data with the chosen one (it asks once, backs up the current data first, then MDSHO restarts); Browse... picks
  /// any .zip (an export, or a backup kept elsewhere). The list and a backup in the sync place are read off the UI thread.
  /// </summary>
  public partial class RestoreWindow : Window {

    /// <summary>Restores a zip over this PC's data; true when MDSHO restarts (App.RestoreFrom). Tests replace it.</summary>
    public static Func<string, Window, bool> Restore = (zip, owner) => ((App)Application.Current).RestoreFrom(zip, owner);

    /// <summary>Asks for a .zip file, starting in the folder given (or the dialog's own choice); null when cancelled. Tests replace it.</summary>
    public static Func<Window, string, string> PickZip = AskForZip;

    private readonly BackupService backups;
    private bool busy;

    /// <summary>Creates the window and starts reading the list of backups.</summary>
    public RestoreWindow(BackupService backups) {
      this.backups = backups ?? throw new ArgumentNullException(nameof(backups));
      InitializeComponent();
      IconGlyphs icons = new IconGlyphs(true);
      this.TitleBar.Glyph = icons.Database;
      this.TitleBar.CloseGlyph = icons.Times;
      this.ListRestorePoints.SelectionChanged += (s, e) => ShowState();
      this.ListRestorePoints.MouseDoubleClick += (s, e) => { if (this.ListRestorePoints.SelectedItem != null) { RestoreSelected(); } };
      this.ButtonRestore.Click += (s, e) => RestoreSelected();
      this.ButtonBrowse.Click += (s, e) => Browse();
      this.ButtonCancel.Click += (s, e) => Close();
      this.PreviewKeyDown += (s, e) => {
        if (e.Key == Key.Escape) {
          e.Handled = true;
          Close();
        }
      };
      // Every outer margin of the body and the bottom bar equals the button height, like the other windows.
      this.ButtonRestore.SizeChanged += (s, e) => {
        Thickness margin = new Thickness(this.ButtonRestore.ActualHeight);
        this.BodyContent.Margin = margin;
        this.FooterContent.Margin = margin;
      };
      ShowNote("Looking for backups...");
      Loading = LoadAsync();
      ShowState();
    }

    /// <summary>Reading the list (tests wait for it).</summary>
    public Task Loading { get; }

    /// <summary>The last restore started (tests wait for it).</summary>
    public Task RestoreTask { get; private set; } = Task.CompletedTask;

    private async Task LoadAsync() {
      RestorePointList list;
      try {
        list = await Task.Run(() => this.backups.RestorePoints());
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "The backups could not be listed");
        ShowNote("The backups could not be listed: " + ex.Message);
        return;
      }
      this.ListRestorePoints.ItemsSource = list.Points;
      if (list.Points.Count == 0) {
        ShowNote(list.Note ?? "No backups yet. Use Browse... to restore an export or a backup kept elsewhere.");
      } else {
        ShowNote(list.Note);
      }
      ShowState();
    }

    private void ShowNote(string text) {
      this.TextNote.Text = text ?? "";
      this.TextNote.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowState() {
      this.ButtonRestore.IsEnabled = !this.busy && this.ListRestorePoints.SelectedItem is RestorePoint;
      this.ButtonBrowse.IsEnabled = !this.busy;
    }

    private void RestoreSelected() {
      if (this.busy || !(this.ListRestorePoints.SelectedItem is RestorePoint point)) {
        return;
      }
      RestoreTask = RestorePointAsync(point);
    }

    // A backup in the sync place is copied to a temp file first (off the UI thread), and that copy deleted afterwards.
    private async Task RestorePointAsync(RestorePoint point) {
      this.busy = true;
      ShowState();
      string temp = Path.Combine(Path.GetTempPath(), "MDSHO-restore-" + Guid.NewGuid().ToString("N"));
      try {
        string zip;
        try {
          if (!point.IsOnThisPc) {
            ShowNote("Getting the backup from " + point.Where + "...");
          }
          zip = await Task.Run(() => point.LocalFile(temp));
        } catch (Exception ex) {
          Common.AppLog.Warning(ex, "The backup {Name} could not be read from {Where}", point.FileName, point.Where);
          ShowNote("The backup could not be read from " + point.Where + ". Check the connection and try again.");
          return;
        }
        ShowNote(null);
        RestoreFile(zip);
      } finally {
        DeleteQuietly(temp);
        this.busy = false;
        if (IsLoaded) {
          ShowState();
        }
      }
    }

    private void Browse() {
      if (this.busy) {
        return;
      }
      string zip = PickZip(this, StartFolder());
      if (!string.IsNullOrEmpty(zip)) {
        RestoreFile(zip);
      }
    }

    // Restores and closes when MDSHO restarts; a No or a failure keeps the window.
    private void RestoreFile(string zip) {
      if (Restore(zip, this)) {
        Close();
      }
    }

    private string StartFolder() {
      try {
        return this.backups.ImportStartFolder() ?? "";
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "The backup folder could not be found for Restore");
        return "";
      }
    }

    private static string AskForZip(Window owner, string startFolder) {
      Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog {
        Title = "Restore MDSHO data",
        Filter = "MDSHO backup or export (*.zip)|*.zip",
        CheckFileExists = true,
        InitialDirectory = startFolder ?? ""
      };
      return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    private static void DeleteQuietly(string folder) {
      try {
        if (Directory.Exists(folder)) {
          Directory.Delete(folder, true);
        }
      } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
        Common.AppLog.Warning(ex, "The temporary copy of a backup could not be deleted: {Folder}", folder);
      }
    }
  }
}
