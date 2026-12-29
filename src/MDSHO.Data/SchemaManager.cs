using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace MDSHO.Data {

  /// <summary>
  /// Creates the database schema and upgrades it with versioned migrations (<c>PRAGMA user_version</c>).
  /// </summary>
  internal static class SchemaManager {
    private static readonly object createLock = new object();

    /// <summary>
    /// Test hook. Called inside the create-database transaction, just before it commits. Null (default) = normal behaviour.
    /// </summary>
    internal static Action CreateDatabaseTestHook = null;

    /// <summary>
    /// The sql that creates the latest database schema (tables and indexes).
    /// </summary>
    private const string CreateDatabaseSql = @"
        CREATE TABLE MDSHOWindows (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          Title TEXT NOT NULL,
          ScreenDeviceName TEXT NOT NULL,
          Left INTEGER NOT NULL,
          Top INTEGER NOT NULL,
          Width INTEGER NOT NULL,
          Height INTEGER NOT NULL,
          BorderColor TEXT NOT NULL,
          BackgroundColor TEXT NOT NULL,
          TextColor TEXT NOT NULL,
          TitleBackgroundColor TEXT NOT NULL,
          TitleTextColor TEXT NOT NULL,
          Notes TEXT NOT NULL,
          IsTopmost INTEGER NOT NULL DEFAULT 0,
          NameBlur INTEGER NOT NULL DEFAULT 0,
          SyncId TEXT NOT NULL DEFAULT '',
          SortKey TEXT NOT NULL DEFAULT '',
          ChangedAt INTEGER NOT NULL DEFAULT 0,
          ChangedBy TEXT NOT NULL DEFAULT '');

        CREATE TABLE MDSHOWindowClones (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          ParentMDSHOWindowID INTEGER NOT NULL,
          ScreenDeviceName TEXT NOT NULL,
          Left INTEGER NOT NULL,
          Top INTEGER NOT NULL,
          Width INTEGER NOT NULL,
          Height INTEGER NOT NULL,
          IsTopmost INTEGER NOT NULL DEFAULT 0,
          FOREIGN KEY(ParentMDSHOWindowID) REFERENCES MDSHOWindows(ID) ON DELETE CASCADE);

        CREATE TABLE Shortcuts (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          ParentShortcutID INTEGER NULL,
          ParentMDSHOWindowID INTEGER NULL,
          Name TEXT NOT NULL,
          Target TEXT NOT NULL,
          Ext TEXT NOT NULL,
          Guid TEXT NOT NULL,
          IsGroup INTEGER NOT NULL,
          IsGroupExpanded INTEGER NOT NULL,
          Comment TEXT NOT NULL,
          IsMarked INTEGER NOT NULL,
          MarkColor TEXT NOT NULL,
          IsProcessCommand INTEGER NOT NULL,
          ProcessFileName TEXT NOT NULL,
          ProcessArguments TEXT NOT NULL,
          ProcessRunAsAdmin INTEGER NOT NULL DEFAULT 0,
          ProcessWorkingFolder TEXT NOT NULL DEFAULT '',
          ProcessWrapText INTEGER NOT NULL DEFAULT 0,
          ProcessRunHidden INTEGER NOT NULL DEFAULT 0,
          IsNote INTEGER NOT NULL DEFAULT 0,
          NoteText TEXT NOT NULL DEFAULT '',
          NoteBorderColor TEXT NOT NULL DEFAULT '',
          NoteTitleBackgroundColor TEXT NOT NULL DEFAULT '',
          NoteTitleTextColor TEXT NOT NULL DEFAULT '',
          NoteBackgroundColor TEXT NOT NULL DEFAULT '',
          NoteTextColor TEXT NOT NULL DEFAULT '',
          IsSnippet INTEGER NOT NULL DEFAULT 0,
          SnippetText TEXT NOT NULL DEFAULT '',
          TextFont TEXT NOT NULL DEFAULT 'Courier New',
          CommentFont TEXT NOT NULL DEFAULT 'Courier New',
          CommentFontSize INTEGER NOT NULL DEFAULT 0,
          TextFontSize INTEGER NOT NULL DEFAULT 0,
          NoteHighlights TEXT NOT NULL DEFAULT '',
          NoteRedactions TEXT NOT NULL DEFAULT '',
          NoteSameLengthBars INTEGER NOT NULL DEFAULT 1,
          TextCurrentLine INTEGER NOT NULL DEFAULT 1,
          TextWholeWords INTEGER NOT NULL DEFAULT 0,
          TextMatchCase INTEGER NOT NULL DEFAULT 0,
          TextWrapText INTEGER NOT NULL DEFAULT 0,
          CommentCurrentLine INTEGER NOT NULL DEFAULT 1,
          CommentWholeWords INTEGER NOT NULL DEFAULT 0,
          CommentMatchCase INTEGER NOT NULL DEFAULT 0,
          CommentWrapText INTEGER NOT NULL DEFAULT 0,
          NoteShowMarks INTEGER NOT NULL DEFAULT 0,
          NameBlur INTEGER NOT NULL DEFAULT 0,
          TargetState INTEGER NOT NULL DEFAULT 0,
          IsHotkey INTEGER NOT NULL DEFAULT 0,
          HotkeyKeys TEXT NOT NULL DEFAULT '',
          HotkeyApp TEXT NOT NULL DEFAULT '',
          HotkeyWindowTitle TEXT NOT NULL DEFAULT '',
          HotkeyWhenClosed INTEGER NOT NULL DEFAULT 0,
          HotkeyAppPath TEXT NOT NULL DEFAULT '',
          SyncId TEXT NOT NULL DEFAULT '',
          SortKey TEXT NOT NULL DEFAULT '',
          ChangedAt INTEGER NOT NULL DEFAULT 0,
          ChangedBy TEXT NOT NULL DEFAULT '',
          FOREIGN KEY(ParentShortcutID) REFERENCES Shortcuts(ID) ON DELETE CASCADE,
          FOREIGN KEY(ParentMDSHOWindowID) REFERENCES MDSHOWindows(ID) ON DELETE CASCADE);

        CREATE INDEX IF NOT EXISTS IX_Shortcuts_ParentShortcutID ON Shortcuts(ParentShortcutID);
        CREATE INDEX IF NOT EXISTS IX_Shortcuts_ParentMDSHOWindowID ON Shortcuts(ParentMDSHOWindowID);
        CREATE INDEX IF NOT EXISTS IX_MDSHOWindowClones_ParentMDSHOWindowID ON MDSHOWindowClones(ParentMDSHOWindowID);

        CREATE TABLE IF NOT EXISTS NoteWindows (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          ShortcutID INTEGER NOT NULL UNIQUE,
          Left INTEGER NOT NULL,
          Top INTEGER NOT NULL,
          Width INTEGER NOT NULL,
          Height INTEGER NOT NULL,
          State INTEGER NOT NULL DEFAULT 0,
          IsOpen INTEGER NOT NULL DEFAULT 0,
          IsTopmost INTEGER NOT NULL DEFAULT 0,
          IsWrapText INTEGER NOT NULL DEFAULT 0,
          FontSize INTEGER NOT NULL DEFAULT 0,
          FOREIGN KEY(ShortcutID) REFERENCES Shortcuts(ID) ON DELETE CASCADE);
        CREATE TABLE IF NOT EXISTS History (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          ShortcutID INTEGER NOT NULL,
          Field TEXT NOT NULL,
          Text TEXT NOT NULL,
          KeptAt TEXT NOT NULL,
          FromPc TEXT NOT NULL DEFAULT '',
          FOREIGN KEY(ShortcutID) REFERENCES Shortcuts(ID) ON DELETE CASCADE);
        CREATE INDEX IF NOT EXISTS IX_History_ShortcutID_Field_KeptAt ON History(ShortcutID, Field, KeptAt);
        CREATE TABLE IF NOT EXISTS DefaultColors (
          Kind TEXT NOT NULL PRIMARY KEY,
          BorderColor TEXT NOT NULL,
          TitleBackgroundColor TEXT NOT NULL,
          TitleTextColor TEXT NOT NULL,
          BackgroundColor TEXT NOT NULL,
          TextColor TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS AppSettings (
          Key TEXT NOT NULL PRIMARY KEY,
          Value TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS ScreenSetups (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          Key TEXT NOT NULL UNIQUE,
          Name TEXT NOT NULL,
          LastUsed TEXT NOT NULL DEFAULT '');
        CREATE TABLE IF NOT EXISTS ScreenSetupPlaces (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          SetupID INTEGER NOT NULL,
          Kind INTEGER NOT NULL,
          ItemID INTEGER NOT NULL,
          ScreenDeviceName TEXT NOT NULL,
          Left INTEGER NOT NULL,
          Top INTEGER NOT NULL,
          Width INTEGER NOT NULL,
          Height INTEGER NOT NULL,
          Dock INTEGER NOT NULL DEFAULT 0,
          UNIQUE(SetupID, Kind, ItemID),
          FOREIGN KEY(SetupID) REFERENCES ScreenSetups(ID) ON DELETE CASCADE);
        CREATE TABLE IF NOT EXISTS DeletedItems (
          SyncId TEXT NOT NULL PRIMARY KEY,
          Kind TEXT NOT NULL,
          DeletedAt INTEGER NOT NULL,
          DeletedBy TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS NoteImages (
          Hash TEXT NOT NULL PRIMARY KEY,
          Png BLOB NOT NULL,
          Width INTEGER NOT NULL,
          Height INTEGER NOT NULL,
          AddedAt INTEGER NOT NULL DEFAULT 0);
        CREATE UNIQUE INDEX IF NOT EXISTS UX_MDSHOWindows_SyncId ON MDSHOWindows(SyncId) WHERE SyncId <> '';
        CREATE UNIQUE INDEX IF NOT EXISTS UX_Shortcuts_SyncId ON Shortcuts(SyncId) WHERE SyncId <> '';
      ";

    /// <summary>
    /// Create the database with tables, relations and indexes at the latest version.<br />
    /// Everything runs in one transaction. If anything fails nothing is left behind: the half-created file is deleted.
    /// A missing or empty (0 bytes) database file counts as "no database".
    /// </summary>
    internal static void CreateDatabase() {
      string databaseFilePath = MDSHO.Common.Paths.GetAppDataLocalDatabaseFilePath();
      if (File.Exists(databaseFilePath) && new FileInfo(databaseFilePath).Length > 0) {
        // The database is already created. Stop here.
        return;
      }
      lock (createLock) {
        if (File.Exists(databaseFilePath) && new FileInfo(databaseFilePath).Length > 0) {
          return;
        }
        try {
          using (SqliteConnection conn = new SqliteConnection(ConnectionFactory.GetConnectionString())) {
            conn.Open();
            using (SqliteTransaction tx = conn.BeginTransaction()) {
              using (SqliteCommand cmd = new SqliteCommand(CreateDatabaseSql, conn, tx)) {
                cmd.ExecuteNonQuery();
              }
              EnsureDeviceId(conn);
              SyncTriggers.Ensure(conn);
              CreateDatabaseTestHook?.Invoke();
              using (SqliteCommand cmd = new SqliteCommand($"PRAGMA user_version = {MDSHO.Common.AppConstants.DatabaseVersion};", conn, tx)) {
                cmd.ExecuteNonQuery();
              }
              tx.Commit();
            }
          }
        } catch {
          SqliteConnection.ClearAllPools();
          try { File.Delete(databaseFilePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
          throw;
        }
      }
    }

    
    private static void Execute(SqliteConnection conn, string sql) {
      using (SqliteCommand cmd = conn.CreateCommand()) {
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
      }
    }

    /// <summary>
    /// Ordered list of database migrations. The database <c>user_version</c> is the version of the last applied step.<br />
    /// Version 1 is the original schema (before versioned migrations existed). Databases created by older app versions
    /// have user_version 0 or 1 and may still lack the clones RoundedCorners column, so step 2 adds it when missing
    /// (step 5 later drops it from both tables again).<br />
    /// <strong>Never edit or reorder an existing step, only append new ones</strong> (and raise AppConstants.DatabaseVersion
    /// and CreateDatabaseSql to match).
    /// </summary>
    internal static readonly IReadOnlyList<DbMigration> Migrations = new List<DbMigration> {
      new DbMigration(2, "MDSHOWindowClones.RoundedCorners (added in app 1.0.25.0)", conn => {
        bool exists = false;
        using (SqliteCommand cmd = conn.CreateCommand()) {
          cmd.CommandText = "SELECT count(*) FROM pragma_table_info('MDSHOWindowClones') WHERE name = 'RoundedCorners' COLLATE NOCASE";
          exists = Convert.ToInt64(cmd.ExecuteScalar()) > 0;
        }
        if (!exists) {
          Execute(conn, "ALTER TABLE MDSHOWindowClones ADD COLUMN RoundedCorners INTEGER DEFAULT 1 NOT NULL;");
        }
      }),
      new DbMigration(3, "Indexes on the foreign key columns", conn => {
        Execute(conn, "CREATE INDEX IF NOT EXISTS IX_Shortcuts_ParentShortcutID ON Shortcuts(ParentShortcutID);");
        Execute(conn, "CREATE INDEX IF NOT EXISTS IX_Shortcuts_ParentMDSHOWindowID ON Shortcuts(ParentMDSHOWindowID);");
        Execute(conn, "CREATE INDEX IF NOT EXISTS IX_MDSHOWindowClones_ParentMDSHOWindowID ON MDSHOWindowClones(ParentMDSHOWindowID);");
      }),
      new DbMigration(4, "Run commands: Shortcuts.ProcessRunAsAdmin and Shortcuts.ProcessWorkingFolder (Run Command window)", conn => {
        if (!ColumnExists(conn, "Shortcuts", "ProcessRunAsAdmin")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN ProcessRunAsAdmin INTEGER NOT NULL DEFAULT 0;");
        }
        if (!ColumnExists(conn, "Shortcuts", "ProcessWorkingFolder")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN ProcessWorkingFolder TEXT NOT NULL DEFAULT '';");
        }
      }),
      new DbMigration(5, "Drop MDSHOWindows.RoundedCorners and MDSHOWindowClones.RoundedCorners (corners now follow the docked state)", conn => {
        // DROP COLUMN needs SQLite 3.35+, which the app bundles (pinned by a test). No index, trigger or view uses the
        // column, and DROP COLUMN keeps the rows, other columns, indexes, foreign keys and AUTOINCREMENT counters.
        // Unlike a table rebuild, it never drops MDSHOWindows, so ON DELETE CASCADE cannot remove clones or shortcuts.
        if (ColumnExists(conn, "MDSHOWindows", "RoundedCorners")) {
          Execute(conn, "ALTER TABLE MDSHOWindows DROP COLUMN RoundedCorners;");
        }
        if (ColumnExists(conn, "MDSHOWindowClones", "RoundedCorners")) {
          Execute(conn, "ALTER TABLE MDSHOWindowClones DROP COLUMN RoundedCorners;");
        }
      }),
      new DbMigration(6, "Rename Shortcuts.Notes to Comment (button comments; MDSHOWindows.Notes is unchanged)", conn => {
        // RENAME COLUMN (SQLite 3.25+) keeps the rows, the text, indexes and foreign keys.
        if (ColumnExists(conn, "Shortcuts", "Notes") && !ColumnExists(conn, "Shortcuts", "Comment")) {
          Execute(conn, "ALTER TABLE Shortcuts RENAME COLUMN Notes TO Comment;");
        }
      }),
      new DbMigration(7, "Note buttons: Shortcuts.IsNote and Shortcuts.NoteText", conn => {
        if (!ColumnExists(conn, "Shortcuts", "IsNote")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN IsNote INTEGER NOT NULL DEFAULT 0;");
        }
        if (!ColumnExists(conn, "Shortcuts", "NoteText")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN NoteText TEXT NOT NULL DEFAULT '';");
        }
      }),
      new DbMigration(8, "Note windows remember their place: NoteWindows table", conn => {
        Execute(conn, @"CREATE TABLE IF NOT EXISTS NoteWindows (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          ShortcutID INTEGER NOT NULL UNIQUE,
          Left INTEGER NOT NULL,
          Top INTEGER NOT NULL,
          Width INTEGER NOT NULL,
          Height INTEGER NOT NULL,
          State INTEGER NOT NULL DEFAULT 0,
          IsOpen INTEGER NOT NULL DEFAULT 0,
          FOREIGN KEY(ShortcutID) REFERENCES Shortcuts(ID) ON DELETE CASCADE);");
      }),
      new DbMigration(9, "Note windows can stay on top: NoteWindows.IsTopmost", conn => {
        if (!ColumnExists(conn, "NoteWindows", "IsTopmost")) {
          Execute(conn, "ALTER TABLE NoteWindows ADD COLUMN IsTopmost INTEGER NOT NULL DEFAULT 0;");
        }
      }),
      new DbMigration(10, "Note window colours: Shortcuts.NoteBorderColor, NoteTitleBackgroundColor, NoteTitleTextColor, NoteBackgroundColor, NoteTextColor", conn => {
        if (!ColumnExists(conn, "Shortcuts", "NoteBorderColor")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN NoteBorderColor TEXT NOT NULL DEFAULT '';");
        }
        if (!ColumnExists(conn, "Shortcuts", "NoteTitleBackgroundColor")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN NoteTitleBackgroundColor TEXT NOT NULL DEFAULT '';");
        }
        if (!ColumnExists(conn, "Shortcuts", "NoteTitleTextColor")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN NoteTitleTextColor TEXT NOT NULL DEFAULT '';");
        }
        if (!ColumnExists(conn, "Shortcuts", "NoteBackgroundColor")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN NoteBackgroundColor TEXT NOT NULL DEFAULT '';");
        }
        if (!ColumnExists(conn, "Shortcuts", "NoteTextColor")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN NoteTextColor TEXT NOT NULL DEFAULT '';");
        }
      }),
      new DbMigration(11, "Wrap text: NoteWindows.IsWrapText and MDSHOWindows.CommentWrapText", conn => {
        if (!ColumnExists(conn, "NoteWindows", "IsWrapText")) {
          Execute(conn, "ALTER TABLE NoteWindows ADD COLUMN IsWrapText INTEGER NOT NULL DEFAULT 0;");
        }
        if (!ColumnExists(conn, "MDSHOWindows", "CommentWrapText")) {
          Execute(conn, "ALTER TABLE MDSHOWindows ADD COLUMN CommentWrapText INTEGER NOT NULL DEFAULT 0;");
        }
      }),
      new DbMigration(12, "Reserve screen space when docked: MDSHOWindows.ReserveDockedSpace", conn => {
        if (!ColumnExists(conn, "MDSHOWindows", "ReserveDockedSpace")) {
          Execute(conn, "ALTER TABLE MDSHOWindows ADD COLUMN ReserveDockedSpace INTEGER NOT NULL DEFAULT 0;");
        }
      }),
      new DbMigration(13, "Show version in title: MDSHOWindows.ShowVersionInTitle (on)", conn => {
        if (!ColumnExists(conn, "MDSHOWindows", "ShowVersionInTitle")) {
          Execute(conn, "ALTER TABLE MDSHOWindows ADD COLUMN ShowVersionInTitle INTEGER NOT NULL DEFAULT 1;");
        }
      }),
      new DbMigration(14, "Reserve screen space when docked removed: MDSHOWindows.ReserveDockedSpace dropped", conn => {
        // Like step 5: DROP COLUMN (SQLite 3.35+, bundled) keeps the rows, other columns, indexes and foreign keys.
        if (ColumnExists(conn, "MDSHOWindows", "ReserveDockedSpace")) {
          Execute(conn, "ALTER TABLE MDSHOWindows DROP COLUMN ReserveDockedSpace;");
        }
      }),
      new DbMigration(15, "Default colours: DefaultColors table (Set as default in the Colours window)", conn => {
        Execute(conn, @"CREATE TABLE IF NOT EXISTS DefaultColors (
          Kind TEXT NOT NULL PRIMARY KEY,
          BorderColor TEXT NOT NULL,
          TitleBackgroundColor TEXT NOT NULL,
          TitleTextColor TEXT NOT NULL,
          BackgroundColor TEXT NOT NULL,
          TextColor TEXT NOT NULL);");
      }),
      new DbMigration(16, "App settings: AppSettings table (the Bring panels to front shortcut)", conn => {
        Execute(conn, @"CREATE TABLE IF NOT EXISTS AppSettings (
          Key TEXT NOT NULL PRIMARY KEY,
          Value TEXT NOT NULL);");
      }),
      new DbMigration(17, "Places per screen setup: ScreenSetups and ScreenSetupPlaces tables", conn => {
        // No foreign key to the windows: a replacing import re-adds them with the same IDs, and the places must stay.
        Execute(conn, @"CREATE TABLE IF NOT EXISTS ScreenSetups (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          Key TEXT NOT NULL UNIQUE,
          Name TEXT NOT NULL,
          LastUsed TEXT NOT NULL DEFAULT '');
        CREATE TABLE IF NOT EXISTS ScreenSetupPlaces (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          SetupID INTEGER NOT NULL,
          Kind INTEGER NOT NULL,
          ItemID INTEGER NOT NULL,
          ScreenDeviceName TEXT NOT NULL,
          Left INTEGER NOT NULL,
          Top INTEGER NOT NULL,
          Width INTEGER NOT NULL,
          Height INTEGER NOT NULL,
          Dock INTEGER NOT NULL DEFAULT 0,
          UNIQUE(SetupID, Kind, ItemID),
          FOREIGN KEY(SetupID) REFERENCES ScreenSetups(ID) ON DELETE CASCADE);");
        AddScreenSetupsLastUsed(conn);
      }),
      new DbMigration(18, "Note text size: NoteWindows.FontSize (0 = 12)", conn => {
        if (!ColumnExists(conn, "NoteWindows", "FontSize")) {
          Execute(conn, "ALTER TABLE NoteWindows ADD COLUMN FontSize INTEGER NOT NULL DEFAULT 0;");
        }
        // A 1.7.0 test build database skips the version 17 repair once it is at 18, so repair it here too.
        AddScreenSetupsLastUsed(conn);
      }),
      new DbMigration(19, "snippets: Shortcuts.IsSnippet and Shortcuts.SnippetText", conn => {
        if (!ColumnExists(conn, "Shortcuts", "IsSnippet")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN IsSnippet INTEGER NOT NULL DEFAULT 0;");
        }
        if (!ColumnExists(conn, "Shortcuts", "SnippetText")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN SnippetText TEXT NOT NULL DEFAULT '';");
        }
      }),
      new DbMigration(20, "Note fonts: Shortcuts.TextFont (Courier New)", conn => {
        if (!ColumnExists(conn, "Shortcuts", "TextFont")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN TextFont TEXT NOT NULL DEFAULT 'Courier New';");
        }
      }),
      // Runs once (the version is raised in the same transaction): a size can't tell DIPs from points.
      new DbMigration(21, "Note text sizes: NoteWindows.FontSize from DIPs to whole points", conn => {
        if (TableExists(conn, "NoteWindows") && ColumnExists(conn, "NoteWindows", "FontSize")) {
          // The same as NoteWindowPlace.FontSizeFromDips: 0 or less is 0 (the default), else round(DIPs × 0.75) in 8 to 72.
          Execute(conn, "UPDATE NoteWindows SET FontSize = CASE WHEN FontSize <= 0 THEN 0 "
            + "ELSE MIN(72, MAX(8, CAST(ROUND(FontSize * 0.75) AS INTEGER))) END;");
        }
      }),
      new DbMigration(22, "Comment fonts and sizes, and text history: Shortcuts.CommentFont, CommentFontSize, TextPrevious1/2 and CommentPrevious1/2 with their times", conn => {
        if (!ColumnExists(conn, "Shortcuts", "CommentFont")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN CommentFont TEXT NOT NULL DEFAULT 'Courier New';");
        }
        if (!ColumnExists(conn, "Shortcuts", "CommentFontSize")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN CommentFontSize INTEGER NOT NULL DEFAULT 0;");
        }
        foreach (string column in new[] { "TextPrevious1", "TextPrevious1Time", "TextPrevious2", "TextPrevious2Time",
            "CommentPrevious1", "CommentPrevious1Time", "CommentPrevious2", "CommentPrevious2Time" }) {
          if (!ColumnExists(conn, "Shortcuts", column)) {
            Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN " + column + " TEXT NOT NULL DEFAULT '';");
          }
        }
      }),
      new DbMigration(23, "Snippet text sizes: Shortcuts.TextFontSize", conn => {
        if (!ColumnExists(conn, "Shortcuts", "TextFontSize")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN TextFontSize INTEGER NOT NULL DEFAULT 0;");
        }
      }),
      new DbMigration(24, "Text history table: History rows from Shortcuts.TextPrevious1/2 and CommentPrevious1/2, then those columns dropped", conn => {
        Execute(conn, @"CREATE TABLE IF NOT EXISTS History (
          ID INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT UNIQUE,
          ShortcutID INTEGER NOT NULL,
          Field TEXT NOT NULL,
          Text TEXT NOT NULL,
          KeptAt TEXT NOT NULL,
          FOREIGN KEY(ShortcutID) REFERENCES Shortcuts(ID) ON DELETE CASCADE);");
        Execute(conn, "CREATE INDEX IF NOT EXISTS IX_History_ShortcutID_Field_KeptAt ON History(ShortcutID, Field, KeptAt);");
        // The older copy first, so it gets the lower ID; empty copies are skipped.
        foreach ((string field, string column) in new[] { ("Text", "TextPrevious2"), ("Text", "TextPrevious1"), ("Comment", "CommentPrevious2"), ("Comment", "CommentPrevious1") }) {
          if (ColumnExists(conn, "Shortcuts", column) && ColumnExists(conn, "Shortcuts", column + "Time")) {
            Execute(conn, "INSERT INTO History (ShortcutID, Field, Text, KeptAt) SELECT ID, '" + field + "', " + column + ", " + column + "Time "
              + "FROM Shortcuts WHERE " + column + " <> '' ORDER BY ID;");
          }
        }
        foreach (string column in OldHistoryColumns) {
          if (ColumnExists(conn, "Shortcuts", column)) {
            Execute(conn, "ALTER TABLE Shortcuts DROP COLUMN " + column + ";");
          }
        }
      }),
      new DbMigration(25, "Saved colour highlights of notes: Shortcuts.NoteHighlights", conn => {
        if (!ColumnExists(conn, "Shortcuts", "NoteHighlights")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN NoteHighlights TEXT NOT NULL DEFAULT '';");
        }
      }),
      new DbMigration(26, "More options settings per button: Shortcuts.Text* and Comment* CurrentLine, WholeWords, MatchCase and WrapText", conn => {
        foreach ((string column, int value) in ViewOptionColumns) {
          if (!ColumnExists(conn, "Shortcuts", column)) {
            Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN " + column + " INTEGER NOT NULL DEFAULT " + value + ";");
          }
        }
        // Highlight current line was one app setting: off for everything when it was off.
        if (TableExists(conn, "AppSettings")) {
          Execute(conn, "UPDATE Shortcuts SET TextCurrentLine = 0, CommentCurrentLine = 0 "
            + "WHERE EXISTS (SELECT 1 FROM AppSettings WHERE Key = 'HighlightCurrentLine' AND Value = 'Off');");
          Execute(conn, "DELETE FROM AppSettings WHERE Key = 'HighlightCurrentLine';");
        }
        // Comments and snippets wrapped like their panel: each button gets its panel's value (found through its groups).
        if (ColumnExists(conn, "MDSHOWindows", "CommentWrapText")) {
          Execute(conn, @"WITH RECURSIVE Owner(ID, WindowID) AS (
              SELECT ID, ParentMDSHOWindowID FROM Shortcuts WHERE ParentMDSHOWindowID IS NOT NULL
              UNION SELECT s.ID, o.WindowID FROM Shortcuts s JOIN Owner o ON s.ParentShortcutID = o.ID)
            UPDATE Shortcuts SET
              CommentWrapText = (SELECT w.CommentWrapText FROM Owner o JOIN MDSHOWindows w ON w.ID = o.WindowID WHERE o.ID = Shortcuts.ID),
              TextWrapText = CASE WHEN IsSnippet = 1 THEN (SELECT w.CommentWrapText FROM Owner o JOIN MDSHOWindows w ON w.ID = o.WindowID WHERE o.ID = Shortcuts.ID) ELSE 0 END
            WHERE ID IN (SELECT ID FROM Owner);");
          Execute(conn, "ALTER TABLE MDSHOWindows DROP COLUMN CommentWrapText;");
        }
      }),
      new DbMigration(27, "Sync groundwork: SyncId, SortKey, ChangedAt and ChangedBy on panels and buttons, the DeletedItems table and this PC's DeviceId; Shortcuts.Position dropped", conn => {
        EnsureDeviceId(conn);
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (string table in new[] { "MDSHOWindows", "Shortcuts" }) {
          foreach ((string column, string type) in SyncColumns) {
            if (!ColumnExists(conn, table, column)) {
              Execute(conn, "ALTER TABLE " + table + " ADD COLUMN " + column + " " + type + ";");
            }
          }
          // Every row gets its own SyncId, and a change record of now on this PC.
          Execute(conn, "UPDATE " + table + " SET SyncId = " + SyncTriggers.NewGuid + " WHERE SyncId = '';");
          Execute(conn, "UPDATE " + table + " SET ChangedAt = " + now + ", ChangedBy = " + SyncTriggers.Device + " WHERE ChangedAt = 0;");
        }
        // Sort keys in the old order: panels by ID, buttons by Position then ID within each parent.
        bool hasPosition = ColumnExists(conn, "Shortcuts", "Position");
        GiveSortKeys(conn, "SELECT ID, SortKey, 0 FROM MDSHOWindows ORDER BY ID", "MDSHOWindows");
        GiveSortKeys(conn, "SELECT ID, SortKey, COALESCE(ParentShortcutID, -ParentMDSHOWindowID) FROM Shortcuts ORDER BY "
          + "COALESCE(ParentShortcutID, -ParentMDSHOWindowID), " + (hasPosition ? "Position, " : "") + "ID", "Shortcuts");
        if (hasPosition) {
          Execute(conn, "ALTER TABLE Shortcuts DROP COLUMN Position;");
        }
        Execute(conn, @"CREATE TABLE IF NOT EXISTS DeletedItems (
          SyncId TEXT NOT NULL PRIMARY KEY,
          Kind TEXT NOT NULL,
          DeletedAt INTEGER NOT NULL,
          DeletedBy TEXT NOT NULL);");
        Execute(conn, "CREATE UNIQUE INDEX IF NOT EXISTS UX_MDSHOWindows_SyncId ON MDSHOWindows(SyncId) WHERE SyncId <> '';");
        Execute(conn, "CREATE UNIQUE INDEX IF NOT EXISTS UX_Shortcuts_SyncId ON Shortcuts(SyncId) WHERE SyncId <> '';");
      }),
      new DbMigration(28, "Sync: History.FromPc, the PC a text that lost a sync clash came from", conn => {
        if (!ColumnExists(conn, "History", "FromPc")) {
          Execute(conn, "ALTER TABLE History ADD COLUMN FromPc TEXT NOT NULL DEFAULT '';");
        }
      }),
      new DbMigration(29, "Icons, Single click to open and Show version in title become app settings: the first panel's values copied, the three MDSHOWindows columns dropped", conn => {
        // The first panel is the one shown first: by SortKey, then SyncId. A setting already saved is kept.
        foreach ((string column, string key) in OldLookColumns) {
          if (ColumnExists(conn, "MDSHOWindows", column)) {
            Execute(conn, "INSERT INTO AppSettings (Key, Value) SELECT '" + key + "', CASE WHEN " + column + " = 0 THEN 'Off' ELSE 'On' END "
              + "FROM MDSHOWindows ORDER BY SortKey, SyncId LIMIT 1 ON CONFLICT(Key) DO NOTHING;");
            Execute(conn, "ALTER TABLE MDSHOWindows DROP COLUMN " + column + ";");
          }
        }
      }),
      new DbMigration(30, "Panels and clones can stay on top: MDSHOWindows.IsTopmost and MDSHOWindowClones.IsTopmost", conn => {
        foreach (string table in new[] { "MDSHOWindows", "MDSHOWindowClones" }) {
          if (!ColumnExists(conn, table, "IsTopmost")) {
            Execute(conn, "ALTER TABLE " + table + " ADD COLUMN IsTopmost INTEGER NOT NULL DEFAULT 0;");
          }
        }
      }),
      new DbMigration(31, "Run commands keep Wrap text: Shortcuts.ProcessWrapText (off)", conn => {
        if (!ColumnExists(conn, "Shortcuts", "ProcessWrapText")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN ProcessWrapText INTEGER NOT NULL DEFAULT 0;");
        }
      }),
      new DbMigration(32, "Notes keep Show paragraph marks: Shortcuts.NoteShowMarks (off); Midnight's new title bar", conn => {
        if (!ColumnExists(conn, "Shortcuts", "NoteShowMarks")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN NoteShowMarks INTEGER NOT NULL DEFAULT 0;");
        }
        UpdateMidnightTitle(conn);
      }),
      new DbMigration(33, "Images pasted in notes: NoteImages table", conn => {
        Execute(conn, NoteImagesSql);
      }),
      new DbMigration(34, "Hotkey buttons: Shortcuts.IsHotkey, HotkeyKeys, HotkeyApp, HotkeyWindowTitle, HotkeyWhenClosed and HotkeyAppPath", conn => {
        foreach ((string column, string type) in HotkeyColumns) {
          if (!ColumnExists(conn, "Shortcuts", column)) {
            Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN " + column + " " + type + ";");
          }
        }
      }),
      new DbMigration(35, "Run commands can hide the console window: Shortcuts.ProcessRunHidden (off)", conn => {
        if (!ColumnExists(conn, "Shortcuts", "ProcessRunHidden")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN ProcessRunHidden INTEGER NOT NULL DEFAULT 0;");
        }
      }),
      new DbMigration(36, "Redacted words of notes: Shortcuts.NoteRedactions and NoteSameLengthBars (on)", conn => {
        if (!ColumnExists(conn, "Shortcuts", "NoteRedactions")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN NoteRedactions TEXT NOT NULL DEFAULT '';");
        }
        if (!ColumnExists(conn, "Shortcuts", "NoteSameLengthBars")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN NoteSameLengthBars INTEGER NOT NULL DEFAULT 1;");
        }
      }),
      new DbMigration(37, "Blurred names: MDSHOWindows.NameBlur and Shortcuts.NameBlur (not set)", conn => {
        foreach (string table in new[] { "MDSHOWindows", "Shortcuts" }) {
          if (!ColumnExists(conn, table, "NameBlur")) {
            Execute(conn, "ALTER TABLE " + table + " ADD COLUMN NameBlur INTEGER NOT NULL DEFAULT 0;");
          }
        }
      }),
      new DbMigration(38, "What a button opens is learned when it is used: Shortcuts.TargetState (not known)", conn => {
        if (!ColumnExists(conn, "Shortcuts", "TargetState")) {
          Execute(conn, "ALTER TABLE Shortcuts ADD COLUMN TargetState INTEGER NOT NULL DEFAULT 0;");
        }
      })
    };

    /// <summary>Version 34: the columns of a hotkey button.</summary>
    private static readonly (string Column, string Type)[] HotkeyColumns = {
      ("IsHotkey", "INTEGER NOT NULL DEFAULT 0"),
      ("HotkeyKeys", "TEXT NOT NULL DEFAULT ''"),
      ("HotkeyApp", "TEXT NOT NULL DEFAULT ''"),
      ("HotkeyWindowTitle", "TEXT NOT NULL DEFAULT ''"),
      ("HotkeyWhenClosed", "INTEGER NOT NULL DEFAULT 0"),
      ("HotkeyAppPath", "TEXT NOT NULL DEFAULT ''"),
    };

    /// <summary>Version 33: the PNG of each image pasted in a note, by the hash its token in the text names.</summary>
    internal const string NoteImagesSql = @"
        CREATE TABLE IF NOT EXISTS NoteImages (
          Hash TEXT NOT NULL PRIMARY KEY,
          Png BLOB NOT NULL,
          Width INTEGER NOT NULL,
          Height INTEGER NOT NULL,
          AddedAt INTEGER NOT NULL DEFAULT 0);";

    /// <summary>The panel columns version 29 moves into app settings, with their keys.</summary>
    internal static readonly (string Column, string Key)[] OldLookColumns = {
      ("SolidIcons", LookSettings.SolidIconsKey), ("SingleClickToOpen", LookSettings.SingleClickToOpenKey),
      ("ShowVersionInTitle", LookSettings.ShowVersionInTitleKey) };

    /// <summary>The columns version 27 adds to MDSHOWindows and Shortcuts.</summary>
    internal static readonly (string Column, string Type)[] SyncColumns = {
      ("SyncId", "TEXT NOT NULL DEFAULT ''"), ("SortKey", "TEXT NOT NULL DEFAULT ''"),
      ("ChangedAt", "INTEGER NOT NULL DEFAULT 0"), ("ChangedBy", "TEXT NOT NULL DEFAULT ''") };

    /// <summary>Saves this PC's DeviceId in AppSettings when it has none.</summary>
    internal static void EnsureDeviceId(SqliteConnection conn) {
      Execute(conn, "INSERT INTO AppSettings (Key, Value) VALUES ('DeviceId', " + SyncTriggers.NewGuid + ") "
        + "ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value WHERE AppSettings.Value = '';");
    }

    // The query gives ID, SortKey and a sibling-list number, in order. A list with a missing or bad key gets keys in
    // that order; the keys that are already fine and in order stay.
    private static void GiveSortKeys(SqliteConnection conn, string query, string table) {
      List<(long Id, string Key, long List)> rows = new List<(long, string, long)>();
      using (SqliteCommand cmd = conn.CreateCommand()) {
        cmd.CommandText = query;
        using (SqliteDataReader r = cmd.ExecuteReader()) {
          while (r.Read()) {
            rows.Add((r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? 0 : r.GetInt64(2)));
          }
        }
      }
      foreach (IGrouping<long, (long Id, string Key, long List)> list in rows.GroupBy(x => x.List)) {
        List<(long Id, string Key, long List)> siblings = list.ToList();
        if (siblings.All(x => MDSHO.Common.SortKeys.IsValid(x.Key))) {
          continue;
        }
        string[] keys = MDSHO.Common.SortKeys.Reorder(siblings.Select(x => x.Key).ToList());
        for (int i = 0; i < siblings.Count; i++) {
          if (keys[i] != siblings[i].Key) {
            using (SqliteCommand cmd = conn.CreateCommand()) {
              cmd.CommandText = "UPDATE " + table + " SET SortKey = @key WHERE ID = @id";
              cmd.Parameters.AddWithValue("@key", keys[i]);
              cmd.Parameters.AddWithValue("@id", siblings[i].Id);
              cmd.ExecuteNonQuery();
            }
          }
        }
      }
    }

    /// <summary>Midnight's title bar until 2.2.19.</summary>
    internal const string OldMidnightTitle = "#FF1B2A41";
    /// <summary>Midnight's title bar from 2.2.19: it stands out from its body enough for paragraph marks.</summary>
    internal const string NewMidnightTitle = "#FF4A5B78";

    /// <summary>
    /// Version 32: notes and saved default colours with all five colours of the Midnight preset get its new title bar
    /// (any letter case). A colour that differs anywhere is the user's own and stays. The change record is left as it
    /// is: every PC makes the same change when it upgrades, and a newer record would let the whole row win over edits
    /// another PC made but this one has not merged yet.
    /// </summary>
    private static void UpdateMidnightTitle(SqliteConnection conn) {
      Execute(conn, "UPDATE Shortcuts SET NoteTitleBackgroundColor = '" + NewMidnightTitle + "' "
        + "WHERE upper(NoteTitleBackgroundColor) = '" + OldMidnightTitle + "' AND upper(NoteBorderColor) = '#FF3A4A63' "
        + "AND upper(NoteTitleTextColor) = '#FFE8EEF5' AND upper(NoteBackgroundColor) = '#FF26344A' AND upper(NoteTextColor) = '#FFDCE6F0';");
      if (TableExists(conn, "DefaultColors")) {
        Execute(conn, "UPDATE DefaultColors SET TitleBackgroundColor = '" + NewMidnightTitle + "' "
          + "WHERE upper(TitleBackgroundColor) = '" + OldMidnightTitle + "' AND upper(BorderColor) = '#FF3A4A63' "
          + "AND upper(TitleTextColor) = '#FFE8EEF5' AND upper(BackgroundColor) = '#FF26344A' AND upper(TextColor) = '#FFDCE6F0';");
      }
    }

    /// <summary>The columns version 26 adds, with their defaults: current line on, the rest off.</summary>
    internal static readonly (string Column, int Default)[] ViewOptionColumns = {
      ("TextCurrentLine", 1), ("TextWholeWords", 0), ("TextMatchCase", 0), ("TextWrapText", 0),
      ("CommentCurrentLine", 1), ("CommentWholeWords", 0), ("CommentMatchCase", 0), ("CommentWrapText", 0) };

    /// <summary>The two earlier copies of database versions 22 and 23, moved into History by version 24.</summary>
    internal static readonly string[] OldHistoryColumns = { "TextPrevious1", "TextPrevious1Time", "TextPrevious2", "TextPrevious2Time",
      "CommentPrevious1", "CommentPrevious1Time", "CommentPrevious2", "CommentPrevious2Time" };

    /// <summary>Adds ScreenSetups.LastUsed if missing. The 1.7.0 test build made version 17 without it.</summary>
    private static void AddScreenSetupsLastUsed(SqliteConnection conn) {
      if (TableExists(conn, "ScreenSetups") && !ColumnExists(conn, "ScreenSetups", "LastUsed")) {
        Execute(conn, "ALTER TABLE ScreenSetups ADD COLUMN LastUsed TEXT NOT NULL DEFAULT '';");
      }
    }

    private static bool TableExists(SqliteConnection conn, string table) {
      using (SqliteCommand cmd = conn.CreateCommand()) {
        cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = @table";
        cmd.Parameters.AddWithValue("@table", table);
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
      }
    }

    private static bool ColumnExists(SqliteConnection conn, string table, string column) {
      using (SqliteCommand cmd = conn.CreateCommand()) {
        cmd.CommandText = "SELECT count(*) FROM pragma_table_info(@table) WHERE name = @column COLLATE NOCASE";
        cmd.Parameters.AddWithValue("@table", table);
        cmd.Parameters.AddWithValue("@column", column);
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
      }
    }

    /// <summary>
    /// Copy the database next to itself as <c>name.bak-v{oldVersion}-{yyyyMMddHHmmss}</c> using the SQLite online backup.
    /// </summary>
    private static void BackupDatabase(int oldVersion) {
      string databaseFilePath = MDSHO.Common.Paths.GetAppDataLocalDatabaseFilePath();
      string backupPath = databaseFilePath + ".bak-v" + oldVersion + "-" + DateTime.Now.ToString("yyyyMMddHHmmss");
      using (SqliteConnection source = new SqliteConnection(ConnectionFactory.GetConnectionString()))
      using (SqliteConnection destination = new SqliteConnection("Data Source=" + backupPath + ";Pooling=False")) {
        source.Open();
        destination.Open();
        source.BackupDatabase(destination);
      }
      MDSHO.Common.AppLog.Information("Database backed up to {BackupPath} before upgrading from version {OldVersion}", backupPath, oldVersion);
    }

    /// <summary>
    /// Read the database <c>user_version</c> over a read-only, unpooled connection (reading never changes the file).
    /// </summary>
    internal static int ReadUserVersion() {
      SqliteConnectionStringBuilder builder = new SqliteConnectionStringBuilder(ConnectionFactory.GetConnectionString()) {
        Mode = SqliteOpenMode.ReadOnly,
        Pooling = false
      };
      using (SqliteConnection conn = new SqliteConnection(builder.ToString())) {
        conn.Open();
        using (SqliteCommand cmd = new SqliteCommand("PRAGMA user_version;", conn)) {
          return Convert.ToInt32(cmd.ExecuteScalar());
        }
      }
    }

    /// <summary>
    /// Apply, in order, every migration newer than the database <c>user_version</c>. A database whose version is higher
    /// than every version this app knows throws <see cref="MDSHO.Core.DatabaseTooNewException"/> and is left untouched. The database is backed up first
    /// when there is anything to apply. Each step has its own transaction; a failing step is rolled back, the
    /// exception is rethrown and the database stays at the last successfully applied version.
    /// </summary>
    internal static void ApplyMigrations(IReadOnlyList<DbMigration> migrations) {
      CreateDatabase();
      int currentVersion = ReadUserVersion();
      // A database from a newer MDSHO: never migrate, write or back it up.
      int supportedVersion = MDSHO.Common.AppConstants.DatabaseVersion;
      foreach (DbMigration migration in migrations) {
        supportedVersion = Math.Max(supportedVersion, migration.Version);
      }
      if (currentVersion > supportedVersion) {
        throw new MDSHO.Core.DatabaseTooNewException(currentVersion, supportedVersion);
      }
      List<DbMigration> pending = new List<DbMigration>();
      foreach (DbMigration migration in migrations) {
        if (migration.Version > currentVersion) {
          pending.Add(migration);
        }
      }
      if (pending.Count == 0) {
        MDSHO.Common.AppLog.Information("Database version {DatabaseVersion}", currentVersion);
        return;
      }
      pending.Sort((a, b) => a.Version.CompareTo(b.Version));
      BackupDatabase(currentVersion);
      foreach (DbMigration migration in pending) {
        using (SqliteConnection conn = new SqliteConnection(ConnectionFactory.GetConnectionString())) {
          conn.Open();
          using (SqliteTransaction tx = conn.BeginTransaction()) {
            // The sync triggers name columns a step may change; they are made again after the last step.
            SyncTriggers.Drop(conn);
            migration.Apply(conn);
            Execute(conn, $"PRAGMA user_version = {migration.Version};");
            tx.Commit();
          }
        }
        MDSHO.Common.AppLog.Information("Database migration {Version} applied: {Name}", migration.Version, migration.Name);
      }
      MDSHO.Common.AppLog.Information("Database version {DatabaseVersion}", pending[pending.Count - 1].Version);
    }

    /// <summary>The version of the database file, or null when there is none yet (a new install). Never creates or
    /// changes the file.</summary>
    internal static int? FileVersion() {
      string databaseFilePath = MDSHO.Common.Paths.GetAppDataLocalDatabaseFilePath();
      if (!File.Exists(databaseFilePath) || new FileInfo(databaseFilePath).Length == 0) {
        return null;
      }
      return ReadUserVersion();
    }

    /// <summary>The version of the database when it exists and is older than this MDSHO (an upgrade is due), else null.
    /// Never creates or changes the file.</summary>
    internal static int? VersionBeforeUpgrade() {
      string databaseFilePath = MDSHO.Common.Paths.GetAppDataLocalDatabaseFilePath();
      if (!File.Exists(databaseFilePath) || new FileInfo(databaseFilePath).Length == 0) {
        return null;
      }
      int version = ReadUserVersion();
      return version < MDSHO.Common.AppConstants.DatabaseVersion ? version : null;
    }

    /// <summary>
    /// Update the database with the latest changes.
    /// </summary>
    public static void Upgrade() {
      ApplyMigrations(Migrations);
      RepairVersion17();
      EnsureSyncSchema();
    }

    // This PC's DeviceId and the sync triggers as this version makes them (no write when they are already right).
    private static void EnsureSyncSchema() {
      using (SqliteConnection conn = new SqliteConnection(ConnectionFactory.GetConnectionString())) {
        conn.Open();
        using (SqliteTransaction tx = conn.BeginTransaction()) {
          bool hasId;
          using (SqliteCommand cmd = conn.CreateCommand()) {
            cmd.CommandText = "SELECT count(*) FROM AppSettings WHERE Key = 'DeviceId' AND Value <> ''";
            hasId = Convert.ToInt64(cmd.ExecuteScalar()) > 0;
          }
          if (!hasId) {
            EnsureDeviceId(conn);
          }
          SyncTriggers.Ensure(conn);
          tx.Commit();
        }
      }
    }

    // Fixes a database from the 1.7.0 test build (version 17 or later).
    private static void RepairVersion17() {
      if (ReadUserVersion() < 17) {
        return;
      }
      using (SqliteConnection conn = new SqliteConnection(ConnectionFactory.GetConnectionString())) {
        conn.Open();
        if (TableExists(conn, "ScreenSetups") && !ColumnExists(conn, "ScreenSetups", "LastUsed")) {
          using (SqliteTransaction tx = conn.BeginTransaction()) {
            AddScreenSetupsLastUsed(conn);
            tx.Commit();
          }
          MDSHO.Common.AppLog.Information("Database version 17 repaired: ScreenSetups.LastUsed added");
        }
      }
    }
    

  }

}
