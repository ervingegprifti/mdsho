using System;
using System.IO;
using System.Linq;
using System.Text;
using MDSHO.Core;
using MDSHO.Data;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Sync carries the images pasted in notes: a note's item lists the hashes of its images, and their PNGs go in the blob
  /// packs. A PC that already has an image does not download it. The folder is written in format 3 (which older MDSHO
  /// does not read) only once a note holds an image, and stays 3 after that.
  /// </summary>
  public class NoteImageSyncTests : IDisposable {
    private readonly SyncPcs pcs = new SyncPcs();
    private readonly SyncPc a;
    private readonly SyncPc b;

    private static readonly byte[] PngA = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 1, 44, 0, 0, 0, 200, 8, 6, 0, 0, 0 };
    private static readonly byte[] PngB = { 0x89, 0x50, 0x4E, 0x47, 2 };

    public NoteImageSyncTests() {
      a = pcs.Add("Home PC");
      b = pcs.Add("Work PC");
    }

    public void Dispose() { pcs.Dispose(); }

    // A note on the PC whose text shows the image; returns the note.
    private static Shortcut NoteWith(SyncPc pc, string text) {
      pc.Use();
      Shortcut s = DataStore.Shortcuts.CreateNote(null, pc.FirstPanelId);
      DataStore.Shortcuts.UpdateNoteText(s.ID, text);
      return DataStore.Shortcuts.Get(s.ID);
    }

    private static string Image(SyncPc pc, byte[] png, int width = 300, int height = 200) {
      pc.Use();
      return DataStore.NoteImages.Add(png, width, height);
    }

    private string Folder(SyncPc pc, string sub = null) => sub == null ? Path.Combine(pcs.Folder, pc.DeviceId) : Path.Combine(pcs.Folder, pc.DeviceId, sub);

    private SyncIndex Index(SyncPc pc) => SyncFolder.ReadIndex(Folder(pc)).Index;

    [Fact]
    public void A_note_with_an_image_brings_the_image_to_the_other_pc() {
      string hash = Image(a, PngA);
      Shortcut note = NoteWith(a, "look " + NoteImageText.Token(hash));
      a.Sync();
      SyncIndex index = Index(a);
      Assert.Contains(hash, index.Blobs);
      Assert.True(index.BlobPacks.ContainsKey(hash));
      SyncResult got = b.Sync();
      Assert.Equal(0, got.Waiting);
      Assert.Equal(note.NoteText, b.Button(note.SyncId).NoteText);
      b.Use();
      NoteImage image = DataStore.NoteImages.Get(hash);
      Assert.Equal(PngA, image.Png);
      // The size is read from the PNG.
      Assert.Equal((300, 200), (image.Width, image.Height));
    }

    [Fact]
    public void The_item_of_a_note_lists_its_images_and_others_have_no_images_key() {
      string hash = Image(a, PngA);
      SyncItem item = new SyncItem { SyncId = "x" };
      Assert.DoesNotContain("images", Encoding.UTF8.GetString(item.ToBytes()));
      item.Images = new System.Collections.Generic.List<string> { hash };
      SyncItem back = SyncItem.Parse(item.ToBytes());
      Assert.Equal(new[] { hash }, back.Images);
      // A bad hash is dropped.
      string bad = Encoding.UTF8.GetString(item.ToBytes()).Replace(hash, "nothex");
      Assert.Empty(SyncItem.Parse(Encoding.UTF8.GetBytes(bad)).Images);
    }

    [Fact]
    public void Without_images_the_folder_stays_in_format_2() {
      Assert.Equal(3, SyncIndex.CurrentFormat);
      NoteWith(a, "plain");
      a.Sync();
      Assert.Equal(2, Index(a).Format);
      // An image that no note shows is not synced and does not raise the format.
      Image(a, PngA);
      a.Sync();
      Assert.Equal(2, Index(a).Format);
      Assert.Empty(Index(a).Blobs);
    }

    [Fact]
    public void Once_written_in_format_3_the_folder_stays_3_after_every_image_is_removed() {
      string hash = Image(a, PngA);
      Shortcut note = NoteWith(a, NoteImageText.Token(hash));
      a.Sync();
      Assert.Equal(3, Index(a).Format);
      a.Use();
      DataStore.Shortcuts.UpdateNoteText(note.ID, "no image now");
      DataStore.NoteImages.Delete(hash);
      a.Sync();
      SyncIndex index = Index(a);
      Assert.Equal(3, index.Format);
      Assert.DoesNotContain(hash, index.Blobs);
      // Still 3 on a round with nothing new to write.
      a.Sync();
      Assert.Equal(3, Index(a).Format);
    }

    [Fact]
    public void A_pc_that_has_the_image_does_not_download_it() {
      string hash = Image(a, PngA);
      Shortcut note = NoteWith(a, NoteImageText.Token(hash));
      a.Sync();
      // Without the blob pack, a PC needs the image from elsewhere.
      foreach (string pack in Index(a).BlobPacks.Values.Distinct()) {
        File.Delete(Path.Combine(Folder(a, SyncFolder.PacksName), pack + ".json"));
      }
      // A PC without it waits for the blob.
      SyncPc c = pcs.Add("Laptop");
      SyncResult waits = c.Sync();
      Assert.Equal(1, waits.Waiting);
      Assert.Null(c.Button(note.SyncId));
      // One that has it takes the note.
      Image(b, PngA);
      SyncResult got = b.Sync();
      Assert.Equal(0, got.Waiting);
      Assert.Equal(note.NoteText, b.Button(note.SyncId).NoteText);
    }

    [Fact]
    public void An_image_missing_on_the_writing_pc_is_left_out() {
      Shortcut note = NoteWith(a, "gone " + NoteImageText.Token(NoteImageText.HashOf(PngB)));
      a.Sync();
      Assert.Empty(Index(a).Blobs);
      Assert.Equal(2, Index(a).Format);
      SyncResult got = b.Sync();
      Assert.Equal(0, got.Waiting);
      Assert.Equal(note.NoteText, b.Button(note.SyncId).NoteText);
    }

    [Fact]
    public void An_older_format_3_folder_reads_and_a_newer_one_does_not() {
      string hash = Image(a, PngA);
      NoteWith(a, NoteImageText.Token(hash));
      a.Sync();
      Assert.Equal(SyncIndexState.Ok, SyncFolder.ReadIndex(Folder(a)).State);
      string path = Path.Combine(Folder(a), "index.json");
      File.WriteAllText(path, File.ReadAllText(path).Replace("\"format\": 3", "\"format\": 4"));
      Assert.Equal(SyncIndexState.NewerFormat, SyncFolder.ReadIndex(Folder(a)).State);
    }
  }
}
