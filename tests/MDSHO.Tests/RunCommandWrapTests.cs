using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Microsoft.Data.Sqlite;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Database version 31: a run command keeps Wrap text (Shortcuts.ProcessWrapText), the title bar button of the Run
  /// command window left of Examples. It wraps both the arguments and Will run as, is off at first (both no wrap, with
  /// a sideways scroll bar), saves at once on each click (also when the window is then cancelled), is synced, and a
  /// copied, exported or imported command keeps it.
  /// </summary>
  public class RunCommandWrapTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly string work = Path.Combine(Path.GetTempPath(), "MDSHO.Tests", Guid.NewGuid().ToString("N"));
    private readonly Action<ShortcutViewModel, bool> oldEditor = ShortcutViewModel.OpenRunCommandEditor;
    private readonly AppViewModel app;
    private readonly PanelViewModel win;

    public RunCommandWrapTests() {
      Directory.CreateDirectory(work);
      ShortcutViewModel.OpenRunCommandEditor = (s, isNew) => { };
      app = new AppViewModel();
      win = app.AddPanel("TEST", 0, 0);
    }

    public void Dispose() {
      ShortcutViewModel.OpenRunCommandEditor = oldEditor;
      db.Dispose();
      try { Directory.Delete(work, true); } catch (IOException) { }
    }

    private static IShortcutRepository Shortcuts => DataStore.Shortcuts;

    private long Column() {
      return db.Scalar("SELECT count(*) FROM pragma_table_info('Shortcuts') WHERE name = 'ProcessWrapText'");
    }

    private ShortcutViewModel Command() {
      ShortcutViewModel s = ViewModelFactory.NewProcessCommandShortcut(app, null, win);
      win.RootShortcuts.Add(s);
      s.ProcessFileName = "cmd.exe";
      s.ProcessArguments = "/K ping localhost";
      return s;
    }

    private static Shortcut Row(ShortcutViewModel s) => Shortcuts.Get(s.ID);

    // ---- Schema ----

    [Fact]
    public void Version_31_adds_the_column_off() {
      Assert.True(AppConstants.DatabaseVersion >= 31);
      Assert.Single(SchemaManager.Migrations, m => m.Version == 31);
      Assert.Equal(1, Column());
      Assert.Equal("0", db.ScalarText("SELECT dflt_value FROM pragma_table_info('Shortcuts') WHERE name = 'ProcessWrapText'"));
      Assert.Equal(1, db.Scalar("SELECT \"notnull\" FROM pragma_table_info('Shortcuts') WHERE name = 'ProcessWrapText'"));
    }

    [Fact]
    public void A_v30_database_gets_the_column_off_and_keeps_its_rows() {
      long id = Command().ID;
      // A version 30 database: its sync triggers don't name the column (Ensure makes them again at the upgrade).
      db.DropSyncTriggers();
      db.Exec("ALTER TABLE Shortcuts DROP COLUMN ProcessWrapText; PRAGMA user_version = 30;");
      SqliteConnection.ClearAllPools();
      Assert.Equal(0, Column());
      DataStore.Upgrade();
      Assert.Equal(AppConstants.DatabaseVersion, db.Scalar("PRAGMA user_version"));
      Assert.Single(Directory.GetFiles(db.Folder, "test.sqlite3.bak-v30-*"));
      Shortcut row = Shortcuts.Get(id);
      Assert.Equal((0L, "cmd.exe", "/K ping localhost"), (row.ProcessWrapText, row.ProcessFileName, row.ProcessArguments));
      // The triggers made again watch the new column.
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5 WHERE ID = " + id);
      Shortcuts.UpdateProcessWrapText(id, true);
      Assert.NotEqual(5L, Shortcuts.Get(id).ChangedAt);
    }

    [Fact]
    public void Running_the_v31_step_again_changes_nothing() {
      ShortcutViewModel cmd = Command();
      Shortcuts.UpdateProcessWrapText(cmd.ID, true);
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 31).Apply(c);
      }
      Assert.Equal(1, Row(cmd).ProcessWrapText);
    }

    // ---- Repository ----

    [Fact]
    public void The_repository_saves_reads_keeps_on_a_whole_row_write_and_copies_it() {
      ShortcutViewModel cmd = Command();
      Assert.Equal(0, Row(cmd).ProcessWrapText);
      Shortcuts.UpdateProcessWrapText(cmd.ID, true);
      Assert.Equal(1, Row(cmd).ProcessWrapText);
      Shortcuts.Update(Row(cmd));
      Assert.Equal(1, Row(cmd).ProcessWrapText);
      Assert.Equal(1, Shortcuts.Append(Row(cmd)).ProcessWrapText);
      Shortcuts.UpdateProcessWrapText(cmd.ID, false);
      Assert.Equal(0, Row(cmd).ProcessWrapText);
    }

    [Fact]
    public void It_is_synced_and_a_change_is_a_change_of_the_button() {
      Assert.Equal(SyncScope.Synced, SyncFields.Of("Shortcuts", "ProcessWrapText")?.Scope);
      ShortcutViewModel cmd = Command();
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5, ChangedBy = 'other-pc' WHERE ID = " + cmd.ID);
      Shortcuts.UpdateProcessWrapText(cmd.ID, true);
      Assert.NotEqual(5L, Row(cmd).ChangedAt);
      Assert.NotEqual("other-pc", Row(cmd).ChangedBy);
    }

    // ---- Export and import ----

    private static string Entry(string zip, string name) {
      using (ZipArchive z = ZipFile.OpenRead(zip))
      using (StreamReader r = new StreamReader(z.GetEntry(name).Open())) {
        return r.ReadToEnd();
      }
    }

    [Theory]
    [InlineData(ImportMode.Replace)]
    [InlineData(ImportMode.AddAsNew)]
    public void Exports_carry_it_and_an_import_brings_it_back(ImportMode mode) {
      ShortcutViewModel cmd = Command();
      Shortcuts.UpdateProcessWrapText(cmd.ID, true);
      string zip = Path.Combine(work, "a.zip");
      DataExporter.Export(zip);
      JsonNode data = JsonNode.Parse(Entry(zip, "data.json"));
      Assert.Equal(1L, (long?)data["shortcuts"].AsArray().Single(s => (long)s["id"] == cmd.ID)["processWrapText"]);
      Shortcuts.UpdateProcessWrapText(cmd.ID, false);
      DataImporter.Import(zip, mode);
      Assert.Equal(1, Shortcuts.GetAll().Where(s => s.IsProcessCommand == 1).OrderBy(s => s.ID).Last().ProcessWrapText);
    }

    [Fact]
    public void An_older_export_without_it_imports_off() {
      ShortcutViewModel cmd = Command();
      Shortcuts.UpdateProcessWrapText(cmd.ID, true);
      string zip = Path.Combine(work, "a.zip");
      DataExporter.Export(zip);
      string old = Path.Combine(work, "old.zip");
      using (ZipArchive src = ZipFile.OpenRead(zip))
      using (ZipArchive dst = ZipFile.Open(old, ZipArchiveMode.Create)) {
        foreach (ZipArchiveEntry e in src.Entries) {
          byte[] bytes;
          using (Stream s = e.Open()) using (MemoryStream ms = new MemoryStream()) { s.CopyTo(ms); bytes = ms.ToArray(); }
          if (e.FullName == "data.json" || e.FullName == "manifest.json") {
            JsonNode n = JsonNode.Parse(Encoding.UTF8.GetString(bytes));
            if (e.FullName == "data.json") {
              foreach (JsonNode s in n["shortcuts"].AsArray()) { s.AsObject().Remove("processWrapText"); }
            } else {
              n["schemaVersion"] = 30;
            }
            bytes = new UTF8Encoding(false).GetBytes(n.ToJsonString());
          }
          using (Stream w = dst.CreateEntry(e.FullName).Open()) { w.Write(bytes, 0, bytes.Length); }
        }
      }
      DataImporter.Import(old, ImportMode.Replace);
      Assert.Equal(0, Assert.Single(Shortcuts.GetAll(), s => s.IsProcessCommand == 1).ProcessWrapText);
    }

    // ---- View models ----

    [Fact]
    public void The_button_saves_at_once_raises_only_on_a_change_and_loads_back() {
      ShortcutViewModel cmd = Command();
      Assert.False(cmd.ProcessWrapText);
      int raised = 0;
      cmd.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(ShortcutViewModel.ProcessWrapText)) { raised++; } };
      cmd.ProcessWrapText = false;
      Assert.Equal(0, raised);
      cmd.ProcessWrapText = true;
      Assert.Equal(1, raised);
      Assert.Equal(1, Row(cmd).ProcessWrapText);
      Assert.True(ViewModelFactory.ShortcutToViewModel(app, null, Row(cmd)).ProcessWrapText);
    }

    [Fact]
    public void A_copied_command_keeps_it() {
      ShortcutViewModel cmd = Command();
      cmd.ProcessWrapText = true;
      ShortcutViewModel copy = ViewModelFactory.CopyShortcut(cmd, null, win);
      Assert.True(copy.ProcessWrapText);
      Assert.Equal(1, Row(copy).ProcessWrapText);
    }

    [Fact]
    public void The_window_model_starts_from_the_command_and_a_toggle_saves_at_once_without_Save() {
      ShortcutViewModel cmd = Command();
      RunCommandViewModel vm = new RunCommandViewModel(cmd, false);
      Assert.False(vm.WrapText);
      int raised = 0;
      vm.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(RunCommandViewModel.WrapText)) { raised++; } };
      vm.ToggleWrapText();
      Assert.True(vm.WrapText);
      Assert.Equal(1, raised);
      Assert.True(cmd.ProcessWrapText);
      Assert.Equal(1, Row(cmd).ProcessWrapText);
      // Not a change to save: closing asks nothing about it.
      Assert.False(vm.HasChanges);
      Assert.True(new RunCommandViewModel(cmd, false).WrapText);
      vm.ToggleWrapText();
      Assert.Equal((false, 0L), (vm.WrapText, Row(cmd).ProcessWrapText));
    }

  }

  /// <summary>The Wrap text button of the real Run command window, shown off screen (never activated).</summary>
  public class RunCommandWrapWindowTests {

    private static void OffScreen(Window window) {
      window.WindowStartupLocation = WindowStartupLocation.Manual;
      window.Left = -10000;
      window.Top = -10000;
      window.ShowActivated = false;
      window.ShowInTaskbar = false;
    }

    private static T Named<T>(Window window, string name) where T : class => Assert.IsAssignableFrom<T>(window.FindName(name));

    private static void AssertWrap(RunCommandWindow window, bool wrap) {
      foreach (string name in new[] { "TextArguments", "TextPreview" }) {
        TextBox box = Named<TextBox>(window, name);
        Assert.Equal(wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, box.TextWrapping);
        Assert.Equal(wrap ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto, box.HorizontalScrollBarVisibility);
      }
      Button button = Named<Button>(window, "ButtonWrap");
      string tip = wrap ? "Stop wrapping text" : "Wrap text";
      Assert.Equal(tip, button.ToolTip);
      Assert.Equal(tip, AutomationProperties.GetName(button));
      if (wrap) {
        Assert.Same(window.FindResource("Theme.TitleButtonPressed"), button.Background);
      } else {
        Assert.Equal(DependencyPropertyHelper.GetValueSource(button, Control.BackgroundProperty).BaseValueSource, BaseValueSource.Style);
      }
    }

    [Fact]
    public void The_button_sits_left_of_Examples_with_the_wrap_glyph_and_starts_off() {
      RunCommandWindowTests.WithCommand("cmd.exe", "/K ping localhost", f => {
        RunCommandViewModel vm = new RunCommandViewModel(f.Command, false);
        RunCommandWindow window = new RunCommandWindow(vm);
        OffScreen(window);
        window.Show();
        try {
          WpfAppHost.Pump();
          Button wrap = Named<Button>(window, "ButtonWrap");
          Button examples = Named<Button>(window, "ButtonExamples");
          Assert.Same(examples.Parent, wrap.Parent);
          Assert.Equal(Grid.GetColumn(examples) - 1, Grid.GetColumn(wrap));
          Assert.Same(window.FindResource("StyleTitleBarButton"), wrap.Style);
          Assert.Equal(vm.Icons.WrapText, wrap.Content);
          AssertWrap(window, false);
        } finally {
          window.Close();
          WpfAppHost.Pump();
        }
      });
    }

    [Fact]
    public void A_click_wraps_both_boxes_saves_at_once_and_a_cancelled_window_keeps_it() {
      RunCommandWindowTests.WithCommand("cmd.exe", "/K ping localhost", f => {
        RunCommandWindow window = new RunCommandWindow(new RunCommandViewModel(f.Command, false));
        OffScreen(window);
        window.Show();
        try {
          WpfAppHost.Pump();
          Button wrap = Named<Button>(window, "ButtonWrap");
          wrap.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, wrap));
          WpfAppHost.Pump();
          AssertWrap(window, true);
          Assert.Equal(1, DataStore.Shortcuts.Get(f.Command.ID).ProcessWrapText);
          Button cancel = Named<Button>(window, "ButtonCancel");
          cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, cancel));
          WpfAppHost.Pump();
        } finally {
          window.Close();
          WpfAppHost.Pump();
        }
        Assert.Equal(1, DataStore.Shortcuts.Get(f.Command.ID).ProcessWrapText);
        // Opened again, it wraps; a second click turns it off.
        RunCommandWindow again = new RunCommandWindow(new RunCommandViewModel(f.Command, false));
        OffScreen(again);
        again.Show();
        try {
          WpfAppHost.Pump();
          AssertWrap(again, true);
          Button wrap = Named<Button>(again, "ButtonWrap");
          wrap.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, wrap));
          WpfAppHost.Pump();
          AssertWrap(again, false);
          Assert.Equal(0, DataStore.Shortcuts.Get(f.Command.ID).ProcessWrapText);
        } finally {
          again.Close();
          WpfAppHost.Pump();
        }
      });
    }
  }
}
