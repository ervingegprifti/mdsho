using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json.Nodes;
using MDSHO.Core;
using MDSHO.Data;
using Microsoft.Data.Sqlite;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Export format 4 carries the images pasted in notes: each as images/&lt;hash&gt;.png in the zip and listed in
  /// data.json. Replace puts back exactly the file's images; Add as new adds the ones this PC lacks. Backups, which are
  /// exports, carry them too. Older files still import.
  /// </summary>
  public class NoteImagePortabilityTests : IDisposable {
    private readonly TempDb db = new TempDb();

    public void Dispose() => db.Dispose();

    private static readonly byte[] PngA = { 0x89, 0x50, 0x4E, 0x47, 1 };
    private static readonly byte[] PngB = { 0x89, 0x50, 0x4E, 0x47, 2 };

    private string Zip(string name = "export.zip") => Path.Combine(db.Folder, name);

    // A note whose text shows an image.
    private string NoteWith(byte[] png) {
      string hash = DataStore.NoteImages.Add(png, 3, 4);
      Panel panel = DataStore.Panels.LoadAll()[0];
      Shortcut note = DataStore.Shortcuts.CreateNote(null, panel.ID);
      note.NoteText = "see " + NoteImageText.Token(hash);
      DataStore.Shortcuts.Update(note);
      return hash;
    }

    private static byte[] Entry(string zip, string name) {
      using (ZipArchive z = ZipFile.OpenRead(zip))
      using (MemoryStream ms = new MemoryStream()) {
        ZipArchiveEntry entry = z.GetEntry(name);
        if (entry == null) {
          return null;
        }
        using (Stream s = entry.Open()) {
          s.CopyTo(ms);
        }
        return ms.ToArray();
      }
    }

    [Fact]
    public void An_export_carries_each_image_as_a_png_entry_listed_in_data_json() {
      string hash = NoteWith(PngA);
      ExportManifest m = DataExporter.Export(Zip());
      Assert.Equal(4, ExportManifest.CurrentFormatVersion);
      Assert.Equal(4, m.FormatVersion);
      Assert.Equal(1, m.Counts.Images);
      Assert.Equal(PngA, Entry(Zip(), "images/" + hash + ".png"));
      JsonNode data = JsonNode.Parse(Entry(Zip(), "data.json"));
      JsonNode image = Assert.Single(data["images"].AsArray());
      Assert.Equal(hash, (string)image["hash"]);
      Assert.Equal((3, 4), ((int)image["width"], (int)image["height"]));
      Assert.Null(image["png"]);
      Assert.Equal(1, (int)JsonNode.Parse(Entry(Zip(), "manifest.json"))["counts"]["images"]);
    }

    [Fact]
    public void Replace_puts_back_exactly_the_images_of_the_file() {
      string a = NoteWith(PngA);
      DataExporter.Export(Zip());
      DataStore.NoteImages.Delete(a);
      string b = DataStore.NoteImages.Add(PngB, 1, 1);
      DataImporter.Import(Zip(), ImportMode.Replace);
      Assert.Equal(new[] { a }, DataStore.NoteImages.Hashes());
      Assert.Equal(PngA, DataStore.NoteImages.Get(a).Png);
      Assert.Equal((3, 4), (DataStore.NoteImages.Get(a).Width, DataStore.NoteImages.Get(a).Height));
      Assert.False(DataStore.NoteImages.Exists(b));
    }

    [Fact]
    public void Add_as_new_adds_the_images_this_pc_lacks_and_keeps_its_own() {
      string a = NoteWith(PngA);
      DataExporter.Export(Zip());
      DataStore.NoteImages.Delete(a);
      string b = DataStore.NoteImages.Add(PngB, 1, 1);
      DataImporter.Import(Zip(), ImportMode.AddAsNew);
      Assert.Equal(new[] { a, b }.OrderBy(h => h, StringComparer.Ordinal), DataStore.NoteImages.Hashes());
      // Twice adds nothing more.
      DataImporter.Import(Zip(), ImportMode.AddAsNew);
      Assert.Equal(2, DataStore.NoteImages.Hashes().Count);
    }

    [Fact]
    public void A_damaged_image_stops_the_import_and_changes_nothing() {
      string a = NoteWith(PngA);
      DataExporter.Export(Zip());
      using (ZipArchive z = ZipFile.Open(Zip(), ZipArchiveMode.Update)) {
        z.GetEntry("images/" + a + ".png").Delete();
        using (Stream s = z.CreateEntry("images/" + a + ".png").Open()) {
          s.Write(PngB);
        }
      }
      DataStore.NoteImages.Delete(a);
      DataPortabilityException ex = Assert.Throws<DataPortabilityException>(() => DataImporter.Import(Zip(), ImportMode.Replace));
      Assert.Contains("image", ex.Message);
      Assert.Empty(DataStore.NoteImages.Hashes());
    }

    [Fact]
    public void A_format_3_file_without_images_still_imports() {
      NoteWith(PngA);
      DataExporter.Export(Zip());
      using (ZipArchive z = ZipFile.Open(Zip(), ZipArchiveMode.Update)) {
        foreach (ZipArchiveEntry e in z.Entries.Where(e => e.FullName.StartsWith("images/")).ToList()) {
          e.Delete();
        }
        JsonNode manifest = JsonNode.Parse(ReadAndDelete(z, "manifest.json"));
        manifest["formatVersion"] = 3;
        manifest["counts"].AsObject().Remove("images");
        manifest["schemaVersion"] = 32;
        Write(z, "manifest.json", manifest.ToJsonString());
        JsonNode data = JsonNode.Parse(ReadAndDelete(z, "data.json"));
        data.AsObject().Remove("images");
        Write(z, "data.json", data.ToJsonString());
      }
      DataImporter.Import(Zip(), ImportMode.Replace);
      Assert.Empty(DataStore.NoteImages.Hashes());
      Assert.Single(DataStore.Shortcuts.GetAll(), s => s.IsNote == 1);
    }

    [Fact]
    public void A_newer_export_format_is_refused() {
      DataExporter.Export(Zip());
      using (ZipArchive z = ZipFile.Open(Zip(), ZipArchiveMode.Update)) {
        JsonNode manifest = JsonNode.Parse(ReadAndDelete(z, "manifest.json"));
        manifest["formatVersion"] = 5;
        Write(z, "manifest.json", manifest.ToJsonString());
      }
      Assert.Contains("formatVersion", Assert.Throws<DataPortabilityException>(() => DataImporter.Inspect(Zip())).Message);
    }

    [Fact]
    public void The_backup_hash_changes_when_an_image_is_added() {
      string before = DataExporter.DataHash();
      DataStore.NoteImages.Add(PngA, 1, 1);
      Assert.NotEqual(before, DataExporter.DataHash());
    }

    [Fact]
    public void A_backup_before_an_upgrade_from_version_32_has_no_images() {
      db.DropSyncTriggers();
      db.Exec("DROP TABLE NoteImages; PRAGMA user_version = 32;");
      SqliteConnection.ClearAllPools();
      ExportManifest m = DataExporter.Export(Zip(), new ExportOptions { BeforeUpgrade = true });
      Assert.Equal(32, m.SchemaVersion);
      Assert.Equal(0, m.Counts.Images);
      Assert.Empty(JsonNode.Parse(Entry(Zip(), "data.json"))["images"].AsArray());
    }

    private static string ReadAndDelete(ZipArchive z, string name) {
      ZipArchiveEntry e = z.GetEntry(name);
      string text;
      using (StreamReader r = new StreamReader(e.Open())) {
        text = r.ReadToEnd();
      }
      e.Delete();
      return text;
    }

    private static void Write(ZipArchive z, string name, string text) {
      using (StreamWriter w = new StreamWriter(z.CreateEntry(name).Open())) {
        w.Write(text);
      }
    }
  }
}
