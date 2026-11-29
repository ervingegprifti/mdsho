using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Database version 13 adds MDSHOWindows.ShowVersionInTitle: the title bar of a panel (and its clones) shows the MDSHO
  /// version after the title. On for every panel, existing ones included. Version 29 makes it an app setting.
  /// </summary>
  public class DatabaseV13MigrationTests : IDisposable {
    private TempDb db;
    public void Dispose() { if (db != null) { db.Dispose(); } }

    // A version 12 database: the version 9 schema with the version 10 to 12 steps applied.
    private void BuildV12Db() {
      db = new TempDb(false);
      db.Exec("PRAGMA user_version = 9;" + DatabaseV10MigrationTests.V9Sql
        + "INSERT INTO MDSHOWindows (ID,Title,ScreenDeviceName,Left,Top,Width,Height,BorderColor,BackgroundColor,TextColor,TitleBackgroundColor,TitleTextColor,Notes,SolidIcons,SingleClickToOpen) VALUES "
        + "(1,'W1','D1',0,0,300,400,'#FF000001','#FF000002','#FF000003','#FF000004','#FF000005','',1,1);");
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 10).Apply(c);
        SchemaManager.Migrations.Single(m => m.Version == 11).Apply(c);
        SchemaManager.Migrations.Single(m => m.Version == 12).Apply(c);
      }
      db.Exec("PRAGMA user_version = 12; UPDATE MDSHOWindows SET CommentWrapText = 1;");
    }

    private long Columns(string table, string column) {
      return db.Scalar("SELECT count(*) FROM pragma_table_info('" + table + "') WHERE name = '" + column + "' COLLATE NOCASE");
    }

    [Fact]
    public void There_is_a_version_13_step() {
      Assert.Single(SchemaManager.Migrations, m => m.Version == 13);
    }

    [Fact]
    public void V12_database_migrates_to_13_with_the_version_shown_and_keeps_the_rest() {
      BuildV12Db();
      DataStore.Upgrade();
      Assert.True(db.Scalar("PRAGMA user_version") >= 13);
      // Version 29 makes both app settings, from the first panel, and drops the column.
      Assert.Equal(0, Columns("MDSHOWindows", "ShowVersionInTitle"));
      Assert.True(LookSettings.ShowVersionInTitle);
      Assert.True(LookSettings.SingleClickToOpen);
      // Version 26 moves comment wrap from the panel to each button.
      Assert.Equal(0, Columns("MDSHOWindows", "CommentWrapText"));
      Assert.Contains(Directory.GetFiles(db.Folder, "test.sqlite3.bak-v*"), p => p.Contains("bak-v12-"));
    }

    [Fact]
    public void Running_the_v13_step_twice_does_nothing_the_second_time() {
      BuildV12Db();
      DataStore.Upgrade();
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 13).Apply(c);
      }
      Assert.Equal(1, Columns("MDSHOWindows", "ShowVersionInTitle"));
    }

    [Fact]
    public void A_new_database_shows_the_version_as_an_app_setting() {
      db = new TempDb();
      // Version 29 moves the setting from each panel to the whole app.
      Assert.Equal(0, Columns("MDSHOWindows", "ShowVersionInTitle"));
      Assert.True(LookSettings.ShowVersionInTitle);
    }
  }
}
