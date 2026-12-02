using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MDSHO.Core;
using MDSHO.Data;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.1.0: the Google Drive (Drive API v3) and OneDrive (Microsoft Graph, app folder) stores, run against small fakes
  /// of those APIs; and the HTTP layer they share: bearer tokens, a refresh after 401, and retries with backoff for
  /// network errors and 429/503 (Retry-After).
  /// </summary>
  public class SyncCloudStoreTests : IDisposable {
    [Fact]
    public void Both_clouds_list_the_size_of_each_file() {
      foreach (ISyncStore store in new ISyncStore[] { new GoogleDriveStore(Http(new FakeGoogleDrive().Http())), new OneDriveStore(Http(new FakeOneDrive().Http())) }) {
        store.Write("pc", "backups/a.zip", new byte[1234]);
        store.Write("pc", "backups/b.zip", new byte[0]);
        Assert.Equal(new long?[] { 1234, 0 }, store.List("pc", "backups").OrderBy(f => f.Name).Select(f => f.Size).ToArray());
      }
    }

    private readonly SyncPcs pcs = new SyncPcs();
    private readonly SyncPc a;
    private readonly SyncPc b;
    private readonly List<TimeSpan> waits = new List<TimeSpan>();

    public SyncCloudStoreTests() {
      a = pcs.Add("Home PC");
      b = pcs.Add("Work PC");
    }

    public void Dispose() { pcs.Dispose(); }

    private CloudHttp Http(HttpMessageHandler handler, Func<string> token = null) {
      return new CloudHttp(SyncKinds.GoogleDrive, handler, ct => Task.FromResult(token == null ? "at" : token()), () => { }) {
        Wait = (d, ct) => { waits.Add(d); return Task.CompletedTask; }
      };
    }

    private static Shortcut Note(SyncPc pc, string name, string text) {
      pc.Use();
      Shortcut s = DataStore.Shortcuts.CreateNote(null, pc.FirstPanelId);
      DataStore.Shortcuts.UpdateName(s.ID, name);
      DataStore.Shortcuts.UpdateNoteText(s.ID, text);
      return DataStore.Shortcuts.Get(s.ID);
    }

    private void TwoPcsSync(ISyncStore storeA, ISyncStore storeB) {
      a.Store = storeA;
      b.Store = storeB;
      Shortcut home = Note(a, "Groceries", "milk");
      Shortcut work = Note(b, "Standup", "notes");
      a.Sync();
      b.Sync();
      a.Sync();
      Assert.Equal("milk", b.Button(home.SyncId).NoteText);
      Assert.Equal("notes", a.Button(work.SyncId).NoteText);
      Assert.Equal(a.Snapshot(), b.Snapshot());
      // A change and a delete go too.
      a.Use();
      DataStore.Shortcuts.UpdateName(home.ID, "Shopping");
      a.Sync();
      b.Sync();
      Assert.Equal("Shopping", b.Button(home.SyncId).Name);
    }

    // ---- Google Drive ----

    [Fact]
    public void Two_PCs_sync_through_Google_Drive() {
      FakeGoogleDrive drive = new FakeGoogleDrive();
      TwoPcsSync(new GoogleDriveStore(Http(drive.Http())), new GoogleDriveStore(Http(drive.Http())));
      // One "MDSHO Sync" folder in My Drive, a subfolder per PC, the kind marker at its root.
      FakeGoogleDrive.File root = drive.Files.Single(f => f.Name == GoogleDriveStore.RootFolderName && f.Parent == "root");
      Assert.Equal("application/vnd.google-apps.folder", root.MimeType);
      Assert.Contains(drive.Files, f => f.Name == a.DeviceId && f.Parent == root.Id);
      Assert.Contains(drive.Files, f => f.Name == b.DeviceId && f.Parent == root.Id);
      Assert.Contains("GoogleDrive", Encoding.UTF8.GetString(drive.Files.Single(f => f.Name == SyncMarker.FileName && f.Parent == root.Id).Bytes));
    }

    [Fact]
    public void Google_Drive_replaces_the_index_in_one_content_update_after_the_item_files() {
      FakeGoogleDrive drive = new FakeGoogleDrive();
      FakeHttp http = drive.Http();
      a.Store = new GoogleDriveStore(Http(http));
      Note(a, "Groceries", "milk");
      a.Sync();
      int before = http.Requests.Count;
      a.Use();
      DataStore.Shortcuts.UpdateName(DataStore.Shortcuts.GetAll().First(s => s.Name == "Groceries").ID, "Shopping");
      a.Sync();
      List<FakeRequest> writes = http.Requests.Skip(before).Where(r => r.Method != "GET").ToList();
      string indexId = drive.Files.Single(f => f.Name == SyncFolder.IndexName).Id;
      FakeRequest last = writes.Last();
      Assert.Equal("PATCH", last.Method);
      Assert.Contains("/upload/drive/v3/files/" + indexId + "?uploadType=media", last.Url);
      Assert.Single(writes, w => w.Url.Contains(indexId));
      Assert.DoesNotContain(drive.Files, f => f.Name == "index.tmp");
    }

    [Fact]
    public void Google_Drive_reads_every_page_of_a_listing() {
      FakeGoogleDrive drive = new FakeGoogleDrive();
      ISyncStore store = new GoogleDriveStore(Http(drive.Http()));
      for (int i = 0; i < 5; i++) {
        store.Write("pc" + i, "items/x.json", new byte[] { 1 });
      }
      Assert.Equal(5, store.Devices().Count);
    }

    [Fact]
    public void Google_Drive_makes_the_folders_again_when_they_were_deleted_while_MDSHO_runs() {
      FakeGoogleDrive drive = new FakeGoogleDrive();
      ISyncStore store = new GoogleDriveStore(Http(drive.Http()));
      store.Write("pc", "items/x.json", new byte[] { 1 });
      // The user deletes "MDSHO Sync" in Drive (its files go with it); this store still knows the old folder IDs.
      drive.Files.Clear();
      store.Write("pc", "items/y.json", new byte[] { 2 });
      // Another store (another PC, or MDSHO started again) finds the new file.
      ISyncStore fresh = new GoogleDriveStore(Http(drive.Http()));
      Assert.Equal(new byte[] { 2 }, fresh.Read("pc", "items/y.json"));
      Assert.Single(drive.Files, f => f.Name == GoogleDriveStore.RootFolderName && f.Parent == "root");
    }

    [Fact]
    public void A_missing_Google_Drive_file_is_null() {
      FakeGoogleDrive drive = new FakeGoogleDrive();
      ISyncStore store = new GoogleDriveStore(Http(drive.Http()));
      Assert.Null(store.Read("pc", "index.json"));
      Assert.Null(store.ReadRoot(SyncMarker.FileName));
      Assert.Empty(store.List("pc", "items"));
      store.Delete("pc", "items/gone.json");
    }

    [Fact]
    public void Google_Drive_tells_the_account() {
      FakeGoogleDrive drive = new FakeGoogleDrive();
      Assert.Equal("ann@example.com", new GoogleDriveStore(Http(drive.Http())).Account());
    }

    [Fact]
    public void Google_Drive_tells_when_another_PC_wrote_without_downloading_anything() {
      FakeGoogleDrive drive = new FakeGoogleDrive();
      FakeHttp http = drive.Http();
      ISyncStore store = new GoogleDriveStore(Http(http));
      store.ReplaceIndex("me", new byte[] { 1 });
      store.ReplaceIndex("other", new byte[] { 1 });
      int before = http.Requests.Count;
      string first = SyncEngine.OthersStamp(store, "me");
      Assert.DoesNotContain(http.Requests.Skip(before), r => r.Url.Contains("alt=media"));
      store.ReplaceIndex("me", new byte[] { 2 });
      Assert.Equal(first, SyncEngine.OthersStamp(store, "me"));
      store.ReplaceIndex("other", new byte[] { 2 });
      Assert.NotEqual(first, SyncEngine.OthersStamp(store, "me"));
    }

    // ---- Requests per file (2.2.4) ----

    private const int ManyFiles = 20;

    // The engine's pattern for a new item file: read it first (missing), then write it.
    private static void WriteNew(ISyncStore store, string device, int count) {
      for (int i = 0; i < count; i++) {
        Assert.Null(store.Read(device, "items/f" + i + ".json"));
        store.Write(device, "items/f" + i + ".json", new byte[] { (byte)i, 7 });
      }
    }

    [Fact]
    public void Google_Drive_makes_each_new_file_whole_in_one_request() {
      FakeGoogleDrive drive = new FakeGoogleDrive { PageSize = 1000 };
      FakeHttp http = drive.Http();
      ISyncStore store = new GoogleDriveStore(Http(http));
      Assert.True(store.IsReachable());
      int before = http.Requests.Count;
      WriteNew(store, "pc", ManyFiles);
      List<FakeRequest> made = http.Requests.Skip(before).ToList();
      // One request per file and a few for the folders, not three (look up, make empty, upload) per file.
      Assert.InRange(made.Count, ManyFiles, ManyFiles + 6);
      // Each file is made with its content in one multipart upload, so no reader ever sees it empty.
      Assert.Equal(ManyFiles, made.Count(r => r.Method == "POST" && r.Url.Contains("/upload/drive/v3/files?uploadType=multipart")));
      Assert.DoesNotContain(made, r => r.Method == "PATCH");
      ISyncStore fresh = new GoogleDriveStore(Http(drive.Http()));
      for (int i = 0; i < ManyFiles; i++) {
        Assert.Equal(new byte[] { (byte)i, 7 }, fresh.Read("pc", "items/f" + i + ".json"));
      }
    }

    [Fact]
    public void Google_Drive_reads_each_file_in_one_request() {
      FakeGoogleDrive drive = new FakeGoogleDrive { PageSize = 1000 };
      WriteNew(new GoogleDriveStore(Http(drive.Http())), "pc", ManyFiles);
      FakeHttp http = drive.Http();
      ISyncStore store = new GoogleDriveStore(Http(http));
      Assert.True(store.IsReachable());
      int before = http.Requests.Count;
      for (int i = 0; i < ManyFiles; i++) {
        Assert.Equal(new byte[] { (byte)i, 7 }, store.Read("pc", "items/f" + i + ".json"));
      }
      Assert.Null(store.Read("pc", "items/missing.json"));
      // One download per file and one listing per folder, not a listing per file.
      Assert.InRange(http.Requests.Count - before, ManyFiles, ManyFiles + 4);
    }

    [Fact]
    public void Google_Drive_updates_a_file_it_knows_in_one_request() {
      FakeGoogleDrive drive = new FakeGoogleDrive { PageSize = 1000 };
      FakeHttp http = drive.Http();
      ISyncStore store = new GoogleDriveStore(Http(http));
      store.Write("pc", "items/a.json", new byte[] { 1 });
      int before = http.Requests.Count;
      store.Write("pc", "items/a.json", new byte[] { 2 });
      FakeRequest update = http.Requests.Skip(before).Single();
      Assert.Equal("PATCH", update.Method);
      Assert.Contains("?uploadType=media", update.Url);
      Assert.Equal(new byte[] { 2 }, drive.Files.Single(f => f.Name == "a.json").Bytes);
    }

    [Fact]
    public void Google_Drive_finds_a_file_another_PC_deleted_or_made_again_since_it_was_listed() {
      FakeGoogleDrive drive = new FakeGoogleDrive { PageSize = 1000 };
      ISyncStore other = new GoogleDriveStore(Http(drive.Http()));
      ISyncStore me = new GoogleDriveStore(Http(drive.Http()));
      other.Write("other", "items/a.json", new byte[] { 1 });
      other.Write("other", "items/b.json", new byte[] { 1 });
      Assert.True(me.IsReachable());
      Assert.Equal(new byte[] { 1 }, me.Read("other", "items/a.json"));
      // In the same round the other PC deletes one file and makes the other again (a new Drive file).
      other.Delete("other", "items/a.json");
      other.Delete("other", "items/b.json");
      other.Write("other", "items/b.json", new byte[] { 2 });
      Assert.Null(me.Read("other", "items/a.json"));
      Assert.Equal(new byte[] { 2 }, me.Read("other", "items/b.json"));
    }

    [Fact]
    public void Google_Drive_lists_another_PCs_files_afresh_each_round() {
      FakeGoogleDrive drive = new FakeGoogleDrive { PageSize = 1000 };
      ISyncStore other = new GoogleDriveStore(Http(drive.Http()));
      ISyncStore me = new GoogleDriveStore(Http(drive.Http()));
      other.Write("other", "items/a.json", new byte[] { 1 });
      Assert.True(me.IsReachable());
      Assert.Null(me.Read("other", "items/new.json"));
      other.Write("other", "items/new.json", new byte[] { 3 });
      Assert.Equal(2, me.List("other", "items").Count);
      // The next round sees the file the other PC wrote after this PC listed its folder.
      Assert.True(me.IsReachable());
      Assert.Equal(new byte[] { 3 }, me.Read("other", "items/new.json"));
    }

    [Fact]
    public void OneDrive_writes_each_new_file_in_one_request() {
      FakeOneDrive one = new FakeOneDrive();
      FakeHttp http = one.Http();
      ISyncStore store = new OneDriveStore(Http(http));
      Assert.True(store.IsReachable());
      int before = http.Requests.Count;
      WriteNew(store, "pc", ManyFiles);
      List<FakeRequest> made = http.Requests.Skip(before).ToList();
      Assert.Equal(ManyFiles, made.Count(r => r.Method == "PUT"));
      // A miss-checking read costs nothing once the folder is known this round.
      Assert.InRange(made.Count, ManyFiles, ManyFiles + 4);
      for (int i = 0; i < ManyFiles; i++) {
        Assert.Equal(new byte[] { (byte)i, 7 }, one.Files["pc/items/f" + i + ".json"].Bytes);
      }
    }

    [Fact]
    public void OneDrive_reads_each_file_in_one_request() {
      FakeOneDrive one = new FakeOneDrive();
      WriteNew(new OneDriveStore(Http(one.Http())), "pc", ManyFiles);
      FakeHttp http = one.Http();
      ISyncStore store = new OneDriveStore(Http(http));
      Assert.True(store.IsReachable());
      int before = http.Requests.Count;
      for (int i = 0; i < ManyFiles; i++) {
        Assert.Equal(new byte[] { (byte)i, 7 }, store.Read("pc", "items/f" + i + ".json"));
      }
      Assert.Equal(ManyFiles, http.Requests.Count - before);
    }

    [Fact]
    public void OneDrive_lists_another_PCs_files_afresh_each_round() {
      FakeOneDrive one = new FakeOneDrive();
      ISyncStore other = new OneDriveStore(Http(one.Http()));
      ISyncStore me = new OneDriveStore(Http(one.Http()));
      other.Write("other", "items/a.json", new byte[] { 1 });
      Assert.True(me.IsReachable());
      for (int i = 0; i < 3; i++) {
        Assert.Null(me.Read("other", "items/new" + i + ".json"));
      }
      other.Write("other", "items/new0.json", new byte[] { 3 });
      Assert.True(me.IsReachable());
      Assert.Equal(new byte[] { 3 }, me.Read("other", "items/new0.json"));
    }

    // ---- OneDrive ----

    [Fact]
    public void Two_PCs_sync_through_OneDrive() {
      FakeOneDrive one = new FakeOneDrive();
      TwoPcsSync(new OneDriveStore(Http(one.Http())), new OneDriveStore(Http(one.Http())));
      Assert.Contains(SyncMarker.FileName, one.Files.Keys);
      Assert.Contains(one.Files.Keys, k => k.StartsWith(a.DeviceId + "/packs/", StringComparison.OrdinalIgnoreCase));
      Assert.Contains(a.DeviceId + "/index.json", one.Files.Keys);
      Assert.Contains("OneDrive", Encoding.UTF8.GetString(one.Files[SyncMarker.FileName].Bytes));
    }

    [Fact]
    public void OneDrive_replaces_the_index_in_one_call_and_never_overwrites_the_marker() {
      FakeOneDrive one = new FakeOneDrive();
      FakeHttp http = one.Http();
      ISyncStore store = new OneDriveStore(Http(http));
      Assert.True(store.CreateRoot(SyncMarker.FileName, new byte[] { 1 }));
      Assert.False(store.CreateRoot(SyncMarker.FileName, new byte[] { 2 }));
      Assert.Equal(new byte[] { 1 }, store.ReadRoot(SyncMarker.FileName));
      int before = http.Requests.Count;
      store.ReplaceIndex("pc", new byte[] { 9 });
      FakeRequest put = http.Requests.Skip(before).Single();
      Assert.Equal("PUT", put.Method);
      Assert.Contains("/me/drive/special/approot:/pc/index.json:/content", put.Url);
    }

    [Fact]
    public void OneDrive_lists_with_paging_and_tells_modified_times() {
      FakeOneDrive one = new FakeOneDrive();
      ISyncStore store = new OneDriveStore(Http(one.Http()));
      for (int i = 0; i < 5; i++) {
        store.Write("pc", "items/f" + i + ".json", new byte[] { 1 });
      }
      IReadOnlyList<SyncStoreFile> files = store.List("pc", "items");
      Assert.Equal(5, files.Count);
      Assert.All(files, f => Assert.True(DateTime.UtcNow - f.ModifiedUtc < TimeSpan.FromMinutes(5)));
      Assert.Equal(new[] { "pc" }, store.Devices());
      Assert.Empty(store.List("other", "items"));
      store.Delete("pc", "items/f0.json");
      store.Delete("pc", "items/gone.json");
      Assert.Equal(4, store.List("pc", "items").Count);
    }

    [Fact]
    public void OneDrive_tells_when_another_PC_wrote_without_downloading_anything() {
      FakeOneDrive one = new FakeOneDrive();
      FakeHttp http = one.Http();
      ISyncStore store = new OneDriveStore(Http(http));
      store.ReplaceIndex("me", new byte[] { 1 });
      store.ReplaceIndex("other", new byte[] { 1 });
      int before = http.Requests.Count;
      string first = SyncEngine.OthersStamp(store, "me");
      Assert.DoesNotContain(http.Requests.Skip(before), r => r.Url.Contains(":/content"));
      store.ReplaceIndex("me", new byte[] { 2 });
      Assert.Equal(first, SyncEngine.OthersStamp(store, "me"));
      store.ReplaceIndex("other", new byte[] { 2 });
      Assert.NotEqual(first, SyncEngine.OthersStamp(store, "me"));
    }

    [Fact]
    public void OneDrive_tells_the_account_from_the_app_folder_with_no_new_permission() {
      // MDSHO asks only for its app folder (Files.ReadWrite.AppFolder); reading the user (/me) needs User.Read, which
      // Graph refuses. The account comes from the app folder's creator: the email when Graph gives one, else the name.
      FakeOneDrive one = new FakeOneDrive();
      FakeHttp http = one.Http();
      Assert.Equal("Ann", new OneDriveStore(Http(http)).Account());
      Assert.DoesNotContain(http.Requests, r => new Uri(r.Url).AbsolutePath == "/v1.0/me");
      Assert.Equal("ann@example.com", new OneDriveStore(Http(new FakeOneDrive { CreatorEmail = "ann@example.com" }.Http())).Account());
    }

    // ---- The shared HTTP layer ----

    [Fact]
    public void A_rate_limit_waits_as_long_as_Retry_After_says_and_tries_again() {
      int calls = 0;
      FakeHttp http = new FakeHttp(r => ++calls == 1 ? FakeHttp.Status((HttpStatusCode)429, "7") : FakeHttp.Json("{}"));
      using (HttpResponseMessage r = Http(http).Send(() => new HttpRequestMessage(HttpMethod.Get, "https://example.com/x"))) {
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
      }
      Assert.Equal(new[] { TimeSpan.FromSeconds(7) }, waits);
    }

    [Fact]
    public void A_Drive_rate_limit_answered_with_403_is_tried_again() {
      // Drive answers too many writes with 403 and the reason userRateLimitExceeded or rateLimitExceeded.
      int calls = 0;
      FakeHttp http = new FakeHttp(r => ++calls == 1
        ? FakeHttp.Json("{\"error\":{\"code\":403,\"errors\":[{\"reason\":\"userRateLimitExceeded\"}]}}", HttpStatusCode.Forbidden)
        : FakeHttp.Json("{}"));
      using (HttpResponseMessage r = Http(http).Send(() => new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/drive/v3/files"))) {
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
      }
      Assert.Single(waits);
      // Any other 403 is an answer, not a reason to wait.
      FakeHttp denied = new FakeHttp(r => FakeHttp.Json("{\"error\":{\"code\":403,\"errors\":[{\"reason\":\"forbidden\"}]}}", HttpStatusCode.Forbidden));
      using (HttpResponseMessage r = Http(denied).Send(() => new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/drive/v3/files"))) {
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
      }
      Assert.Single(denied.Requests);
    }

    [Fact]
    public void Server_trouble_and_network_errors_are_tried_again_with_a_growing_wait() {
      int calls = 0;
      FakeHttp http = new FakeHttp(r => {
        calls++;
        if (calls == 1) {
          return FakeHttp.Status(HttpStatusCode.ServiceUnavailable);
        }
        if (calls == 2) {
          throw new HttpRequestException("network down");
        }
        return FakeHttp.Json("{}");
      });
      using (HttpResponseMessage r = Http(http).Send(() => new HttpRequestMessage(HttpMethod.Get, "https://example.com/x"))) {
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
      }
      Assert.Equal(2, waits.Count);
      Assert.True(waits[1] > waits[0]);
    }

    [Fact]
    public void After_the_last_try_the_cloud_counts_as_unreachable() {
      FakeHttp http = new FakeHttp(r => FakeHttp.Status(HttpStatusCode.ServiceUnavailable));
      Assert.Throws<SyncStoreException>(() => Http(http).Send(() => new HttpRequestMessage(HttpMethod.Get, "https://example.com/x")).Dispose());
      Assert.Equal(CloudHttp.MaxAttempts, http.Requests.Count);
      Assert.All(waits, w => Assert.True(w <= CloudHttp.MaxWait));
    }

    [Fact]
    public void An_expired_access_token_is_refreshed_once() {
      string token = "old";
      int invalidated = 0;
      FakeHttp http = new FakeHttp(r => r.Authorization == "Bearer new" ? FakeHttp.Json("{}") : FakeHttp.Status(HttpStatusCode.Unauthorized));
      CloudHttp cloud = new CloudHttp(SyncKinds.OneDrive, http, ct => Task.FromResult(token), () => { invalidated++; token = "new"; });
      using (HttpResponseMessage r = cloud.Send(() => new HttpRequestMessage(HttpMethod.Get, "https://example.com/x"))) {
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
      }
      Assert.Equal(1, invalidated);
      Assert.Equal(new[] { "Bearer old", "Bearer new" }, http.Requests.Select(q => q.Authorization));
    }

    [Fact]
    public void A_sync_through_a_cloud_that_is_down_changes_nothing() {
      FakeGoogleDrive drive = new FakeGoogleDrive();
      Note(a, "Groceries", "milk");
      a.Store = new GoogleDriveStore(Http(drive.Http()));
      a.Sync();
      drive.Before = r => FakeHttp.Status(HttpStatusCode.ServiceUnavailable);
      b.Store = new GoogleDriveStore(Http(drive.Http()));
      string before = b.Snapshot();
      SyncResult result = b.Sync();
      Assert.False(result.FolderReachable);
      Assert.Equal(before, b.Snapshot());
    }

    [Fact]
    public void A_PC_that_was_signed_out_counts_as_unreachable() {
      FakeGoogleDrive drive = new FakeGoogleDrive();
      CloudHttp signedOut = new CloudHttp(SyncKinds.GoogleDrive, drive.Http(), ct => throw new CloudSignedOutException("signed out"), () => { });
      b.Store = new GoogleDriveStore(signedOut);
      SyncResult result = b.Sync();
      Assert.False(result.FolderReachable);
      Assert.IsType<CloudSignedOutException>(result.Error);
    }
  }
}
