using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Microsoft.Data.Sqlite;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Database version 35: a run command can hide its console window (Shortcuts.ProcessRunHidden). A program that
  /// Windows can start itself runs with no console (CreateNoWindow) but its own windows still show; as administrator
  /// the shell starts it with a hidden window. Keep window open can't be ticked with it. Synced, copied, exported.
  /// </summary>
  public class RunCommandHideTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly string work = Path.Combine(Path.GetTempPath(), "MDSHO.Tests", Guid.NewGuid().ToString("N"));
    private readonly Action<ShortcutViewModel, bool> oldEditor = ShortcutViewModel.OpenRunCommandEditor;
    private readonly Action<ProcessStartInfo> oldStarter = ShortcutViewModel.ProcessStarter;
    private readonly List<ProcessStartInfo> started = new List<ProcessStartInfo>();
    private readonly AppViewModel app;
    private readonly PanelViewModel win;

    public RunCommandHideTests() {
      Directory.CreateDirectory(work);
      ShortcutViewModel.OpenRunCommandEditor = (s, isNew) => { };
      ShortcutViewModel.ProcessStarter = psi => started.Add(psi);
      app = new AppViewModel();
      win = app.AddPanel("TEST", 0, 0);
    }

    public void Dispose() {
      ShortcutViewModel.OpenRunCommandEditor = oldEditor;
      ShortcutViewModel.ProcessStarter = oldStarter;
      db.Dispose();
      try { Directory.Delete(work, true); } catch (IOException) { }
    }

    private static IShortcutRepository Shortcuts => DataStore.Shortcuts;

    private long Column() {
      return db.Scalar("SELECT count(*) FROM pragma_table_info('Shortcuts') WHERE name = 'ProcessRunHidden'");
    }

    private ShortcutViewModel Command(string fileName = "scrcpy.exe", string arguments = "--stay-awake") {
      ShortcutViewModel s = ViewModelFactory.NewProcessCommandShortcut(app, null, win);
      win.RootShortcuts.Add(s);
      s.ProcessFileName = fileName;
      s.ProcessArguments = arguments;
      return s;
    }

    private static Shortcut Row(ShortcutViewModel s) => Shortcuts.Get(s.ID);

    // ---- Which programs start without the shell ----

    [Theory]
    [InlineData("scrcpy.exe", true)]
    [InlineData("scrcpy", true)]
    [InlineData(@"C:\Tools\scrcpy\scrcpy.exe", true)]
    [InlineData("\"C:\\Program Files\\Tool\\tool.exe\"", true)]
    [InlineData(@"\\server\share\tool.exe", true)]
    [InlineData("cmd.exe", true)]
    [InlineData(@"C:\Scripts\start.bat", true)]
    [InlineData(@"C:\Scripts\start.CMD", true)]
    [InlineData("tool.com", true)]
    [InlineData(@"C:\Notes\todo.txt", false)]
    [InlineData(@"C:\Links\app.lnk", false)]
    [InlineData("compmgmt.msc", false)]
    [InlineData(@"C:\Scripts\run.vbs", false)]
    [InlineData("https://example.com", false)]
    [InlineData("ms-settings:display", false)]
    [InlineData("shell:startup", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void Only_programs_Windows_can_start_itself_run_without_the_shell(string fileName, bool expected) {
      Assert.Equal(expected, RunCommandLine.CanStartWithoutShell(fileName));
    }

    // ---- The start information ----

    [Fact]
    public void Hidden_starts_without_the_shell_and_without_a_console() {
      ProcessStartInfo psi = ShortcutViewModel.CreateRunCommandStartInfo(@"C:\Tools\scrcpy.exe", "--serial {=1}", @"C:\Tools\{=1}", false,
        GroupValue.Parse("Phone {R58M}"), true);
      Assert.False(psi.UseShellExecute);
      Assert.True(psi.CreateNoWindow);
      Assert.Equal(@"C:\Tools\scrcpy.exe", psi.FileName);
      Assert.Equal("--serial R58M", psi.Arguments);
      Assert.Equal(@"C:\Tools\R58M", psi.WorkingDirectory);
      Assert.Equal("", psi.Verb);
      Assert.Equal(ProcessWindowStyle.Normal, psi.WindowStyle);
    }

    [Fact]
    public void Hidden_takes_the_quotes_off_a_quoted_program() {
      ProcessStartInfo psi = ShortcutViewModel.CreateRunCommandStartInfo("\"C:\\Program Files\\Tool\\tool.exe\"", "", "", false, null, true);
      Assert.False(psi.UseShellExecute);
      Assert.Equal(@"C:\Program Files\Tool\tool.exe", psi.FileName);
    }

    [Theory]
    [InlineData("cmd.exe", "/K ping localhost", "/C ping localhost")]
    [InlineData("cmd.exe", "/C ping localhost", "/C ping localhost")]
    [InlineData("powershell.exe", "-NoExit Get-Date", "Get-Date")]
    [InlineData("pwsh.exe", "-NoExit\r\nGet-Date\r\nGet-Location", "Get-Date; Get-Location")]
    public void Hidden_never_keeps_a_window_open(string program, string stored, string expected) {
      // An invisible window that stays open could only be stopped in Task Manager.
      ProcessStartInfo psi = ShortcutViewModel.CreateRunCommandStartInfo(program, stored, "", false, null, true);
      Assert.Equal(expected, psi.Arguments);
      Assert.True(psi.CreateNoWindow);
    }

    [Fact]
    public void Hidden_as_administrator_goes_through_the_shell_with_a_hidden_window() {
      ProcessStartInfo psi = ShortcutViewModel.CreateRunCommandStartInfo("cmd.exe", "/K ipconfig /flushdns", @"C:\Work", true, null, true);
      Assert.True(psi.UseShellExecute);
      Assert.Equal("runas", psi.Verb);
      Assert.Equal(ProcessWindowStyle.Hidden, psi.WindowStyle);
      Assert.False(psi.CreateNoWindow);
      Assert.Equal("/C ipconfig /flushdns", psi.Arguments);
      Assert.Equal(@"C:\Work", psi.WorkingDirectory);
    }

    [Theory]
    [InlineData(@"C:\Notes\todo.txt")]
    [InlineData("https://example.com")]
    [InlineData("compmgmt.msc")]
    public void Hidden_with_something_only_the_shell_opens_opens_it_as_usual(string fileName) {
      // A document, link or console snap-in makes no console; hiding its window would hide the app it opens.
      ProcessStartInfo psi = ShortcutViewModel.CreateRunCommandStartInfo(fileName, "", "", false, null, true);
      Assert.True(psi.UseShellExecute);
      Assert.Equal(ProcessWindowStyle.Normal, psi.WindowStyle);
      Assert.Equal("", psi.Verb);
      Assert.Equal(fileName, psi.FileName);
    }

    [Fact]
    public void Not_hidden_stays_as_before() {
      ProcessStartInfo psi = ShortcutViewModel.CreateRunCommandStartInfo("cmd.exe", "/K ping localhost", "", false, null);
      Assert.True(psi.UseShellExecute);
      Assert.False(psi.CreateNoWindow);
      Assert.Equal(ProcessWindowStyle.Normal, psi.WindowStyle);
      Assert.Equal("/K ping localhost", psi.Arguments);
      psi = ShortcutViewModel.CreateRunCommandStartInfo("cmd.exe", "/K ping localhost", "", false, null, false);
      Assert.True(psi.UseShellExecute);
    }

    [Fact]
    public void Running_a_hidden_command_starts_it_hidden_also_from_Run_as_administrator() {
      ShortcutViewModel cmd = Command();
      cmd.ProcessRunHidden = true;
      cmd.Run();
      ProcessStartInfo psi = Assert.Single(started);
      Assert.Equal((false, true, "--stay-awake"), (psi.UseShellExecute, psi.CreateNoWindow, psi.Arguments));
      cmd.RunShortcut(true);
      Assert.Equal((true, "runas", ProcessWindowStyle.Hidden), (started[1].UseShellExecute, started[1].Verb, started[1].WindowStyle));
    }

    [Fact]
    public void A_program_only_the_shell_finds_is_started_through_the_shell() {
      // Without the shell Windows doesn't look in App Paths (chrome.exe, excel.exe): file not found.
      ShortcutViewModel.ProcessStarter = psi => {
        if (!psi.UseShellExecute) { throw new System.ComponentModel.Win32Exception(2); }
        started.Add(psi);
      };
      ShortcutViewModel cmd = Command("chrome.exe", "");
      cmd.ProcessRunHidden = true;
      cmd.Run();
      ProcessStartInfo psi = Assert.Single(started);
      Assert.Equal((true, false, "chrome.exe"), (psi.UseShellExecute, psi.CreateNoWindow, psi.FileName));
    }

    [Fact]
    public void Another_failure_without_the_shell_is_not_retried() {
      int tries = 0;
      ShortcutViewModel.ProcessStarter = psi => { tries++; throw new System.ComponentModel.Win32Exception(5); };
      ProcessStartInfo info = ShortcutViewModel.CreateRunCommandStartInfo("scrcpy.exe", "", "", false, null, true);
      Assert.Throws<System.ComponentModel.Win32Exception>(() => ShortcutViewModel.StartRunCommand(info));
      Assert.Equal(1, tries);
      // Not found through the shell as well: one try, the error stays.
      tries = 0;
      ShortcutViewModel.ProcessStarter = psi => { tries++; throw new System.ComponentModel.Win32Exception(2); };
      info = ShortcutViewModel.CreateRunCommandStartInfo("nothing-here.exe", "", "", false, null, true);
      Assert.Equal(2, Assert.Throws<System.ComponentModel.Win32Exception>(() => ShortcutViewModel.StartRunCommand(info)).NativeErrorCode);
      Assert.Equal(2, tries);
    }

    [Fact]
    public void The_preview_says_the_console_is_hidden() {
      Assert.Equal("scrcpy.exe" + Environment.NewLine + "Console window hidden",
        RunCommandLine.Describe("scrcpy.exe", "", null, "", false, true));
      Assert.Equal("cmd.exe /C dir" + Environment.NewLine + "As administrator" + Environment.NewLine + "Console window hidden",
        RunCommandLine.Describe("cmd.exe", "/C dir", null, "", true, true));
      Assert.Equal("cmd.exe /C dir", RunCommandLine.Describe("cmd.exe", "/C dir", null, "", false));
    }

    // ---- Schema ----

    [Fact]
    public void Version_35_adds_the_column_off() {
      Assert.Equal(35, AppConstants.DatabaseVersion);
      Assert.Single(SchemaManager.Migrations, m => m.Version == 35);
      Assert.Equal(1, Column());
      Assert.Equal("0", db.ScalarText("SELECT dflt_value FROM pragma_table_info('Shortcuts') WHERE name = 'ProcessRunHidden'"));
      Assert.Equal(1, db.Scalar("SELECT \"notnull\" FROM pragma_table_info('Shortcuts') WHERE name = 'ProcessRunHidden'"));
    }

    [Fact]
    public void A_v34_database_gets_the_column_off_and_keeps_its_rows() {
      long id = Command().ID;
      db.DropSyncTriggers();
      db.Exec("ALTER TABLE Shortcuts DROP COLUMN ProcessRunHidden; PRAGMA user_version = 34;");
      SqliteConnection.ClearAllPools();
      Assert.Equal(0, Column());
      DataStore.Upgrade();
      Assert.Equal(AppConstants.DatabaseVersion, db.Scalar("PRAGMA user_version"));
      Assert.Single(Directory.GetFiles(db.Folder, "test.sqlite3.bak-v34-*"));
      Shortcut row = Shortcuts.Get(id);
      Assert.Equal((0L, "scrcpy.exe", "--stay-awake"), (row.ProcessRunHidden, row.ProcessFileName, row.ProcessArguments));
      // The triggers made again watch the new column.
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5 WHERE ID = " + id);
      Shortcuts.UpdateProcessRunHidden(id, true);
      Assert.NotEqual(5L, Shortcuts.Get(id).ChangedAt);
    }

    [Fact]
    public void Running_the_v35_step_again_changes_nothing() {
      ShortcutViewModel cmd = Command();
      Shortcuts.UpdateProcessRunHidden(cmd.ID, true);
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 35).Apply(c);
      }
      Assert.Equal(1, Row(cmd).ProcessRunHidden);
    }

    // ---- Repository and sync ----

    [Fact]
    public void The_repository_saves_reads_keeps_on_a_whole_row_write_and_copies_it() {
      ShortcutViewModel cmd = Command();
      Assert.Equal(0, Row(cmd).ProcessRunHidden);
      Shortcuts.UpdateProcessRunHidden(cmd.ID, true);
      Assert.Equal(1, Row(cmd).ProcessRunHidden);
      Shortcuts.Update(Row(cmd));
      Assert.Equal(1, Row(cmd).ProcessRunHidden);
      Assert.Equal(1, Shortcuts.Append(Row(cmd)).ProcessRunHidden);
      Shortcuts.UpdateProcessRunHidden(cmd.ID, false);
      Assert.Equal(0, Row(cmd).ProcessRunHidden);
    }

    [Fact]
    public void It_is_synced_and_a_change_is_a_change_of_the_button() {
      Assert.Equal(SyncScope.Synced, SyncFields.Of("Shortcuts", "ProcessRunHidden")?.Scope);
      ShortcutViewModel cmd = Command();
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5, ChangedBy = 'other-pc' WHERE ID = " + cmd.ID);
      Shortcuts.UpdateProcessRunHidden(cmd.ID, true);
      Assert.NotEqual(5L, Row(cmd).ChangedAt);
      Assert.NotEqual("other-pc", Row(cmd).ChangedBy);
    }

    [Fact]
    public void The_sync_folder_format_stays_3() {
      // An older MDSHO drops the unknown column and runs the command with its console, as before.
      Assert.Equal(3, SyncIndex.CurrentFormat);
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
      Shortcuts.UpdateProcessRunHidden(cmd.ID, true);
      string zip = Path.Combine(work, "a.zip");
      DataExporter.Export(zip);
      JsonNode data = JsonNode.Parse(Entry(zip, "data.json"));
      Assert.Equal(1L, (long?)data["shortcuts"].AsArray().Single(s => (long)s["id"] == cmd.ID)["processRunHidden"]);
      Shortcuts.UpdateProcessRunHidden(cmd.ID, false);
      DataImporter.Import(zip, mode);
      Assert.Equal(1, Shortcuts.GetAll().Where(s => s.IsProcessCommand == 1).OrderBy(s => s.ID).Last().ProcessRunHidden);
    }

    [Fact]
    public void An_older_export_without_it_imports_off() {
      ShortcutViewModel cmd = Command();
      Shortcuts.UpdateProcessRunHidden(cmd.ID, true);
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
              foreach (JsonNode s in n["shortcuts"].AsArray()) { s.AsObject().Remove("processRunHidden"); }
            } else {
              n["schemaVersion"] = 34;
            }
            bytes = new UTF8Encoding(false).GetBytes(n.ToJsonString());
          }
          using (Stream w = dst.CreateEntry(e.FullName).Open()) { w.Write(bytes, 0, bytes.Length); }
        }
      }
      DataImporter.Import(old, ImportMode.Replace);
      Assert.Equal(0, Assert.Single(Shortcuts.GetAll(), s => s.IsProcessCommand == 1).ProcessRunHidden);
    }

    // ---- Button view model ----

    [Fact]
    public void The_button_saves_at_once_raises_only_on_a_change_and_loads_back() {
      ShortcutViewModel cmd = Command();
      Assert.False(cmd.ProcessRunHidden);
      int raised = 0;
      cmd.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(ShortcutViewModel.ProcessRunHidden)) { raised++; } };
      cmd.ProcessRunHidden = false;
      Assert.Equal(0, raised);
      cmd.ProcessRunHidden = true;
      Assert.Equal(1, raised);
      Assert.Equal(1, Row(cmd).ProcessRunHidden);
      Assert.True(ViewModelFactory.ShortcutToViewModel(app, null, Row(cmd)).ProcessRunHidden);
    }

    [Fact]
    public void A_copied_command_keeps_it() {
      ShortcutViewModel cmd = Command();
      cmd.ProcessRunHidden = true;
      ShortcutViewModel copy = ViewModelFactory.CopyShortcut(cmd, null, win);
      Assert.True(copy.ProcessRunHidden);
      Assert.Equal(1, Row(copy).ProcessRunHidden);
    }

    // ---- Docs ----

    [Fact]
    public void The_database_page_lists_version_35_and_the_column() {
      string page = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "database.md"));
      Assert.Contains("**database version 35**", page);
      Assert.Contains("| 35 | 2.5.0 |", page);
      Assert.Contains("| `ProcessRunHidden` | INTEGER | NOT NULL | `0` |", page);
    }

    [Fact]
    public void The_how_to_page_explains_the_option_and_warns_about_Task_Manager() {
      string page = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "how-to", "group-values.md"));
      Assert.Contains("### Hide the console window", page);
      Assert.Contains("It can only be stopped in Task Manager", System.Text.RegularExpressions.Regex.Replace(page, @"\s+", " "));
      Assert.Contains("**Run as administrator**", page);
    }

    // ---- Run command window model ----

    [Fact]
    public void A_new_command_starts_not_hidden_with_keep_open_ticked() {
      ShortcutViewModel cmd = Command("", "");
      RunCommandViewModel vm = new RunCommandViewModel(cmd, true);
      Assert.False(vm.HideConsole);
      Assert.True(vm.KeepWindowOpen);
      Assert.True(vm.IsKeepOpenEnabled);
    }

    [Fact]
    public void Ticking_hide_unticks_and_greys_keep_open_and_unticking_gives_it_back_unticked() {
      ShortcutViewModel cmd = Command("cmd.exe", "/K ping localhost");
      RunCommandViewModel vm = new RunCommandViewModel(cmd, false);
      Assert.True(vm.KeepWindowOpen);
      List<string> raised = new List<string>();
      vm.PropertyChanged += (s, e) => raised.Add(e.PropertyName);
      vm.HideConsole = true;
      Assert.False(vm.KeepWindowOpen);
      Assert.False(vm.IsKeepOpenEnabled);
      Assert.Contains(nameof(vm.IsKeepOpenEnabled), raised);
      Assert.Contains(nameof(vm.KeepWindowOpen), raised);
      Assert.Equal("/C ping localhost", vm.StoredArguments);
      Assert.Equal("cmd.exe /C ping localhost" + Environment.NewLine + "Console window hidden", vm.Preview);
      Assert.True(vm.HasChanges);
      vm.HideConsole = false;
      Assert.True(vm.IsKeepOpenEnabled);
      Assert.False(vm.KeepWindowOpen);
    }

    [Fact]
    public void Keep_open_stays_greyed_for_programs_without_the_switch_after_hide_is_unticked() {
      RunCommandViewModel vm = new RunCommandViewModel(Command(), false);
      vm.HideConsole = true;
      vm.HideConsole = false;
      Assert.False(vm.IsKeepOpenEnabled);
      vm.Program = "cmd.exe";
      Assert.True(vm.IsKeepOpenEnabled);
      vm.HideConsole = true;
      vm.Program = "powershell.exe";
      Assert.False(vm.IsKeepOpenEnabled);
    }

    [Fact]
    public void Save_writes_hide_and_the_arguments_without_keep_open() {
      ShortcutViewModel cmd = Command("cmd.exe", "/K ping localhost");
      RunCommandViewModel vm = new RunCommandViewModel(cmd, false);
      vm.HideConsole = true;
      Assert.True(vm.Save());
      Assert.True(cmd.ProcessRunHidden);
      Assert.Equal((1L, "/C ping localhost"), (Row(cmd).ProcessRunHidden, Row(cmd).ProcessArguments));
      RunCommandViewModel again = new RunCommandViewModel(cmd, false);
      Assert.True(again.HideConsole);
      Assert.False(again.HasChanges);
      again.HideConsole = false;
      Assert.True(again.Save());
      Assert.Equal(0L, Row(cmd).ProcessRunHidden);
    }

    [Fact]
    public void A_stored_command_with_both_opens_hidden_and_a_save_drops_keep_open() {
      // Not made by the window; a hand-edited or synced row. Hidden wins.
      ShortcutViewModel cmd = Command("cmd.exe", "/K ping localhost");
      cmd.ProcessRunHidden = true;
      RunCommandViewModel vm = new RunCommandViewModel(cmd, false);
      Assert.True(vm.HideConsole);
      Assert.False(vm.KeepWindowOpen);
      Assert.False(vm.IsKeepOpenEnabled);
      Assert.True(vm.Save());
      Assert.Equal("/C ping localhost", Row(cmd).ProcessArguments);
    }

    [Fact]
    public void Test_run_starts_what_is_on_screen_hidden() {
      ShortcutViewModel cmd = Command();
      RunCommandViewModel vm = new RunCommandViewModel(cmd, false);
      vm.HideConsole = true;
      vm.TestRun();
      ProcessStartInfo psi = Assert.Single(started);
      Assert.Equal((false, true), (psi.UseShellExecute, psi.CreateNoWindow));
      Assert.False(cmd.ProcessRunHidden);
    }

    [Fact]
    public void An_example_sets_hide_and_the_scrcpy_example_hides_the_console() {
      RunCommandExample scrcpy = Assert.Single(RunCommandExamples.All, e => e.Name == "Show an Android phone (scrcpy)");
      Assert.Equal(("Other", "scrcpy.exe", "", false, false, true),
        (scrcpy.Category, scrcpy.ProgramFileName, scrcpy.Arguments, scrcpy.KeepWindowOpen, scrcpy.RunAsAdministrator, scrcpy.HideConsole));
      Assert.Equal("Runs: scrcpy.exe (console hidden)", scrcpy.RunsText);
      Assert.Equal(1, RunCommandExamples.All.Count(e => e.HideConsole));
      RunCommandViewModel vm = new RunCommandViewModel(Command("cmd.exe", ""), false);
      Assert.True(vm.UseExample(scrcpy));
      Assert.True(vm.HideConsole);
      Assert.Equal("scrcpy.exe", vm.Program);
      Assert.True(vm.UseExample(RunCommandExamples.All.Single(e => e.Name == "Ping a computer")));
      Assert.Equal((false, true), (vm.HideConsole, vm.KeepWindowOpen));
    }
  }

  /// <summary>The Hide the console window checkbox of the real Run command window, shown off screen.</summary>
  public class RunCommandHideWindowTests {

    private static void OffScreen(Window window) {
      window.WindowStartupLocation = WindowStartupLocation.Manual;
      window.Left = -10000;
      window.Top = -10000;
      window.ShowActivated = false;
      window.ShowInTaskbar = false;
    }

    private static T Named<T>(Window window, string name) where T : class => Assert.IsAssignableFrom<T>(window.FindName(name));

    [Fact]
    public void The_checkbox_sits_under_keep_open_and_greys_it_while_ticked() {
      RunCommandWindowTests.WithCommand("cmd.exe", "/K ping localhost", f => {
        RunCommandWindow window = new RunCommandWindow(new RunCommandViewModel(f.Command, false));
        OffScreen(window);
        window.Show();
        try {
          WpfAppHost.Pump();
          CheckBox keepOpen = Named<CheckBox>(window, "CheckKeepOpen");
          CheckBox hide = Named<CheckBox>(window, "CheckHideConsole");
          CheckBox admin = Named<CheckBox>(window, "CheckRunAsAdmin");
          Assert.Equal("Hide the console window", hide.Content);
          Assert.Equal(Grid.GetRow(keepOpen) + 1, Grid.GetRow(hide));
          Assert.Equal(Grid.GetRow(hide) + 1, Grid.GetRow(admin));
          Assert.Contains("Task Manager", Assert.IsType<string>(hide.ToolTip));
          Assert.Equal("Hide the console window", AutomationProperties.GetName(hide));
          Assert.False(hide.IsChecked);
          Assert.True(keepOpen.IsChecked);
          Assert.True(keepOpen.IsEnabled);
          hide.IsChecked = true;
          WpfAppHost.Pump();
          Assert.False(keepOpen.IsChecked);
          Assert.False(keepOpen.IsEnabled);
          Assert.EndsWith("Console window hidden", Named<TextBox>(window, "TextPreview").Text);
          Button save = Named<Button>(window, "ButtonSave");
          save.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, save));
          WpfAppHost.Pump();
          Assert.True(window.Saved);
          Assert.Equal((1L, "/C ping localhost"), (DataStore.Shortcuts.Get(f.Command.ID).ProcessRunHidden, DataStore.Shortcuts.Get(f.Command.ID).ProcessArguments));
        } finally {
          if (window.IsLoaded) { window.Close(); }
          WpfAppHost.Pump();
        }
      });
    }

    [Fact]
    public void Nothing_moves_when_an_option_or_the_folder_changes() {
      RunCommandWindowTests.WithCommand("cmd.exe", "/K ping localhost", f => {
        RunCommandViewModel vm = new RunCommandViewModel(f.Command, false);
        RunCommandWindow window = new RunCommandWindow(vm);
        OffScreen(window);
        window.Show();
        try {
          WpfAppHost.Pump();
          CheckBox hide = Named<CheckBox>(window, "CheckHideConsole");
          CheckBox admin = Named<CheckBox>(window, "CheckRunAsAdmin");
          TextBox preview = Named<TextBox>(window, "TextPreview");
          (Point, Point, double) Layout() {
            WpfAppHost.Pump();
            window.UpdateLayout();
            return (hide.TranslatePoint(new Point(0, 0), window), admin.TranslatePoint(new Point(0, 0), window), preview.ActualHeight);
          }
          (Point, Point, double) before = Layout();
          hide.IsChecked = true;
          Assert.Equal(before, Layout());
          admin.IsChecked = true;
          Assert.Equal(before, Layout());
          vm.WorkingFolder = @"C:\Windows";
          Assert.Equal(before, Layout());
          vm.WorkingFolder = "";
          Assert.Equal(before, Layout());
          hide.IsChecked = false;
          admin.IsChecked = false;
          Assert.Equal(before, Layout());
        } finally {
          if (window.IsLoaded) { window.Close(); }
          WpfAppHost.Pump();
        }
      });
    }
  }
}
