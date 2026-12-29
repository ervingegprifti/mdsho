using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Infrastructure;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// MDSHO never looks at the target of a button on its own. It learns whether it is a file, a folder or gone when the
  /// button is made or used, and remembers it on this PC (database version 38, Shortcuts.TargetState).
  /// </summary>
  public class TargetLearnTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly AppViewModel app = new AppViewModel();
    private readonly PanelViewModel win;
    private readonly Func<string, bool> oldExists = ShortcutViewModel.DirectoryExists;
    private readonly Func<string, bool> oldFileExists = ShortcutViewModel.FileExists;
    private readonly Func<string, bool> oldSlow = ShortcutViewModel.IsSlowPath;
    private readonly Action<Action> oldRunner = ShortcutViewModel.BackgroundRunner;
    private readonly Action<ProcessStartInfo> oldStarter = ShortcutViewModel.ProcessStarter;
    private readonly Action<string, string, string> oldError = Dialogs.ShowError;
    private readonly IShellLinkWriter oldWriter = ShortcutFileService.LinkWriter;
    private readonly List<string> touched = new List<string>();
    private readonly HashSet<string> folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly List<Action> queued = new List<Action>();
    private readonly List<string> errors = new List<string>();
    private readonly FakeLinks links = new FakeLinks();
    private Exception fails;
    private int started;

    private sealed class FakeLinks : IShellLinkWriter {
      public string Target = "";
      public void CreateLnk(string lnkFilePath, string targetPath, string workingFolder) { File.WriteAllText(lnkFilePath, targetPath); }
      public void CreateUrl(string urlFilePath, string url) { File.WriteAllText(urlFilePath, url); }
      public string ReadTarget(string lnkFilePath) => Target;
    }

    public TargetLearnTests() {
      ShortcutViewModel.DirectoryExists = p => { touched.Add(p); return folders.Contains(p); };
      ShortcutViewModel.FileExists = p => { touched.Add(p); return files.Contains(p) || (p.StartsWith(db.Folder) && File.Exists(p)); };
      ShortcutViewModel.IsSlowPath = p => p.StartsWith(@"\\") || p.StartsWith("Z:");
      ShortcutViewModel.BackgroundRunner = a => queued.Add(a);
      ShortcutViewModel.ProcessStarter = psi => { started++; if (fails != null) { throw fails; } };
      Dialogs.ShowError = (caption, error, detail) => errors.Add(error + "|" + detail);
      ShortcutFileService.LinkWriter = links;
      win = app.AddPanel("TEST", 0, 0);
    }
    public void Dispose() {
      ShortcutViewModel.DirectoryExists = oldExists;
      ShortcutViewModel.FileExists = oldFileExists;
      ShortcutViewModel.IsSlowPath = oldSlow;
      ShortcutViewModel.BackgroundRunner = oldRunner;
      ShortcutViewModel.ProcessStarter = oldStarter;
      Dialogs.ShowError = oldError;
      ShortcutFileService.LinkWriter = oldWriter;
      db.Dispose();
    }

    // A button already in the database, as at the next start.
    private ShortcutViewModel Button(string target, long state = TargetStates.Unknown, string ext = ".lnk") {
      Shortcut row = DataStore.Shortcuts.Create(null, win.ID, "Button", target, ext, Identifiers.NewGuid());
      DataStore.Shortcuts.UpdateTargetState(row.ID, state);
      return ViewModelFactory.ShortcutToViewModel(app, null, DataStore.Shortcuts.Get(row.ID));
    }
    private static long Saved(ShortcutViewModel s) => DataStore.Shortcuts.Get(s.ID).TargetState;

    // ---- The icon without looking ----

    [Theory]
    [InlineData(@"C:\Work", true)]
    [InlineData(@"C:\", true)]
    [InlineData(@"C:\Work\report.txt", false)]
    [InlineData(@"C:\My.Folder\", true)]
    [InlineData(@"\\server\share", true)]
    [InlineData(@"\\server\share\", true)]
    [InlineData(@"\\wsl.localhost\Ubuntu-24.04\home\tester", true)]
    [InlineData(@"\\wsl.localhost\Ubuntu-24.04", true)]
    [InlineData(@"C:\Users\me\.ssh", true)]
    [InlineData(@"C:\Tools\7z.exe", false)]
    [InlineData(@"C:\Music\song.mp3", false)]
    [InlineData("C:/Work/notes.md", false)]
    [InlineData("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_folder_is_told_from_a_file_by_the_name(string path, bool folder) {
      Assert.Equal(folder, TargetStates.LooksLikeFolder(path));
    }

    [Theory]
    [InlineData(TargetStates.Unknown, ShortcutTargetKind.Folder)]
    [InlineData(TargetStates.File, ShortcutTargetKind.File)]
    [InlineData(TargetStates.Folder, ShortcutTargetKind.Folder)]
    [InlineData(TargetStates.Missing, ShortcutTargetKind.Missing)]
    [InlineData(99, ShortcutTargetKind.Folder)]
    public void Loading_shows_what_is_remembered_and_looks_at_nothing(long state, ShortcutTargetKind kind) {
      Assert.Equal(kind, Button(@"C:\Work", state).TargetKind);
      Assert.Equal(ShortcutTargetKind.File, Button(@"C:\Work\a.txt").TargetKind);
      Button(@"\\server\share\a.txt");
      Button(@"\\wsl.localhost\Ubuntu\home");
      Assert.Empty(touched);
      Assert.Empty(queued);
    }

    // ---- A new button ----

    [Fact]
    public void A_dropped_file_and_folder_are_known_at_once() {
      folders.Add(@"C:\My.Folder");
      files.Add(@"C:\LICENSE");
      List<ShortcutViewModel> created = new List<ShortcutViewModel>();
      win.AddDroppedFiles(new[] { @"C:\My.Folder", @"C:\LICENSE" }, null, win, created);
      Assert.Equal(new[] { ShortcutTargetKind.Folder, ShortcutTargetKind.File }, created.Select(s => s.TargetKind));
      Assert.Equal(new[] { TargetStates.Folder, TargetStates.File }, created.Select(Saved));
    }

    [Theory]
    [InlineData(@"\\server\share\docs")]
    [InlineData(@"\\wsl.localhost\Ubuntu\home")]
    [InlineData(@"Z:\docs")]
    public void A_dropped_network_place_is_not_looked_at(string target) {
      List<ShortcutViewModel> created = new List<ShortcutViewModel>();
      win.AddDroppedFiles(new[] { target }, null, win, created);
      Assert.Empty(touched);
      Assert.Empty(queued);
      Assert.Equal((TargetStates.Unknown, ShortcutTargetKind.Folder), (Saved(created[0]), created[0].TargetKind));
    }

    [Fact]
    public void A_copy_keeps_what_is_known() {
      ShortcutViewModel s = Button(@"C:\Work\a.txt", TargetStates.Missing);
      Assert.Equal(TargetStates.Missing, ViewModelFactory.CreateShortcutCopy(s, null, win).TargetState);
    }

    // ---- Learning from a click ----

    [Fact]
    public void A_click_that_can_not_open_a_missing_target_shows_the_warning_icon_and_keeps_it() {
      ShortcutViewModel s = Button(@"C:\Work\a.txt");
      List<string> raised = new List<string>();
      s.PropertyChanged += (o, e) => raised.Add(e.PropertyName);
      fails = new Win32Exception(ShortcutViewModel.ErrorCancelled);
      s.RunShortcut(false);
      Assert.Equal(ShortcutTargetKind.Missing, s.TargetKind);
      Assert.Contains(nameof(ShortcutViewModel.TargetKind), raised);
      Assert.Equal(TargetStates.Missing, Saved(s));
      Assert.Contains(ShortcutViewModel.TargetNotFoundText, Assert.Single(errors));
      Assert.Equal(ShortcutTargetKind.Missing, ViewModelFactory.ShortcutToViewModel(app, null, DataStore.Shortcuts.Get(s.ID)).TargetKind);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(53)]
    public void Any_failure_with_the_target_gone_shows_the_warning_icon(int code) {
      ShortcutViewModel s = Button(@"C:\Work\a.txt", TargetStates.File);
      fails = new Win32Exception(code);
      s.RunShortcut(false);
      Assert.Equal((ShortcutTargetKind.Missing, TargetStates.Missing), (s.TargetKind, Saved(s)));
      Assert.Single(errors);
    }

    [Fact]
    public void A_failure_with_the_target_still_there_keeps_the_icon() {
      files.Add(@"C:\Work\a.xyz");
      ShortcutViewModel s = Button(@"C:\Work\a.xyz", TargetStates.File);
      fails = new Win32Exception(1155);
      s.RunShortcut(false);
      Assert.Equal((ShortcutTargetKind.File, TargetStates.File), (s.TargetKind, Saved(s)));
      fails = new Win32Exception(ShortcutViewModel.ErrorCancelled);
      errors.Clear();
      s.RunShortcut(true);
      Assert.Empty(errors);
    }

    [Fact]
    public void A_later_click_that_works_takes_the_warning_icon_away() {
      folders.Add(@"C:\My.Folder");
      ShortcutViewModel s = Button(@"C:\My.Folder", TargetStates.Missing);
      s.RunShortcut(false);
      Assert.Equal((ShortcutTargetKind.Folder, TargetStates.Folder), (s.TargetKind, Saved(s)));
    }

    [Fact]
    public void A_click_that_works_though_the_target_is_not_found_goes_by_the_name_again() {
      ShortcutViewModel s = Button(@"C:\Work\moved.txt", TargetStates.Missing);
      s.RunShortcut(false);
      Assert.Equal((ShortcutTargetKind.File, TargetStates.Unknown), (s.TargetKind, Saved(s)));
    }

    [Fact]
    public void The_first_click_learns_and_the_next_ones_look_at_nothing() {
      folders.Add(@"C:\My.Folder");
      ShortcutViewModel s = Button(@"C:\My.Folder");
      Assert.Equal(ShortcutTargetKind.File, s.TargetKind);
      s.RunShortcut(false);
      Assert.Equal(ShortcutTargetKind.Folder, s.TargetKind);
      touched.Clear();
      s.RunShortcut(false);
      Assert.Empty(touched);
      Assert.Equal(2, started);
    }

    [Fact]
    public void A_network_place_is_learned_in_the_background_after_it_opened() {
      folders.Add(@"\\server\share\v1.beta");
      ShortcutViewModel s = Button(@"\\server\share\v1.beta");
      // Without the test runner's own queue the answer is taken at once (the app takes it on the UI thread).
      System.Threading.SynchronizationContext.SetSynchronizationContext(null);
      s.RunShortcut(false);
      Assert.Empty(touched);
      Assert.Single(queued)();
      Assert.Equal((ShortcutTargetKind.Folder, TargetStates.Folder), (s.TargetKind, Saved(s)));
    }

    [Fact]
    public void A_dropped_shortcut_file_is_missing_when_the_place_written_in_it_is_gone() {
      links.Target = @"C:\Gone\tool.exe";
      ShortcutViewModel s = Button(Path.Combine(db.Folder, "x.lnk"));
      Assert.Equal(ShortcutTargetKind.File, s.TargetKind);
      fails = new Win32Exception(ShortcutViewModel.ErrorCancelled);
      s.RunShortcut(false);
      Assert.Equal((ShortcutTargetKind.Missing, TargetStates.Missing), (s.TargetKind, Saved(s)));
      Assert.Contains(ShortcutViewModel.TargetNotFoundText, Assert.Single(errors));
      fails = null;
      s.RunShortcut(false);
      Assert.Equal((ShortcutTargetKind.File, TargetStates.File), (s.TargetKind, Saved(s)));
    }

    [Fact]
    public void A_dropped_shortcut_file_into_a_Linux_that_is_not_here_opens_nothing() {
      Func<string, bool> old = ShortcutViewModel.WslDistroInstalled;
      ShortcutViewModel.WslDistroInstalled = name => false;
      try {
        links.Target = @"\\wsl.localhost\Debian\home";
        ShortcutViewModel s = Button(Path.Combine(db.Folder, "x.lnk"));
        s.RunShortcut(false);
        Assert.Equal(0, started);
        Assert.StartsWith("Debian is not installed", Assert.Single(errors));
        // It works on another PC: not broken.
        Assert.Equal((ShortcutTargetKind.File, TargetStates.Unknown), (s.TargetKind, Saved(s)));
      } finally {
        ShortcutViewModel.WslDistroInstalled = old;
      }
    }

    [Fact]
    public void Web_links_and_commands_never_look() {
      Button("https://example.com", ext: ".url").RunShortcut(false);
      ShortcutViewModel link = Button("https://example.com");
      fails = new Win32Exception(2);
      link.RunShortcut(false);
      Assert.Equal((ShortcutTargetKind.WebLink, TargetStates.Unknown), (link.TargetKind, Saved(link)));
      Assert.Empty(touched);
      Assert.Empty(queued);
    }

    // ---- The database ----

    [Fact]
    public void Version_38_adds_the_state_not_known_and_rows_do_not_count_as_changed() {
      long id = Button(@"C:\a.txt").ID;
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5, ChangedBy = 'other-pc'");
      db.DropSyncTriggers();
      db.Exec("ALTER TABLE Shortcuts DROP COLUMN TargetState; PRAGMA user_version = 37;");
      DataStore.Upgrade();
      Assert.Equal(38, AppConstants.DatabaseVersion);
      Assert.Equal(38, db.Scalar("PRAGMA user_version"));
      Shortcut row = DataStore.Shortcuts.Get(id);
      Assert.Equal((0L, 5L, "other-pc"), (row.TargetState, row.ChangedAt, row.ChangedBy));
      DataStore.Shortcuts.UpdateTargetState(id, TargetStates.Folder);
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 38).Apply(c);
      }
      Assert.Equal(TargetStates.Folder, DataStore.Shortcuts.Get(id).TargetState);
    }

    [Fact]
    public void The_state_is_local_not_a_change_and_kept_when_the_whole_row_is_written() {
      Assert.Equal(SyncScope.Local, SyncFields.Of("Shortcuts", "TargetState")?.Scope);
      long id = Button(@"C:\a.txt").ID;
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5, ChangedBy = 'other-pc'");
      DataStore.Shortcuts.UpdateTargetState(id, TargetStates.Missing);
      Shortcut row = DataStore.Shortcuts.Get(id);
      Assert.Equal((TargetStates.Missing, 5L, "other-pc"), (row.TargetState, row.ChangedAt, row.ChangedBy));
      DataStore.Shortcuts.Update(row);
      Assert.Equal(TargetStates.Missing, DataStore.Shortcuts.Get(id).TargetState);
    }

    [Fact]
    public void An_export_carries_the_state() {
      Button(@"C:\a.txt", TargetStates.Missing);
      string zip = Path.Combine(db.Folder, "a.zip");
      DataExporter.Export(zip);
      db.Exec("UPDATE Shortcuts SET TargetState = 0");
      DataImporter.Import(zip, ImportMode.Replace);
      Assert.Equal(TargetStates.Missing, DataStore.Shortcuts.GetAll().Single(s => s.Target == @"C:\a.txt").TargetState);
    }

    [Fact]
    public void The_database_page_lists_version_38_and_the_column() {
      string page = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "database.md"));
      Assert.Contains("**database version 38**", page);
      Assert.Contains("| 38 | 2.10.0 |", page);
      Assert.Contains("| `TargetState` | INTEGER | NOT NULL | `0` |", page);
    }

    // ---- The real shortcut files ----

    [Theory]
    [InlineData(@"C:\No such folder\gone.txt")]
    [InlineData(@"C:\Windows")]
    public void The_target_written_in_a_link_file_can_be_read(string target) {
      string path = Path.Combine(db.Folder, "real.lnk");
      new ShellLinkWriter().CreateLnk(path, target, db.Folder);
      Assert.Equal(target, new ShellLinkWriter().ReadTarget(path), ignoreCase: true);
    }

    [Fact]
    public void A_link_file_that_can_not_be_read_has_no_target() {
      Assert.Equal("", new ShellLinkWriter().ReadTarget(Path.Combine(db.Folder, "none.lnk")));
    }
  }
}
