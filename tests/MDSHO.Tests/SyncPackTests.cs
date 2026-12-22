using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MDSHO.Core;
using MDSHO.Data;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Sync format 2: each PC writes its items in a few pack files (and its shortcut files in blob packs) instead of one
  /// file per item, so a first sync through a cloud makes a few requests, not one per item. A change rewrites only the
  /// pack that holds it; a reader downloads only the packs with items it has not merged. Format 1 folders (one file per
  /// item) are still read, and a PC rewrites its own folder in format 2 on its first round.
  /// </summary>
  public class SyncPackTests : IDisposable {
    private readonly SyncPcs pcs = new SyncPcs();
    private readonly SyncPc a;
    private readonly SyncPc b;

    public SyncPackTests() {
      a = pcs.Add("Home PC");
      b = pcs.Add("Work PC");
    }

    public void Dispose() { pcs.Dispose(); }

    private static List<Shortcut> Notes(SyncPc pc, int count, string prefix = "note ") {
      pc.Use();
      List<Shortcut> notes = new List<Shortcut>();
      // In one transaction: hundreds of separate writes, each waiting for the disk, took seconds.
      using (ITransactionScope tx = DataStore.BeginTransaction()) {
        for (int i = 0; i < count; i++) {
          Shortcut s = DataStore.Shortcuts.CreateNote(null, pc.FirstPanelId);
          DataStore.Shortcuts.UpdateNoteText(s.ID, prefix + i);
          notes.Add(DataStore.Shortcuts.Get(s.ID));
        }
        tx.Commit();
      }
      return notes;
    }

    private static Shortcut Link(SyncPc pc, string name, byte[] bytes) {
      pc.Use();
      Shortcut link = DataStore.Shortcuts.Create(null, pc.FirstPanelId, name, @"C:\Windows\notepad.exe", ".lnk", Guid.NewGuid().ToString());
      Directory.CreateDirectory(pc.ShortcutsPath);
      File.WriteAllBytes(Path.Combine(pc.ShortcutsPath, link.Guid + ".lnk"), bytes);
      return link;
    }

    private string Folder(SyncPc pc, string sub = null) => sub == null ? Path.Combine(pcs.Folder, pc.DeviceId) : Path.Combine(pcs.Folder, pc.DeviceId, sub);

    private SyncIndex Index(SyncPc pc) => SyncFolder.ReadIndex(Folder(pc)).Index;

    private static string[] Files(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder) : Array.Empty<string>();

    private static List<string> Writes(FakeCloudStore cloud, string device) {
      return cloud.Calls.Where(c => c.StartsWith("write " + device + "/", StringComparison.Ordinal) || c == "index " + device).ToList();
    }

    // ---- Writing ----

    [Fact]
    public void Items_and_shortcut_files_go_into_a_few_packs_that_the_index_lists() {
      Notes(a, 300);
      Link(a, "Notepad", new byte[] { 76, 0, 0, 0, 9, 9 });
      a.Sync();
      Assert.Empty(Files(Folder(a, SyncFolder.ItemsName)));
      Assert.Empty(Files(Folder(a, SyncFolder.BlobsName)));
      string[] packs = Files(Folder(a, SyncFolder.PacksName));
      // 302 items (the panel, 300 notes, the link) in two item packs, the link's file in one blob pack.
      Assert.Equal(3, packs.Length);
      SyncIndex index = Index(a);
      Assert.Equal(2, index.Format);
      Assert.Equal(302, index.Items.Count);
      HashSet<string> names = new HashSet<string>(packs.Select(Path.GetFileNameWithoutExtension), StringComparer.Ordinal);
      Assert.All(index.Items.Values, e => Assert.Contains(e.Pack, names));
      Assert.All(index.BlobPacks.Values, p => Assert.Contains(p, names));
      Assert.Single(index.BlobPacks);
      // Each pack is named by the SHA-256 of its content.
      Assert.All(packs, p => Assert.Equal(Path.GetFileNameWithoutExtension(p), SyncFolder.Hash(File.ReadAllBytes(p))));
    }

    [Fact]
    public void Changing_one_note_rewrites_one_pack_and_the_index() {
      FakeCloudStore cloud = new FakeCloudStore();
      a.Store = cloud;
      List<Shortcut> notes = Notes(a, 300);
      Link(a, "Notepad", new byte[] { 76, 0, 0, 0, 1 });
      a.Sync();
      Assert.Equal(4, Writes(cloud, a.DeviceId).Count); // two item packs, one blob pack, the index
      cloud.Calls.Clear();
      a.Use();
      DataStore.Shortcuts.UpdateNoteText(notes[123].ID, "changed");
      SyncResult result = a.Sync();
      List<string> writes = Writes(cloud, a.DeviceId);
      Assert.Equal(2, writes.Count);
      Assert.StartsWith("write " + a.DeviceId + "/packs/", writes[0], StringComparison.Ordinal);
      Assert.Equal("index " + a.DeviceId, writes[1]);
      Assert.Equal(2, result.WrittenCount);
    }

    [Fact]
    public void A_pack_that_went_missing_is_written_again_on_the_next_write() {
      List<Shortcut> notes = Notes(a, 300);
      a.Sync();
      string[] packs = Files(Folder(a, SyncFolder.PacksName));
      Assert.Equal(2, packs.Length);
      SyncIndex index = Index(a);
      string untouched = index.Items[notes[0].SyncId].Pack;
      Shortcut other = notes.First(n => index.Items[n.SyncId].Pack != untouched);
      string missing = Path.Combine(Folder(a, SyncFolder.PacksName), untouched + ".json");
      File.Delete(missing);
      a.Use();
      DataStore.Shortcuts.UpdateNoteText(other.ID, "changed");
      a.Sync();
      Assert.True(File.Exists(missing));
      b.Sync();
      Assert.Equal("note 0", b.Button(notes[0].SyncId).NoteText);
    }

    [Fact]
    public void A_reader_downloads_only_the_packs_with_items_it_has_not_merged() {
      FakeCloudStore cloud = new FakeCloudStore();
      a.Store = cloud;
      b.Store = cloud;
      List<Shortcut> notes = Notes(a, 300);
      Link(a, "Notepad", new byte[] { 76, 0, 0, 0, 2 });
      a.Sync();
      b.Sync();
      // Home takes Work's panel in, and Work reads that: both are settled before the change.
      a.Sync();
      b.Sync();
      Assert.Equal(301, b.Buttons().Count);
      a.Use();
      DataStore.Shortcuts.UpdateNoteText(notes[7].ID, "changed");
      a.Sync();
      cloud.Calls.Clear();
      b.Sync();
      List<string> packReads = cloud.Calls.Where(c => c.StartsWith("read " + a.DeviceId + "/packs/", StringComparison.Ordinal)).ToList();
      Assert.Single(packReads);
      Assert.Equal("changed", b.Button(notes[7].SyncId).NoteText);
    }

    [Fact]
    public void A_renamed_shortcut_does_not_download_its_unchanged_file_again() {
      FakeCloudStore cloud = new FakeCloudStore();
      a.Store = cloud;
      b.Store = cloud;
      Shortcut link = Link(a, "Notepad", new byte[] { 76, 0, 0, 0, 3 });
      a.Sync();
      b.Sync();
      a.Use();
      DataStore.Shortcuts.UpdateName(link.ID, "Editor");
      a.Sync();
      cloud.Calls.Clear();
      b.Sync();
      Assert.Equal("Editor", b.Button(link.SyncId).Name);
      string blobPack = Index(cloud, a).BlobPacks.Values.Single();
      Assert.DoesNotContain("read " + a.DeviceId + "/packs/" + blobPack + ".json", cloud.Calls);
    }

    private static SyncIndex Index(FakeCloudStore cloud, SyncPc pc) => SyncFolder.ReadIndex(cloud, pc.DeviceId).Index;

    [Fact]
    public void Two_PCs_round_trip_through_a_cloud_in_packs() {
      FakeCloudStore cloud = new FakeCloudStore(SyncKinds.OneDrive);
      a.Store = cloud;
      b.Store = cloud;
      List<Shortcut> home = Notes(a, 250, "home ");
      List<Shortcut> work = Notes(b, 5, "work ");
      byte[] bytes = { 76, 0, 0, 0, 4, 4, 4 };
      Shortcut link = Link(a, "Notepad", bytes);
      a.Sync();
      b.Sync();
      a.Sync();
      Assert.Equal(a.Snapshot(), b.Snapshot());
      Assert.Equal("home 249", b.Button(home[249].SyncId).NoteText);
      Assert.Equal("work 4", a.Button(work[4].SyncId).NoteText);
      Shortcut there = b.Button(link.SyncId);
      Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(b.ShortcutsPath, there.Guid + ".lnk")));
      Assert.DoesNotContain(cloud.Names(), n => n.Contains("/items/", StringComparison.Ordinal) || n.Contains("/blobs/", StringComparison.Ordinal));
      // A change and a delete go back.
      b.Use();
      DataStore.Shortcuts.UpdateNoteText(b.Button(home[0].SyncId).ID, "edited at work");
      DataStore.Shortcuts.Delete(b.Button(home[1].SyncId).ID);
      b.Sync();
      a.Sync();
      Assert.Equal("edited at work", a.Button(home[0].SyncId).NoteText);
      Assert.Null(a.Button(home[1].SyncId));
      Assert.Equal(a.Snapshot(), b.Snapshot());
    }

    // ---- Packs the reader must not trust ----

    [Fact]
    public void A_pack_whose_hash_does_not_match_is_not_used_and_the_round_says_so() {
      Notes(b, 3);
      b.Sync();
      string pack = Files(Folder(b, SyncFolder.PacksName)).Single();
      byte[] good = File.ReadAllBytes(pack);
      byte[] bad = (byte[])good.Clone();
      int at = Encoding.UTF8.GetString(bad).IndexOf("note 1", StringComparison.Ordinal);
      bad[at] = (byte)'N';
      File.WriteAllBytes(pack, bad);
      string before = a.Snapshot();
      SyncResult result = a.Sync();
      Assert.True(result.FolderReachable);
      Assert.False(result.Applied);
      Assert.Equal(4, result.Waiting); // the panel and three notes
      Assert.Equal(before, a.Snapshot());
      File.WriteAllBytes(pack, good);
      result = a.Sync();
      Assert.Equal(0, result.Waiting);
      Assert.Equal(3, a.Buttons().Count);
      Assert.Equal(2, a.Panels().Count);
    }

    // ---- Format 1 (one file per item) ----

    [Fact]
    public void A_PC_still_on_format_1_is_read() {
      b.WriteFormat = 1;
      List<Shortcut> notes = Notes(b, 3);
      byte[] bytes = { 76, 0, 0, 0, 5 };
      Shortcut link = Link(b, "Notepad", bytes);
      b.Sync();
      Assert.Equal(1, Index(b).Format);
      Assert.NotEmpty(Files(Folder(b, SyncFolder.ItemsName)));
      Assert.Empty(Files(Folder(b, SyncFolder.PacksName)));
      a.Sync();
      Assert.Equal("note 2", a.Button(notes[2].SyncId).NoteText);
      Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(a.ShortcutsPath, a.Button(link.SyncId).Guid + ".lnk")));
      // And a later change on it too.
      b.Use();
      DataStore.Shortcuts.UpdateNoteText(notes[0].ID, "changed");
      b.Sync();
      a.Sync();
      Assert.Equal("changed", a.Button(notes[0].SyncId).NoteText);
      Assert.Equal(a.Snapshot(), b.Snapshot());
    }

    [Fact]
    public void A_PC_updated_from_format_1_rewrites_its_own_folder_in_packs_and_removes_its_old_files() {
      b.WriteFormat = 1;
      List<Shortcut> notes = Notes(b, 3);
      Link(b, "Notepad", new byte[] { 76, 0, 0, 0, 6 });
      Notes(a, 1, "home ");
      a.WriteFormat = 1;
      a.Sync();
      b.Sync();
      a.Sync();
      string[] homeItems = Files(Folder(a, SyncFolder.ItemsName));
      Assert.NotEmpty(homeItems);
      // Work PC is updated: its first round writes packs and removes its old item and blob files, nothing else.
      b.WriteFormat = SyncIndex.CurrentFormat;
      SyncResult result = b.Sync();
      Assert.True(result.Wrote);
      Assert.Equal(2, Index(b).Format);
      Assert.Empty(Files(Folder(b, SyncFolder.ItemsName)));
      Assert.Empty(Files(Folder(b, SyncFolder.BlobsName)));
      Assert.NotEmpty(Files(Folder(b, SyncFolder.PacksName)));
      Assert.Equal(homeItems, Files(Folder(a, SyncFolder.ItemsName)));
      // Both index files are in format 2, so a bad index.json never sends a reader to the removed files.
      Assert.Equal(2, SyncFolder.ReadIndex(Folder(b)).Index.Format);
      File.WriteAllText(Path.Combine(Folder(b), SyncFolder.IndexName), "{");
      Assert.Equal(SyncIndexState.FromPrevious, SyncFolder.ReadIndex(Folder(b)).State);
      Assert.Equal(2, SyncFolder.ReadIndex(Folder(b)).Index.Format);
      b.Sync();
      // Home PC (still format 1) reads nothing new and nothing doubles; a change still arrives.
      a.Sync();
      Assert.Equal(a.Snapshot(), b.Snapshot());
      b.Use();
      DataStore.Shortcuts.UpdateNoteText(notes[1].ID, "after the update");
      b.Sync();
      a.Sync();
      Assert.Equal("after the update", a.Button(notes[1].SyncId).NoteText);
      Assert.Equal(a.Snapshot(), b.Snapshot());
    }

    [Fact]
    public void A_format_1_reader_sees_a_PC_with_a_newer_MDSHO() {
      // What MDSHO 2.2.3 and older do with this PC's index: any format above theirs is a newer MDSHO.
      a.Sync();
      string text = File.ReadAllText(Path.Combine(Folder(a), SyncFolder.IndexName));
      Assert.Contains("\"format\": 2", text);
      Assert.True(SyncIndex.CurrentFormat > 1);
    }
  }
}
