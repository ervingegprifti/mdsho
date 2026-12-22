using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Hotkey buttons (2.3.0, database version 34): a name, keys, an app (required), an optional window title and what to
  /// do when the app isn't open. Double click sends the keys to the app. The real send never runs here: it goes through
  /// <see cref="ShortcutViewModel.SendHotkey"/>, which the tests replace.
  /// </summary>
  public class HotkeyButtonTests : IDisposable {
    private TempDb db = new TempDb();
    private readonly AppViewModel app = new AppViewModel();
    private readonly PanelViewModel win;
    private readonly Func<HotkeyButton, Task<HotkeyResult>> oldSend = ShortcutViewModel.SendHotkey;
    private readonly Action<ShortcutViewModel, bool> oldEditor = ShortcutViewModel.OpenHotkeyEditor;
    private readonly Action<string, string, string> oldInfo = Dialogs.ShowInfo;
    private readonly Action<string, string, string> oldError = Dialogs.ShowError;
    private readonly Action oldOpened = ShortcutViewModel.Opened;
    private readonly List<HotkeyButton> sent = new List<HotkeyButton>();
    private readonly List<(ShortcutViewModel button, bool isNew)> edited = new List<(ShortcutViewModel, bool)>();
    private readonly List<(string caption, string heading, string text)> infos = new List<(string, string, string)>();
    private readonly List<(string caption, string error, string detail)> errors = new List<(string, string, string)>();
    private readonly List<string> order = new List<string>();
    private HotkeyResult result = new HotkeyResult(HotkeyOutcome.Sent, "");
    private readonly string work = Path.Combine(Path.GetTempPath(), "MDSHO.Tests", "hotkey-" + Guid.NewGuid().ToString("N"));

    public HotkeyButtonTests() {
      Directory.CreateDirectory(work);
      ShortcutViewModel.SendHotkey = b => { order.Add("send"); sent.Add(b); return Task.FromResult(result); };
      ShortcutViewModel.OpenHotkeyEditor = (s, isNew) => edited.Add((s, isNew));
      ShortcutViewModel.Opened = () => order.Add("sent back");
      Dialogs.ShowInfo = (caption, heading, text) => infos.Add((caption, heading, text));
      Dialogs.ShowError = (caption, error, detail) => errors.Add((caption, error, detail));
      win = app.AddPanel("TEST", 0, 0);
    }

    public void Dispose() {
      ShortcutViewModel.SendHotkey = oldSend;
      ShortcutViewModel.OpenHotkeyEditor = oldEditor;
      ShortcutViewModel.Opened = oldOpened;
      Dialogs.ShowInfo = oldInfo;
      Dialogs.ShowError = oldError;
      db.Dispose();
      try { Directory.Delete(work, true); } catch (IOException) { }
    }

    private static readonly HotkeyButton PhoneOff = new HotkeyButton("Alt+O", "scrcpy.exe", "SM-G991B", HotkeyWhenClosed.StartIt, @"C:\Tools\scrcpy\scrcpy.exe");

    private ShortcutViewModel NewHotkey(string name = "Phone screen off", HotkeyButton hotkey = null) {
      win.NewHotkeyShortcutCommand.Execute(null);
      ShortcutViewModel button = win.RootShortcuts.Last();
      button.Name = name;
      button.SaveHotkey(hotkey ?? PhoneOff);
      edited.Clear();
      return button;
    }

    private ShortcutViewModel Group(string name) {
      ShortcutViewModel g = ViewModelFactory.NewGroupShortcut(app, null, win);
      win.RootShortcuts.Add(g);
      g.Name = name;
      return g;
    }

    private static Shortcut Stored(long id) => DataStore.Shortcuts.Get(id);

    private long Columns(string column) {
      return db.Scalar("SELECT count(*) FROM pragma_table_info('Shortcuts') WHERE name = '" + column + "' COLLATE NOCASE");
    }

    private static readonly string[] HotkeyColumns = { "IsHotkey", "HotkeyKeys", "HotkeyApp", "HotkeyWindowTitle", "HotkeyWhenClosed", "HotkeyAppPath" };

    // ---- Database version 34 ----

    [Fact]
    public void Version_34_adds_the_hotkey_columns() {
      Assert.True(AppConstants.DatabaseVersion >= 34);
      Assert.Single(SchemaManager.Migrations, m => m.Version == 34);
      Assert.Equal("IsHotkey INTEGER 1 0|HotkeyKeys TEXT 1 ''|HotkeyApp TEXT 1 ''|HotkeyWindowTitle TEXT 1 ''|HotkeyWhenClosed INTEGER 1 0|HotkeyAppPath TEXT 1 ''",
        db.ScalarText("SELECT group_concat(name || ' ' || type || ' ' || \"notnull\" || ' ' || dflt_value, '|') FROM pragma_table_info('Shortcuts') WHERE name LIKE '%Hotkey%'"));
    }

    private void MakeV33(long withButton) {
      db.DropSyncTriggers();
      foreach (string column in HotkeyColumns) {
        db.Exec("ALTER TABLE Shortcuts DROP COLUMN " + column + ";");
      }
      db.Exec("PRAGMA user_version = 33;");
      SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void A_v33_database_gets_the_columns_and_keeps_its_buttons_as_they_were() {
      long id = DataStore.Shortcuts.CreateSnippet(null, win.ID).ID;
      MakeV33(id);
      DataStore.Upgrade();
      Assert.Equal(AppConstants.DatabaseVersion, db.Scalar("PRAGMA user_version"));
      Assert.All(HotkeyColumns, c => Assert.Equal(1, Columns(c)));
      Assert.Single(Directory.GetFiles(db.Folder, "test.sqlite3.bak-v33-*"));
      Shortcut snippet = Stored(id);
      Assert.Equal((1L, 0L, "", "", "", 0L, ""), (snippet.IsSnippet, snippet.IsHotkey, snippet.HotkeyKeys, snippet.HotkeyApp, snippet.HotkeyWindowTitle, snippet.HotkeyWhenClosed, snippet.HotkeyAppPath));
    }

    [Fact]
    public void Running_the_v34_step_again_changes_nothing() {
      Shortcut created = DataStore.Shortcuts.CreateHotkey(null, win.ID);
      DataStore.Shortcuts.UpdateHotkey(created.ID, "Alt+O", "scrcpy.exe", "", 1, @"C:\s\scrcpy.exe");
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 34).Apply(c);
      }
      Assert.All(HotkeyColumns, c => Assert.Equal(1, Columns(c)));
      Assert.Equal("Alt+O", Stored(created.ID).HotkeyKeys);
    }

    [Fact]
    public void A_new_hotkey_row_stores_its_keys_app_title_choice_and_path() {
      Shortcut created = DataStore.Shortcuts.CreateHotkey(null, win.ID);
      Assert.Equal(("New hotkey", 1L, "", "", 0L, ""), (created.Name, created.IsHotkey, created.HotkeyKeys, created.HotkeyApp, created.HotkeyWhenClosed, created.Ext));
      DataStore.Shortcuts.UpdateHotkey(created.ID, "Alt+O", "scrcpy.exe", "SM", 1, @"C:\s\scrcpy.exe");
      Shortcut s = Stored(created.ID);
      Assert.Equal(("Alt+O", "scrcpy.exe", "SM", 1L, @"C:\s\scrcpy.exe"), (s.HotkeyKeys, s.HotkeyApp, s.HotkeyWindowTitle, s.HotkeyWhenClosed, s.HotkeyAppPath));
      DataStore.Shortcuts.UpdateHotkeyAppPath(created.ID, @"D:\scrcpy.exe");
      Assert.Equal(@"D:\scrcpy.exe", Stored(created.ID).HotkeyAppPath);
      DataStore.Shortcuts.UpdateHotkey(created.ID, null, null, null, 0, null);
      s = Stored(created.ID);
      Assert.Equal(("", "", "", 0L, ""), (s.HotkeyKeys, s.HotkeyApp, s.HotkeyWindowTitle, s.HotkeyWhenClosed, s.HotkeyAppPath));
    }

    // ---- Sync ----

    [Fact]
    public void The_hotkey_settings_sync_and_the_apps_path_stays_on_this_pc() {
      foreach (string column in new[] { "IsHotkey", "HotkeyKeys", "HotkeyApp", "HotkeyWindowTitle", "HotkeyWhenClosed" }) {
        Assert.Equal(SyncScope.Synced, SyncFields.Of("Shortcuts", column).Scope);
      }
      SyncField path = SyncFields.Of("Shortcuts", "HotkeyAppPath");
      Assert.Equal(SyncScope.Local, path.Scope);
      Assert.False(string.IsNullOrWhiteSpace(path.Reason));
    }

    private long ChangedAt(long id) => db.Scalar("SELECT ChangedAt FROM Shortcuts WHERE ID = " + id);

    [Fact]
    public void A_new_path_is_no_change_of_the_button_but_new_keys_are() {
      ShortcutViewModel button = NewHotkey();
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5 WHERE ID = " + button.ID);
      DataStore.Shortcuts.UpdateHotkeyAppPath(button.ID, @"E:\other\scrcpy.exe");
      Assert.Equal(5, ChangedAt(button.ID));
      button.SaveHotkey(PhoneOff with { Keys = "Alt+Shift+O" });
      Assert.NotEqual(5, ChangedAt(button.ID));
    }

    [Fact]
    public void A_deleted_hotkey_is_remembered_as_a_hotkey() {
      ShortcutViewModel button = NewHotkey();
      string syncId = Stored(button.ID).SyncId;
      DataStore.Shortcuts.Delete(button.ID);
      Assert.Equal(DeletedItemKinds.Hotkey, db.ScalarText("SELECT Kind FROM DeletedItems WHERE SyncId = '" + syncId + "'"));
      Assert.Equal("Hotkey", DeletedItemKinds.Hotkey);
    }

    // ---- New hotkey ----

    [Fact]
    public void New_hotkey_in_a_panel_adds_it_and_opens_the_edit_window_as_new() {
      win.NewHotkeyShortcutCommand.Execute(null);
      ShortcutViewModel button = Assert.Single(win.RootShortcuts);
      Assert.True(button.IsHotkey);
      Assert.Equal("New hotkey", button.Name);
      Assert.Equal((button, true), Assert.Single(edited));
      Assert.Equal(HotkeyWhenClosed.TellMe, button.Hotkey.WhenClosed);
      Assert.Equal("", button.Hotkey.Keys);
      Shortcut stored = Stored(button.ID);
      Assert.Equal((1L, 0L, 0L, 0L, 0L), (stored.IsHotkey, stored.IsSnippet, stored.IsNote, stored.IsProcessCommand, stored.IsGroup));
      Assert.False(Directory.Exists(Paths.GetShortcutsPath()) && Directory.GetFiles(Paths.GetShortcutsPath()).Length > 0);
    }

    [Fact]
    public void New_hotkey_in_a_group_adds_it_to_the_group_and_only_groups_offer_it() {
      ShortcutViewModel group = Group("G");
      Assert.True(group.NewHotkeyShortcutCommand.CanExecute(null));
      group.NewHotkeyShortcutCommand.Execute(null);
      ShortcutViewModel button = Assert.Single(group.Children);
      Assert.True(button.IsHotkey);
      Assert.True(group.IsGroupExpanded);
      Assert.Equal(group.ID, Stored(button.ID).ParentShortcutID);
      Assert.Equal((button, true), Assert.Single(edited));
      Assert.False(button.NewHotkeyShortcutCommand.CanExecute(null));
    }

    [Fact]
    public void New_hotkey_in_a_clone_goes_to_its_panel() {
      ViewModelFactory.ClonePanel(app, win, DataStore.Clones.Create(win.ID, "D9", 1, 2));
      win.Clones.Single().NewHotkeyShortcutCommand.Execute(null);
      Assert.True(Assert.Single(win.RootShortcuts).IsHotkey);
    }

    // ---- What a hotkey shows ----

    [Fact]
    public void Its_kind_and_icon_are_the_letter_K_in_both_icon_sets() {
      ShortcutViewModel button = NewHotkey();
      Assert.Equal(ShortcutTargetKind.Hotkey, button.TargetKind);
      Assert.Equal("K", new IconGlyphs(true).Hotkey);
      Assert.Equal("K", new IconGlyphs(false).Hotkey);
      Assert.Equal("K", new IconGlyphs(true).ForKind(ShortcutTargetKind.Hotkey));
      Assert.False(string.IsNullOrWhiteSpace(IconGlyphs.HotkeyFont));
    }

    [Fact]
    public void It_shows_the_hotkey_items_and_not_the_ones_of_other_kinds() {
      ShortcutViewModel button = NewHotkey();
      Assert.True(button.ShowHotkey);
      Assert.True(button.ShowComment);
      Assert.False(button.ShowShortcut);
      Assert.False(button.ShowCopyTarget);
      Assert.False(button.ShowSetNameTheSameAsTarget);
      Assert.False(button.ShowSetNameTheSameAsValue);
      Assert.False(button.ShowSnippet);
      Assert.False(button.ShowNote);
      Assert.False(button.ShowCommand);
      Assert.False(button.ShowGroup);
      Assert.False(Group("G").ShowHotkey);
    }

    [Fact]
    public void The_name_never_shows_the_keys() {
      ShortcutViewModel button = NewHotkey();
      Assert.Equal("Phone screen off", button.Name);
      Assert.DoesNotContain("Alt", button.Name);
    }

    [Fact]
    public void The_tooltip_says_which_keys_go_to_which_app() {
      ShortcutViewModel button = NewHotkey();
      Assert.Equal("Sends:", button.ToolTipLabel);
      Assert.Equal("Alt + O to scrcpy", button.ToolTipValue);
      Assert.True(button.HasToolTip);
    }

    [Fact]
    public void Saving_updates_memory_the_database_and_the_tooltip() {
      ShortcutViewModel button = NewHotkey();
      List<string> changed = new List<string>();
      button.PropertyChanged += (s, e) => changed.Add(e.PropertyName);
      HotkeyButton next = new HotkeyButton("Ctrl+F13", "obs64.exe", "", HotkeyWhenClosed.TellMe, @"C:\obs\obs64.exe");
      button.SaveHotkey(next);
      Assert.Equal(next, button.Hotkey);
      Shortcut s = Stored(button.ID);
      Assert.Equal(("Ctrl+F13", "obs64.exe", "", 0L, @"C:\obs\obs64.exe"), (s.HotkeyKeys, s.HotkeyApp, s.HotkeyWindowTitle, s.HotkeyWhenClosed, s.HotkeyAppPath));
      Assert.Contains(nameof(ShortcutViewModel.ToolTipValue), changed);
      Assert.Equal("Ctrl + F13 to obs64", button.ToolTipValue);
    }

    [Fact]
    public void Edit_hotkey_opens_the_edit_window_not_as_new() {
      ShortcutViewModel button = NewHotkey();
      button.EditHotkeyCommand.Execute(null);
      Assert.Equal((button, false), Assert.Single(edited));
    }

    // ---- Double click ----

    [Fact]
    public async Task Double_click_sends_the_buttons_keys_to_its_app_after_raised_panels_go_back_and_says_nothing_when_sent() {
      ShortcutViewModel button = NewHotkey();
      button.DoubleClick(false);
      await Task.Yield();
      Assert.Equal(PhoneOff, Assert.Single(sent));
      Assert.Equal(new[] { "sent back", "send" }, order);
      Assert.Empty(infos);
      Assert.Empty(errors);
      await Task.CompletedTask;
    }

    [Fact]
    public void A_single_click_sends_only_in_single_click_panels() {
      ShortcutViewModel button = NewHotkey();
      button.Click(false);
      Assert.Empty(sent);
      button.Click(true);
      Assert.Single(sent);
    }

    [Fact]
    public void A_button_being_renamed_sends_nothing() {
      ShortcutViewModel button = NewHotkey();
      button.BeginEdit(EditField.Name);
      button.DoubleClick(false);
      Assert.Empty(sent);
    }

    [Fact]
    public void Enter_and_space_do_nothing_on_a_hotkey() {
      ShortcutViewModel button = NewHotkey();
      List<ShortcutViewModel> ran = new List<ShortcutViewModel>();
      win.RunShortcutAction = s => ran.Add(s);
      Assert.True(win.HandleKey(ShortcutKey.Enter, ShortcutModifiers.None, button, false));
      Assert.True(win.HandleKey(ShortcutKey.Space, ShortcutModifiers.None, button, false));
      Assert.Empty(ran);
      Assert.Empty(sent);
    }

    [Theory]
    [InlineData("", "scrcpy.exe")]
    [InlineData("Alt+O", "")]
    [InlineData("nonsense", "scrcpy.exe")]
    public void Without_keys_or_an_app_it_opens_edit_hotkey_instead(string keys, string appName) {
      ShortcutViewModel button = NewHotkey(hotkey: new HotkeyButton(keys, appName, "", HotkeyWhenClosed.TellMe, ""));
      button.DoubleClick(false);
      Assert.Empty(sent);
      Assert.Equal((button, false), Assert.Single(edited));
      Assert.DoesNotContain("sent back", order);
    }

    [Fact]
    public async Task The_path_the_app_runs_from_is_kept_for_this_pc() {
      ShortcutViewModel button = NewHotkey(hotkey: PhoneOff with { AppPath = "" });
      result = new HotkeyResult(HotkeyOutcome.Sent, @"D:\scrcpy\scrcpy.exe");
      await button.SendHotkeyForUserAsync();
      Assert.Equal(@"D:\scrcpy\scrcpy.exe", button.Hotkey.AppPath);
      Assert.Equal(@"D:\scrcpy\scrcpy.exe", Stored(button.ID).HotkeyAppPath);
    }

    [Fact]
    public async Task A_send_that_throws_shows_a_short_error() {
      ShortcutViewModel button = NewHotkey();
      ShortcutViewModel.SendHotkey = b => throw new InvalidOperationException("boom");
      await button.SendHotkeyForUserAsync();
      Assert.Equal(("Phone screen off", HotkeyMessage.CouldNotSendText, HotkeyMessage.TryAgainText), Assert.Single(errors));
    }

    // ---- What it says ----

    public static IEnumerable<object[]> Messages() {
      yield return new object[] { HotkeyOutcome.NotOpen, "scrcpy is not open", "Open scrcpy, then double-click \"Phone screen off\" again." };
      yield return new object[] { HotkeyOutcome.NotInFront, "Couldn't bring scrcpy to the front",
        "Windows kept another window in front, so the keys were not sent. Double-click the button again." };
      yield return new object[] { HotkeyOutcome.Elevated, "Can't send keys to this app",
        "scrcpy runs as administrator, and Windows doesn't let MDSHO send keys to it. Press Alt + O in scrcpy yourself." };
      yield return new object[] { HotkeyOutcome.NoWindowAfterStart, "scrcpy didn't open a window",
        "MDSHO started scrcpy but waited 10 seconds for its window. The keys were not sent." };
      yield return new object[] { HotkeyOutcome.StartFailed, "Couldn't start scrcpy",
        "Windows could not start C:\\Tools\\scrcpy\\scrcpy.exe. Right-click the button, choose Edit hotkey..., and pick the app again." };
      yield return new object[] { HotkeyOutcome.NoWindowWithTitle, "No scrcpy window has that title",
        "No window of scrcpy has \"SM-G991B\" in its title, so the keys were not sent." };
      yield return new object[] { HotkeyOutcome.Refused, "Windows doesn't let apps send Alt + O.", "Press Alt + O yourself." };
      yield return new object[] { HotkeyOutcome.KeysHeld, "Keys are still held down",
        "Let go of all keys, then double-click \"Phone screen off\" again. The keys were not sent." };
      yield return new object[] { HotkeyOutcome.SendFailed, "Couldn't send the keys", "Windows did not take the keys. Try again." };
    }

    [Theory]
    [MemberData(nameof(Messages))]
    public async Task Each_outcome_says_why_with_the_exact_text(HotkeyOutcome outcome, string heading, string text) {
      ShortcutViewModel button = NewHotkey();
      result = new HotkeyResult(outcome, "");
      await button.SendHotkeyForUserAsync();
      Assert.Equal(("MDSHO", heading, text), Assert.Single(infos));
    }

    [Fact]
    public async Task In_a_single_click_panel_the_messages_say_click() {
      ShortcutViewModel button = NewHotkey();
      win.Appearance.SingleClickToOpen = true;
      result = new HotkeyResult(HotkeyOutcome.NotOpen, "");
      await button.SendHotkeyForUserAsync();
      Assert.Equal("Open scrcpy, then click \"Phone screen off\" again.", Assert.Single(infos).text);
    }

    [Fact]
    public async Task Already_sending_says_nothing() {
      ShortcutViewModel button = NewHotkey();
      result = new HotkeyResult(HotkeyOutcome.AlreadySending, "");
      await button.SendHotkeyForUserAsync();
      Assert.Empty(infos);
      Assert.Empty(errors);
    }

    // ---- Copies, reloads, exports and imports carry it ----

    [Fact]
    public void Copy_and_paste_of_a_button_carries_the_kind_and_the_settings() {
      ShortcutViewModel button = NewHotkey();
      ShortcutViewModel group = Group("G");
      ShortcutViewModel copy = ViewModelFactory.CopyShortcut(button, group, null);
      Assert.True(copy.IsHotkey);
      Assert.Equal(PhoneOff, copy.Hotkey);
      Shortcut s = Stored(copy.ID);
      Assert.Equal((1L, "Alt+O", "scrcpy.exe", "SM-G991B", 1L, @"C:\Tools\scrcpy\scrcpy.exe"),
        (s.IsHotkey, s.HotkeyKeys, s.HotkeyApp, s.HotkeyWindowTitle, s.HotkeyWhenClosed, s.HotkeyAppPath));
    }

    [Fact]
    public void The_panel_reloaded_from_the_database_keeps_the_hotkey() {
      ShortcutViewModel button = NewHotkey();
      AppViewModel reloaded = ViewModelFactory.CreateAppViewModel(work);
      ShortcutViewModel again = reloaded.Panels.SelectMany(w => w.RootShortcuts).Single(s => s.ID == button.ID);
      Assert.True(again.IsHotkey);
      Assert.Equal(PhoneOff, again.Hotkey);
    }

    [Fact]
    public void Export_and_replace_import_keep_the_hotkey() {
      ShortcutViewModel button = NewHotkey();
      string zip = Path.Combine(work, "export.zip");
      DataExporter.Export(zip);
      JsonObject row = ReadData(zip)["shortcuts"].AsArray().Single(s => (long)s["id"] == button.ID).AsObject();
      Assert.Equal((1L, "Alt+O", "scrcpy.exe", "SM-G991B", 1L, @"C:\Tools\scrcpy\scrcpy.exe"),
        ((long)row["isHotkey"], (string)row["hotkeyKeys"], (string)row["hotkeyApp"], (string)row["hotkeyWindowTitle"], (long)row["hotkeyWhenClosed"], (string)row["hotkeyAppPath"]));
      DataStore.Shortcuts.Delete(button.ID);
      DataImporter.Import(zip, ImportMode.Replace);
      Shortcut back = Stored(button.ID);
      Assert.Equal((1L, "Alt+O", "scrcpy.exe", "SM-G991B", 1L, @"C:\Tools\scrcpy\scrcpy.exe"),
        (back.IsHotkey, back.HotkeyKeys, back.HotkeyApp, back.HotkeyWindowTitle, back.HotkeyWhenClosed, back.HotkeyAppPath));
    }

    [Fact]
    public void Add_as_new_import_keeps_the_hotkey() {
      NewHotkey();
      string zip = Path.Combine(work, "export.zip");
      DataExporter.Export(zip);
      DataImporter.Import(zip, ImportMode.AddAsNew);
      List<Shortcut> hotkeys = DataStore.Shortcuts.GetAll().Where(s => s.IsHotkey == 1).ToList();
      Assert.Equal(2, hotkeys.Count);
      Assert.All(hotkeys, s => Assert.Equal(("Alt+O", "scrcpy.exe"), (s.HotkeyKeys, s.HotkeyApp)));
    }

    [Fact]
    public void An_export_from_before_hotkeys_still_imports() {
      NewHotkey();
      string zip = Path.Combine(work, "export.zip");
      DataExporter.Export(zip);
      string old = Path.Combine(work, "old.zip");
      File.Copy(zip, old);
      using (ZipArchive archive = ZipFile.Open(old, ZipArchiveMode.Update)) {
        JsonNode data = JsonNode.Parse(ReadEntryText(archive, "data.json"));
        foreach (JsonNode s in data["shortcuts"].AsArray()) {
          foreach (string field in new[] { "isHotkey", "hotkeyKeys", "hotkeyApp", "hotkeyWindowTitle", "hotkeyWhenClosed", "hotkeyAppPath" }) {
            s.AsObject().Remove(field);
          }
        }
        JsonNode manifest = JsonNode.Parse(ReadEntryText(archive, "manifest.json"));
        manifest["schemaVersion"] = 33;
        manifest["appVersion"] = "2.2.32";
        WriteEntry(archive, "data.json", data.ToJsonString());
        WriteEntry(archive, "manifest.json", manifest.ToJsonString());
      }
      DataImporter.Import(old, ImportMode.Replace);
      Shortcut only = Assert.Single(DataStore.Shortcuts.GetAll());
      Assert.Equal((0L, "", "", "", 0L, ""), (only.IsHotkey, only.HotkeyKeys, only.HotkeyApp, only.HotkeyWindowTitle, only.HotkeyWhenClosed, only.HotkeyAppPath));
    }

    [Fact]
    public void The_database_page_lists_version_34_and_the_columns() {
      string page = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "database.md"));
      Assert.Contains("**database version 34**", page);
      Assert.Contains("| 34 | 2.3.0 |", page);
      Assert.All(HotkeyColumns, c => Assert.Contains("`" + c + "`", page));
    }

    [Fact]
    public void The_how_to_page_explains_hotkeys() {
      string page = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "how-to", "hotkeys.md"));
      Assert.Contains("**New hotkey**", page);
      Assert.Contains("**Test**", page);
      Assert.DoesNotContain("3 s", page);
      Assert.DoesNotContain("3 seconds", page);
      Assert.Contains("Ctrl+Alt+Del", page);
      Assert.Contains("administrator", page);
      Assert.Contains("how-to/hotkeys.md", File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "index.md")));
    }

    private static JsonNode ReadData(string zip) {
      using (ZipArchive archive = ZipFile.OpenRead(zip)) {
        return JsonNode.Parse(ReadEntryText(archive, "data.json"));
      }
    }

    private static string ReadEntryText(ZipArchive archive, string name) {
      using (StreamReader reader = new StreamReader(archive.GetEntry(name).Open())) {
        return reader.ReadToEnd();
      }
    }

    private static void WriteEntry(ZipArchive archive, string name, string text) {
      archive.GetEntry(name).Delete();
      using (StreamWriter writer = new StreamWriter(archive.CreateEntry(name).Open())) {
        writer.Write(text);
      }
    }
  }

  /// <summary>The Edit hotkey window's logic: keys box, other keys, app (required), title, if closed, Save and Test.</summary>
  public class HotkeyEditViewModelTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly AppViewModel app = new AppViewModel();
    private readonly PanelViewModel win;
    private readonly ShortcutViewModel button;
    private readonly Func<HotkeyButton, Task<HotkeyResult>> oldSend = ShortcutViewModel.SendHotkey;
    private readonly Action<ShortcutViewModel, bool> oldEditor = ShortcutViewModel.OpenHotkeyEditor;
    private readonly Action<string, string, string> oldInfo = Dialogs.ShowInfo;
    private readonly List<HotkeyButton> sent = new List<HotkeyButton>();
    private readonly List<string> order = new List<string>();
    private readonly List<(string caption, string heading, string text)> infos = new List<(string, string, string)>();
    private HotkeyResult result = new HotkeyResult(HotkeyOutcome.Sent, "");

    private const int VK_O = 0x4F, VK_ESC = 0x1B, VK_BACK = 0x08;

    private static readonly IReadOnlyList<RunningApp> Running = new[] {
      new RunningApp(@"C:\Tools\scrcpy\scrcpy.exe", 2),
      new RunningApp(@"C:\Windows\notepad.exe", 1)
    };

    public HotkeyEditViewModelTests() {
      ShortcutViewModel.SendHotkey = b => { order.Add("send"); sent.Add(b); return Task.FromResult(result); };
      ShortcutViewModel.OpenHotkeyEditor = (s, n) => { };
      Dialogs.ShowInfo = (caption, heading, text) => infos.Add((caption, heading, text));
      win = app.AddPanel("TEST", 0, 0);
      win.NewHotkeyShortcutCommand.Execute(null);
      button = win.RootShortcuts.Single();
    }

    public void Dispose() {
      ShortcutViewModel.SendHotkey = oldSend;
      ShortcutViewModel.OpenHotkeyEditor = oldEditor;
      Dialogs.ShowInfo = oldInfo;
      db.Dispose();
    }

    private HotkeyEditViewModel Edit(bool isNew = true) => new HotkeyEditViewModel(button, isNew, Running);

    [Fact]
    public void A_new_hotkey_has_no_keys_no_app_tell_me_and_can_t_be_saved() {
      HotkeyEditViewModel vm = Edit();
      Assert.Equal("New hotkey", vm.Name);
      Assert.Null(vm.Keys);
      Assert.Equal(HotkeyEditViewModel.NoKeysText, vm.KeysText);
      Assert.Equal("", vm.AppName);
      Assert.True(vm.TellMeWhenClosed);
      Assert.False(vm.StartItWhenClosed);
      Assert.False(vm.CanSave);
      Assert.False(vm.Save());
    }

    [Fact]
    public void The_running_apps_are_offered_by_name() {
      HotkeyEditViewModel vm = Edit();
      Assert.Equal(new[] { "scrcpy", "notepad" }, vm.RunningApps.Select(a => a.Name));
      Assert.Equal("scrcpy.exe", vm.RunningApps[0].ExeName);
    }

    [Fact]
    public void Recording_takes_one_combination_and_ignores_modifiers_alone() {
      HotkeyEditViewModel vm = Edit();
      vm.StartRecording();
      Assert.True(vm.IsRecording);
      Assert.Equal(HotkeyEditViewModel.RecordingText, vm.KeysText);
      Assert.True(vm.KeyPressed(HotkeyModifiers.Alt, 0x12));
      Assert.True(vm.IsRecording);
      Assert.True(vm.KeyPressed(HotkeyModifiers.Alt, VK_O));
      Assert.False(vm.IsRecording);
      Assert.Equal(new KeyCombo(HotkeyModifiers.Alt, VK_O), vm.Keys);
      Assert.Equal("Alt + O", vm.KeysText);
    }

    [Fact]
    public void Esc_cancels_recording_and_keeps_the_keys_and_backspace_clears_them() {
      HotkeyEditViewModel vm = Edit();
      vm.StartRecording();
      vm.KeyPressed(HotkeyModifiers.Alt, VK_O);
      vm.StartRecording();
      vm.KeyPressed(HotkeyModifiers.None, VK_ESC);
      Assert.False(vm.IsRecording);
      Assert.Equal("Alt + O", vm.KeysText);
      vm.StartRecording();
      vm.KeyPressed(HotkeyModifiers.None, VK_BACK);
      Assert.False(vm.IsRecording);
      Assert.Null(vm.Keys);
      Assert.Equal(HotkeyEditViewModel.NoKeysText, vm.KeysText);
    }

    [Fact]
    public void Keys_are_ignored_while_not_recording() {
      HotkeyEditViewModel vm = Edit();
      Assert.False(vm.KeyPressed(HotkeyModifiers.Alt, VK_O));
      Assert.Null(vm.Keys);
    }

    [Fact]
    public void Ctrl_alt_delete_and_win_l_are_refused_in_red_and_can_t_be_saved() {
      HotkeyEditViewModel vm = Edit();
      vm.ChooseApp(Running[0]);
      vm.StartRecording();
      vm.KeyPressed(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x2E);
      Assert.Equal("Windows doesn't let apps send Ctrl + Alt + Delete.", vm.KeysNote);
      Assert.True(vm.KeysNoteIsError);
      Assert.False(vm.CanSave);
      vm.StartRecording();
      vm.KeyPressed(HotkeyModifiers.Win, 0x4C);
      Assert.True(vm.KeysNoteIsError);
      Assert.False(vm.CanSave);
    }

    [Fact]
    public void Alt_tab_gets_a_warning_but_can_be_saved() {
      HotkeyEditViewModel vm = Edit();
      vm.ChooseApp(Running[0]);
      vm.StartRecording();
      vm.KeyPressed(HotkeyModifiers.Alt, 0x09);
      Assert.Equal("Alt + Tab goes to Windows, not to the app: it switches windows.", vm.KeysNote);
      Assert.False(vm.KeysNoteIsError);
      Assert.True(vm.CanSave);
    }

    [Fact]
    public void Without_a_warning_the_note_says_how_the_box_works() {
      HotkeyEditViewModel vm = Edit();
      Assert.Equal(HotkeyEditViewModel.KeysHint, vm.KeysNote);
      Assert.False(vm.KeysNoteIsError);
    }

    [Fact]
    public void Other_keys_lists_the_keys_windows_grabs_first() {
      List<string> labels = HotkeyEditViewModel.OtherKeys.Select(k => k.Label).ToList();
      foreach (string label in new[] { "Print Screen", "Pause", "F13", "F24", "Play/Pause", "Next Track", "Previous Track", "Volume Up", "Volume Down", "Mute", "Esc" }) {
        Assert.Contains(label, labels);
      }
      Assert.All(HotkeyEditViewModel.OtherKeys, k => Assert.Equal(k.Label, KeyCombo.KeyName(k.Key)));
    }

    [Fact]
    public void An_other_key_keeps_the_modifiers_and_win_is_a_toggle() {
      HotkeyEditViewModel vm = Edit();
      vm.UseOtherKey(0x2C);
      Assert.Equal("Print Screen", vm.KeysText);
      vm.ToggleWin();
      Assert.Equal("Win + Print Screen", vm.KeysText);
      Assert.True(vm.HasWin);
      vm.StartRecording();
      vm.KeyPressed(HotkeyModifiers.Alt, VK_O);
      vm.UseOtherKey(0x7C);
      Assert.Equal("Alt + F13", vm.KeysText);
      vm.ToggleWin();
      vm.ToggleWin();
      Assert.Equal("Alt + F13", vm.KeysText);
      Assert.False(vm.HasWin);
    }

    [Fact]
    public void Win_alone_waits_for_a_key() {
      HotkeyEditViewModel vm = Edit();
      vm.ToggleWin();
      Assert.Null(vm.Keys);
      Assert.Equal("Win + …", vm.KeysText);
      vm.UseOtherKey(0x2C);
      Assert.Equal("Win + Print Screen", vm.KeysText);
    }

    [Fact]
    public void The_app_is_required_and_comes_from_the_list_or_browse() {
      HotkeyEditViewModel vm = Edit();
      vm.UseOtherKey(0x7C);
      Assert.False(vm.CanSave);
      vm.ChooseApp(Running[0]);
      Assert.Equal(("scrcpy.exe", @"C:\Tools\scrcpy\scrcpy.exe", "scrcpy"), (vm.AppName, vm.AppPath, vm.AppDisplay));
      Assert.Equal("scrcpy is open now (2 windows).", vm.AppStatus);
      Assert.True(vm.CanSave);
      vm.ChooseAppFile(@"D:\Apps\obs64.exe");
      Assert.Equal(("obs64.exe", @"D:\Apps\obs64.exe", "obs64"), (vm.AppName, vm.AppPath, vm.AppDisplay));
      Assert.Equal("", vm.AppStatus);
      vm.ChooseApp(Running[1]);
      Assert.Equal("notepad is open now (1 window).", vm.AppStatus);
    }

    [Fact]
    public void Can_save_follows_the_keys_and_the_app() {
      HotkeyEditViewModel vm = Edit();
      List<string> changed = new List<string>();
      vm.PropertyChanged += (s, e) => changed.Add(e.PropertyName);
      vm.ChooseApp(Running[0]);
      vm.UseOtherKey(0x7C);
      Assert.Contains(nameof(HotkeyEditViewModel.CanSave), changed);
      Assert.True(vm.CanSave);
    }

    [Fact]
    public void Save_writes_the_name_keys_app_title_choice_and_path() {
      HotkeyEditViewModel vm = Edit();
      vm.Name = "Phone screen off";
      vm.StartRecording();
      vm.KeyPressed(HotkeyModifiers.Alt, VK_O);
      vm.ChooseApp(Running[0]);
      vm.TitleFilter = "SM-G991B";
      vm.StartItWhenClosed = true;
      Assert.False(vm.TellMeWhenClosed);
      Assert.True(vm.HasChanges);
      Assert.True(vm.Save());
      Assert.Equal("Phone screen off", button.Name);
      Assert.Equal(new HotkeyButton("Alt+O", "scrcpy.exe", "SM-G991B", HotkeyWhenClosed.StartIt, @"C:\Tools\scrcpy\scrcpy.exe"), button.Hotkey);
      Shortcut s = DataStore.Shortcuts.Get(button.ID);
      Assert.Equal(("Phone screen off", "Alt+O", "scrcpy.exe", "SM-G991B", 1L), (s.Name, s.HotkeyKeys, s.HotkeyApp, s.HotkeyWindowTitle, s.HotkeyWhenClosed));
    }

    [Fact]
    public void An_opened_hotkey_shows_its_values_and_has_no_changes() {
      button.SaveHotkey(new HotkeyButton("Alt+O", "scrcpy.exe", "SM", HotkeyWhenClosed.StartIt, @"C:\s\scrcpy.exe"));
      HotkeyEditViewModel vm = Edit(isNew: false);
      Assert.Equal(("Alt + O", "scrcpy.exe", "scrcpy", "SM", true), (vm.KeysText, vm.AppName, vm.AppDisplay, vm.TitleFilter, vm.StartItWhenClosed));
      Assert.Equal("scrcpy is open now (2 windows).", vm.AppStatus);
      Assert.False(vm.HasChanges);
      Assert.True(vm.CanSave);
      Assert.Contains("Alt + O", vm.AsText);
      Assert.Contains("scrcpy.exe", vm.AsText);
    }

    [Fact]
    public async Task Test_sends_what_is_on_screen_at_once_without_saving_and_says_how_it_went() {
      HotkeyEditViewModel vm = Edit();
      vm.StartRecording();
      vm.KeyPressed(HotkeyModifiers.Alt, VK_O);
      vm.ChooseApp(Running[0]);
      result = new HotkeyResult(HotkeyOutcome.NotInFront, "");
      await vm.TestAsync();
      // No countdown: the sender brings the app forward itself, after the mouse button and keys are let go.
      Assert.Equal(new[] { "send" }, order);
      Assert.Null(typeof(HotkeyEditViewModel).GetProperty("TestWait"));
      Assert.Null(typeof(HotkeyEditViewModel).GetField("TestDelay"));
      Assert.Equal(new HotkeyButton("Alt+O", "scrcpy.exe", "", HotkeyWhenClosed.TellMe, @"C:\Tools\scrcpy\scrcpy.exe"), Assert.Single(sent));
      Assert.Equal("", button.Hotkey.Keys);
      Assert.Equal("Couldn't bring scrcpy to the front", Assert.Single(infos).heading);
      Assert.False(vm.IsTesting);
    }

    [Fact]
    public async Task Test_does_nothing_while_it_can_t_be_saved() {
      HotkeyEditViewModel vm = Edit();
      await vm.TestAsync();
      Assert.Empty(order);
    }
  }
}
