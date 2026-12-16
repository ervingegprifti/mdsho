using System;
using System.IO;
using System.Linq;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using Microsoft.Data.Sqlite;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Database version 33: the NoteImages table keeps the PNG of every image pasted in a note, by the hash its token in
  /// the text names (see <see cref="NoteImageText"/>). The order of images lives in the text, so the table has none.
  /// </summary>
  public class NoteImagesDataTests : IDisposable {
    private readonly TempDb db = new TempDb();

    public void Dispose() => db.Dispose();

    private static readonly byte[] PngA = { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };
    private static readonly byte[] PngB = { 0x89, 0x50, 0x4E, 0x47, 4, 5, 6 };

    private long Count() => db.Scalar("SELECT count(*) FROM NoteImages");

    // ---- Schema ----

    [Fact]
    public void Version_33_adds_the_NoteImages_table() {
      Assert.True(AppConstants.DatabaseVersion >= 33);
      Assert.Single(SchemaManager.Migrations, m => m.Version == 33);
      Assert.Equal("Hash TEXT 1 1|Png BLOB 1 0|Width INTEGER 1 0|Height INTEGER 1 0|AddedAt INTEGER 1 0",
        db.ScalarText("SELECT group_concat(name || ' ' || type || ' ' || \"notnull\" || ' ' || pk, '|') FROM pragma_table_info('NoteImages')"));
    }

    [Fact]
    public void A_v32_database_gets_the_table() {
      db.DropSyncTriggers();
      db.Exec("DROP TABLE NoteImages; PRAGMA user_version = 32;");
      SqliteConnection.ClearAllPools();
      DataStore.Upgrade();
      Assert.Equal(AppConstants.DatabaseVersion, db.Scalar("PRAGMA user_version"));
      Assert.Single(Directory.GetFiles(db.Folder, "test.sqlite3.bak-v32-*"));
      Assert.Equal(0, Count());
      DataStore.NoteImages.Add(PngA, 10, 20);
      Assert.Equal(1, Count());
    }

    [Fact]
    public void Running_the_v33_step_again_changes_nothing() {
      DataStore.NoteImages.Add(PngA, 10, 20);
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 33).Apply(c);
      }
      Assert.Equal(1, Count());
    }

    // ---- Repository ----

    [Fact]
    public void An_image_is_kept_by_its_hash_with_its_size() {
      string hash = DataStore.NoteImages.Add(PngA, 640, 480);
      Assert.Equal(NoteImageText.HashOf(PngA), hash);
      NoteImage image = DataStore.NoteImages.Get(hash);
      Assert.Equal(PngA, image.Png);
      Assert.Equal((640, 480), (image.Width, image.Height));
      Assert.True(image.AddedAt > 0);
      Assert.True(DataStore.NoteImages.Exists(hash));
      Assert.Null(DataStore.NoteImages.Get(NoteImageText.HashOf(PngB)));
      Assert.False(DataStore.NoteImages.Exists(NoteImageText.HashOf(PngB)));
    }

    [Fact]
    public void The_same_image_twice_is_kept_once() {
      string first = DataStore.NoteImages.Add(PngA, 640, 480);
      string again = DataStore.NoteImages.Add(PngA, 640, 480);
      Assert.Equal(first, again);
      Assert.Equal(1, Count());
    }

    [Fact]
    public void All_images_come_in_hash_order_and_one_can_be_deleted() {
      string a = DataStore.NoteImages.Add(PngA, 1, 1);
      string b = DataStore.NoteImages.Add(PngB, 2, 2);
      string[] sorted = new[] { a, b }.OrderBy(h => h, StringComparer.Ordinal).ToArray();
      Assert.Equal(sorted, DataStore.NoteImages.GetAll().Select(i => i.Hash));
      Assert.Equal(sorted, DataStore.NoteImages.Hashes());
      DataStore.NoteImages.Delete(a);
      Assert.Equal(new[] { b }, DataStore.NoteImages.Hashes());
    }

    [Fact]
    public void Adding_an_image_is_no_change_of_any_button() {
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5");
      DataStore.NoteImages.Add(PngA, 1, 1);
      Assert.Equal(0, db.Scalar("SELECT count(*) FROM Shortcuts WHERE ChangedAt <> 5"));
    }

    // ---- Sync and docs ----

    [Fact]
    public void Every_column_is_synced_as_a_blob_of_its_notes() {
      var fields = SyncFields.Columns.Where(f => f.Table == "NoteImages").ToList();
      Assert.Equal(new[] { "Hash", "Png", "Width", "Height", "AddedAt" }, fields.Select(f => f.Column));
      Assert.All(fields, f => Assert.Equal(SyncScope.Synced, f.Scope));
    }

    [Fact]
    public void The_database_page_lists_version_33() {
      string page = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "database.md"));
      // 2.3.0 is version 34 (hotkeys); the NoteImages step stays in the upgrade table.
      Assert.Contains("### NoteImages", page);
      Assert.Contains("| 33 | 2.2.23 |", page);
    }
  }
}
