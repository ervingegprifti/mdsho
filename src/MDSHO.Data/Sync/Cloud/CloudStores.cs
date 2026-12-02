using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MDSHO.Common;

namespace MDSHO.Data {

  /// <summary>
  /// The HTTP calls of a cloud store: the bearer token on each request, one refresh after a 401, and tries again with a
  /// growing wait (or as long as Retry-After says) after a network error, 429 or a 5xx. After the last try the cloud
  /// counts as unreachable (<see cref="SyncStoreException"/>). Sync rounds run in the background, so the calls block.
  /// </summary>
  public sealed class CloudHttp {
    /// <summary>Tries per call.</summary>
    public const int MaxAttempts = 5;
    /// <summary>The longest wait between tries.</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);

    private readonly string kind;
    private readonly HttpClient http;
    private readonly Func<CancellationToken, Task<string>> accessToken;
    private readonly Action invalidate;

    /// <summary>The calls of a cloud kind with its token source; <paramref name="handler"/> null uses the network.</summary>
    public CloudHttp(string kind, HttpMessageHandler handler, Func<CancellationToken, Task<string>> accessToken, Action invalidate) {
      this.kind = kind;
      this.http = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
      this.http.Timeout = TimeSpan.FromSeconds(100);
      this.accessToken = accessToken ?? throw new ArgumentNullException(nameof(accessToken));
      this.invalidate = invalidate ?? (() => { });
    }

    /// <summary>The calls of a cloud kind signed in through its token source.</summary>
    public CloudHttp(string kind, CloudTokenSource tokens, HttpMessageHandler handler = null)
      : this(kind, handler, tokens.AccessTokenAsync, tokens.Invalidate) { }

    /// <summary>Waits between tries (tests record it instead).</summary>
    public Func<TimeSpan, CancellationToken, Task> Wait { get; set; } = Task.Delay;

    /// <summary>The name shown to the user.</summary>
    public string DisplayName => SyncKinds.DisplayName(this.kind);

    /// <summary>Sends a request made by <paramref name="make"/> (made again for each try) and returns the answer.</summary>
    public HttpResponseMessage Send(Func<HttpRequestMessage> make) => SendAsync(make, CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>Sends a request; see the class.</summary>
    public async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> make, CancellationToken cancel) {
      bool refreshed = false;
      int attempt = 0;
      while (true) {
        attempt++;
        string token = await this.accessToken(cancel).ConfigureAwait(false);
        HttpResponseMessage response;
        string method = "";
        string api = "";
        try {
          using (HttpRequestMessage request = make()) {
            method = request.Method.Method;
            api = ApiName(request.RequestUri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            response = await this.http.SendAsync(request, cancel).ConfigureAwait(false);
            // Ensure tells which call failed (its method and API, never its address).
            response.RequestMessage ??= request;
          }
        } catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) && !cancel.IsCancellationRequested) {
          if (attempt >= MaxAttempts) {
            // The type only: a network error's text may name the server.
            AppLog.Information("{Kind}: {Method} to {Api} failed: {Error}", DisplayName, method, api, ex.GetType().Name);
            throw new SyncStoreException("Can't reach " + DisplayName, ex);
          }
          await this.Wait(Backoff(attempt), cancel).ConfigureAwait(false);
          continue;
        }
        if (response.StatusCode == HttpStatusCode.Unauthorized) {
          response.Dispose();
          if (refreshed) {
            AppLog.Information("{Kind}: {Method} to {Api} answered 401 with a new sign-in too", DisplayName, method, api);
            throw new CloudSignedOutException(DisplayName + " did not take this PC's sign-in");
          }
          refreshed = true;
          attempt--;
          this.invalidate();
          continue;
        }
        if (IsRetryable(response.StatusCode) || await IsRateLimitAsync(response, cancel).ConfigureAwait(false)) {
          TimeSpan wait = RetryAfter(response) ?? Backoff(attempt);
          int code = (int)response.StatusCode;
          response.Dispose();
          if (attempt >= MaxAttempts) {
            AppLog.Information("{Kind}: {Method} to {Api} answered {Status} {Tries} times", DisplayName, method, api, code, attempt);
            throw new SyncStoreException(DisplayName + " is busy or down (" + code + ")");
          }
          AppLog.Information("{Kind} answered {Status}; trying again in {Seconds} s", DisplayName, code, wait.TotalSeconds);
          await this.Wait(wait > MaxWait ? MaxWait : wait, cancel).ConfigureAwait(false);
          continue;
        }
        return response;
      }
    }

    private static bool IsRetryable(HttpStatusCode code) {
      int c = (int)code;
      return c == 429 || c == 500 || c == 502 || c == 503 || c == 504;
    }

    // Drive answers too many requests (writes above all) with 403 and the reason userRateLimitExceeded or
    // rateLimitExceeded; any other 403 is a real answer. The body is buffered, so it can still be read after.
    private static async Task<bool> IsRateLimitAsync(HttpResponseMessage response, CancellationToken cancel) {
      if (response.StatusCode != HttpStatusCode.Forbidden || response.Content == null) {
        return false;
      }
      string body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
      return body.Contains("rateLimitExceeded", StringComparison.OrdinalIgnoreCase);
    }

    // 1, 2, 4, 8 ... seconds, at most MaxWait.
    private static TimeSpan Backoff(int attempt) {
      double seconds = Math.Pow(2, attempt - 1);
      return seconds >= MaxWait.TotalSeconds ? MaxWait : TimeSpan.FromSeconds(seconds);
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response) {
      RetryConditionHeaderValue retry = response.Headers.RetryAfter;
      if (retry?.Delta != null) {
        return retry.Delta.Value;
      }
      if (retry?.Date != null) {
        TimeSpan d = retry.Date.Value - DateTimeOffset.UtcNow;
        return d > TimeSpan.Zero ? d : TimeSpan.Zero;
      }
      return null;
    }

    /// <summary>The body of a successful answer as bytes; a failure throws <see cref="SyncStoreException"/>.</summary>
    internal byte[] Bytes(HttpResponseMessage r) {
      Ensure(r);
      return r.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
    }

    /// <summary>The body of a successful answer as JSON.</summary>
    internal JsonDocument Json(HttpResponseMessage r) {
      return JsonDocument.Parse(Bytes(r));
    }

    /// <summary>Throws for anything but success, and logs the call (method, API and status only).</summary>
    internal void Ensure(HttpResponseMessage r) {
      if (!r.IsSuccessStatusCode) {
        AppLog.Information("{Kind}: {Method} to {Api} answered {Status}", DisplayName, r.RequestMessage?.Method.Method ?? "?",
          ApiName(r.RequestMessage?.RequestUri), (int)r.StatusCode);
        throw new SyncStoreException(DisplayName + " answered " + (int)r.StatusCode + " " + r.ReasonPhrase);
      }
    }

    // Which API a call went to, for the log: never the address (it holds file IDs and names).
    internal static string ApiName(Uri uri) {
      string host = uri?.Host ?? "";
      if (host.StartsWith("oauth2.", StringComparison.OrdinalIgnoreCase) || host.StartsWith("login.", StringComparison.OrdinalIgnoreCase)) {
        return "sign-in";
      }
      if (host.EndsWith("googleapis.com", StringComparison.OrdinalIgnoreCase)) {
        return "Drive";
      }
      if (host.EndsWith("graph.microsoft.com", StringComparison.OrdinalIgnoreCase)) {
        return "Graph";
      }
      return "another server";
    }

    /// <summary>The "size" of a listed file in bytes (Drive sends it as text, Graph as a number), or null without one.</summary>
    public static long? Size(JsonElement file) {
      if (!file.TryGetProperty("size", out JsonElement size)) {
        return null;
      }
      string text = size.ValueKind == JsonValueKind.String ? size.GetString() : size.GetRawText();
      return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long bytes) ? bytes : null;
    }

    internal static DateTime Time(JsonElement e, string name) {
      return e.TryGetProperty(name, out JsonElement t) && DateTime.TryParse(t.GetString(), CultureInfo.InvariantCulture,
        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime d) ? d : DateTime.UtcNow;
    }
  }

  /// <summary>
  /// Google Drive through the Drive API v3, with scope drive.file (MDSHO sees only the files it made). A folder
  /// "MDSHO Sync" in My Drive holds sync.json and one subfolder per PC, as in a sync folder. Drive finds files by ID, so
  /// each folder is listed once per round (<see cref="IsReachable"/> starts one) and its files are then read, updated
  /// and deleted by ID, one request each. A new file is made whole, metadata and content, in one multipart upload; the
  /// index is replaced with one content update. <see cref="Devices"/>, <see cref="Version"/> and <see cref="List"/>
  /// always list afresh, so the "anything new?" check sees what other PCs wrote since.
  /// </summary>
  public sealed class GoogleDriveStore : ISyncStore, ISyncAccount, ISyncFileVersions {
    /// <summary>The folder MDSHO makes in My Drive.</summary>
    public const string RootFolderName = "MDSHO Sync";
    private const string Api = "https://www.googleapis.com/drive/v3/files";
    private const string UploadApi = "https://www.googleapis.com/upload/drive/v3/files";
    private const string FolderMime = "application/vnd.google-apps.folder";
    private const string EntryFields = "id,name,mimeType,modifiedTime,version,size";
    private const string Fields = "nextPageToken,files(" + EntryFields + ")";

    private readonly CloudHttp http;
    // Folder IDs by path ("" is the root folder, then "device", "device/items"), kept while MDSHO runs.
    private readonly Dictionary<string, string> folders = new Dictionary<string, string>(StringComparer.Ordinal);
    // This round's listings by folder ID, kept up to date with what this store writes and deletes.
    private readonly Dictionary<string, Listing> listings = new Dictionary<string, Listing>(StringComparer.Ordinal);
    private readonly object gate = new object();

    /// <summary>The store over the Drive calls.</summary>
    public GoogleDriveStore(CloudHttp http) {
      this.http = http ?? throw new ArgumentNullException(nameof(http));
    }

    /// <inheritdoc/>
    public string Kind => SyncKinds.GoogleDrive;

    private static string Quote(string s) => s.Replace("\\", "\\\\").Replace("'", "\\'");

    private sealed record Entry(string Id, string Name, bool IsFolder, DateTime Modified, string Version, long? Size);

    private static Entry EntryOf(JsonElement f) {
      return new Entry(f.GetProperty("id").GetString(), f.GetProperty("name").GetString(),
        f.TryGetProperty("mimeType", out JsonElement m) && m.GetString() == FolderMime, CloudHttp.Time(f, "modifiedTime"),
        f.TryGetProperty("version", out JsonElement v) ? v.ToString() : null,
        CloudHttp.Size(f));
    }

    // A folder's children by name, files and folders apart; when a name repeats the oldest wins (listed by createdTime),
    // so every PC picks the same one.
    private sealed class Listing {
      public readonly Dictionary<string, Entry> Files = new Dictionary<string, Entry>(StringComparer.Ordinal);
      public readonly Dictionary<string, Entry> Folders = new Dictionary<string, Entry>(StringComparer.Ordinal);

      public Listing(IEnumerable<Entry> children) {
        foreach (Entry e in children) {
          (e.IsFolder ? Folders : Files).TryAdd(e.Name, e);
        }
      }
    }

    // Every child of a folder (all pages), optionally only those with a name or only folders.
    private List<Entry> Children(string parentId, string name = null, bool foldersOnly = false) {
      string q = "'" + Quote(parentId) + "' in parents and trashed = false";
      if (name != null) {
        q = "name = '" + Quote(name) + "' and " + q;
      }
      if (foldersOnly) {
        q += " and mimeType = '" + FolderMime + "'";
      }
      List<Entry> all = new List<Entry>();
      string page = null;
      do {
        string url = Api + "?q=" + Uri.EscapeDataString(q) + "&fields=" + Uri.EscapeDataString(Fields) + "&pageSize=1000&spaces=drive&orderBy=createdTime"
          + (page == null ? "" : "&pageToken=" + Uri.EscapeDataString(page));
        using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Get, url)))
        using (JsonDocument doc = this.http.Json(r)) {
          foreach (JsonElement f in doc.RootElement.GetProperty("files").EnumerateArray()) {
            all.Add(EntryOf(f));
          }
          page = doc.RootElement.TryGetProperty("nextPageToken", out JsonElement p) ? p.GetString() : null;
        }
      } while (!string.IsNullOrEmpty(page));
      return all;
    }

    // A folder's listing for this round: listed the first time it is needed, or afresh when asked.
    private Listing ListingOf(string folderId, bool fresh = false) {
      if (!fresh) {
        lock (this.gate) {
          if (this.listings.TryGetValue(folderId, out Listing known)) {
            return known;
          }
        }
      }
      Listing listing = new Listing(Children(folderId));
      lock (this.gate) {
        this.listings[folderId] = listing;
      }
      return listing;
    }

    private Entry Lookup(string folderId, string name, bool folder) {
      Listing listing = ListingOf(folderId);
      lock (this.gate) {
        return (folder ? listing.Folders : listing.Files).TryGetValue(name, out Entry e) ? e : null;
      }
    }

    // Keeps a listing up to date with a file or folder this store made or wrote.
    private void Remember(string folderId, Entry e) {
      lock (this.gate) {
        if (this.listings.TryGetValue(folderId, out Listing listing)) {
          (e.IsFolder ? listing.Folders : listing.Files)[e.Name] = e;
        }
      }
    }

    // The folder is listed again when next needed.
    private void Drop(string folderId) {
      lock (this.gate) {
        this.listings.Remove(folderId);
      }
    }

    // The parent folder of a new file or folder is no longer there (deleted in Drive while MDSHO runs).
    private sealed class ParentGoneException : SyncStoreException {
      public ParentGoneException(string message) : base(message) { }
    }

    private Entry CreateFolder(string parentId, string name) {
      byte[] body = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object> {
        ["name"] = name, ["parents"] = new[] { parentId }, ["mimeType"] = FolderMime
      });
      using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Post, Api + "?fields=" + EntryFields) {
        Content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } }
      })) {
        if (r.StatusCode == HttpStatusCode.NotFound) {
          throw new ParentGoneException(this.http.DisplayName + " no longer has the folder of " + name);
        }
        using (JsonDocument doc = this.http.Json(r)) {
          return EntryOf(doc.RootElement);
        }
      }
    }

    // Makes a file with its content in one multipart upload, so it is never there empty or half written.
    private Entry Create(string parentId, string name, byte[] content) {
      byte[] meta = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object> { ["name"] = name, ["parents"] = new[] { parentId } });
      using (HttpResponseMessage r = this.http.Send(() => {
        MultipartContent body = new MultipartContent("related", "mdsho-" + Guid.NewGuid().ToString("N")) {
          new ByteArrayContent(meta) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "UTF-8" } } },
          new ByteArrayContent(content) { Headers = { ContentType = new MediaTypeHeaderValue("application/octet-stream") } }
        };
        return new HttpRequestMessage(HttpMethod.Post, UploadApi + "?uploadType=multipart&fields=" + EntryFields) { Content = body };
      })) {
        if (r.StatusCode == HttpStatusCode.NotFound) {
          throw new ParentGoneException(this.http.DisplayName + " no longer has the folder of " + name);
        }
        using (JsonDocument doc = this.http.Json(r)) {
          return EntryOf(doc.RootElement);
        }
      }
    }

    // Replaces a file's content in one request; null when the file is gone.
    private Entry Update(string id, byte[] content) {
      using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Patch, UploadApi + "/" + Uri.EscapeDataString(id) + "?uploadType=media&fields=" + EntryFields) {
        Content = new ByteArrayContent(content) { Headers = { ContentType = new MediaTypeHeaderValue("application/octet-stream") } }
      })) {
        if (r.StatusCode == HttpStatusCode.NotFound) {
          return null;
        }
        using (JsonDocument doc = this.http.Json(r)) {
          return EntryOf(doc.RootElement);
        }
      }
    }

    // The ID of a folder path, made when asked; null when it is not there.
    private string Folder(string path, bool create) {
      lock (this.gate) {
        if (this.folders.TryGetValue(path, out string known)) {
          return known;
        }
      }
      string id;
      if (path.Length == 0) {
        // The oldest "MDSHO Sync" folder, so two PCs that made one at the same moment both use the same one.
        id = Children("root", RootFolderName, foldersOnly: true).FirstOrDefault()?.Id;
        if (id == null && create) {
          id = CreateFolder("root", RootFolderName).Id;
        }
      } else {
        int slash = path.LastIndexOf('/');
        string parent = Folder(slash < 0 ? "" : path.Substring(0, slash), create);
        if (parent == null) {
          return null;
        }
        string name = slash < 0 ? path : path.Substring(slash + 1);
        id = Lookup(parent, name, folder: true)?.Id;
        if (id == null && create) {
          Entry made = CreateFolder(parent, name);
          Remember(parent, made);
          lock (this.gate) {
            this.listings[made.Id] = new Listing(Array.Empty<Entry>());
          }
          id = made.Id;
        }
      }
      if (id != null) {
        lock (this.gate) {
          this.folders[path] = id;
        }
      }
      return id;
    }

    private (string Folder, string Name) Split(string device, string path) {
      string full = device == null ? path : device + "/" + path;
      int slash = full.LastIndexOf('/');
      return (slash < 0 ? "" : full.Substring(0, slash), slash < 0 ? full : full.Substring(slash + 1));
    }

    // A file's folder ID (null when the folder is not there) and its entry in this round's listing (null when missing).
    private (string Parent, string Name, Entry File) Locate(string device, string path) {
      (string folder, string name) = Split(device, path);
      string parent = Folder(folder, create: false);
      return (parent, name, parent == null ? null : Lookup(parent, name, folder: false));
    }

    // The content of a file by its ID; null when it is gone.
    private byte[] Download(string id) {
      using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Get, Api + "/" + Uri.EscapeDataString(id) + "?alt=media"))) {
        return r.StatusCode == HttpStatusCode.NotFound ? null : this.http.Bytes(r);
      }
    }

    private byte[] ReadFile(string device, string path) {
      (string parent, string name, Entry e) = Locate(device, path);
      if (e == null) {
        return null;
      }
      byte[] bytes = Download(e.Id);
      if (bytes != null) {
        return bytes;
      }
      // Gone since the folder was listed (another PC deleted it or made it again): list the folder afresh, once.
      Drop(parent);
      Entry again = Lookup(parent, name, folder: false);
      return again == null || again.Id == e.Id ? null : Download(again.Id);
    }

    // Writes a file. The folder IDs are kept while MDSHO runs; when a folder was deleted in Drive meanwhile, they are
    // forgotten and the folders made again, once.
    private void Put(string device, string path, byte[] content) {
      try {
        PutOnce(device, path, content, relisted: false);
      } catch (ParentGoneException ex) {
        AppLog.Information("{Kind}: {Reason}; its folders are found or made again", this.http.DisplayName, ex.Message);
        lock (this.gate) {
          this.folders.Clear();
          this.listings.Clear();
        }
        PutOnce(device, path, content, relisted: false);
      }
    }

    private void PutOnce(string device, string path, byte[] content, bool relisted) {
      (string folder, string name) = Split(device, path);
      string parent = Folder(folder, create: true);
      Entry existing = Lookup(parent, name, folder: false);
      if (existing == null) {
        Remember(parent, Create(parent, name, content));
        return;
      }
      Entry updated = Update(existing.Id, content);
      if (updated != null) {
        Remember(parent, updated);
        return;
      }
      // The file went since the folder was listed: list it afresh and write again, once.
      if (relisted) {
        throw new SyncStoreException(this.http.DisplayName + " no longer has " + name);
      }
      Drop(parent);
      PutOnce(device, path, content, relisted: true);
    }

    /// <summary>The signed-in account (its e-mail address), or "".</summary>
    public string Account() {
      using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/drive/v3/about?fields=user(displayName,emailAddress)")))
      using (JsonDocument doc = this.http.Json(r)) {
        JsonElement user = doc.RootElement.GetProperty("user");
        return user.TryGetProperty("emailAddress", out JsonElement e) ? e.GetString() : user.TryGetProperty("displayName", out JsonElement n) ? n.GetString() : "";
      }
    }

    /// <inheritdoc/>
    /// <remarks>A sync round starts here, so the folders are listed afresh in it.</remarks>
    public bool IsReachable() {
      lock (this.gate) {
        this.listings.Clear();
      }
      return Folder("", create: true) != null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> Devices() {
      Listing root = ListingOf(Folder("", create: true), fresh: true);
      lock (this.gate) {
        return root.Folders.Keys.Where(n => !n.StartsWith(".", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToList();
      }
    }

    /// <inheritdoc/>
    public byte[] ReadRoot(string name) => ReadFile(null, name);

    /// <inheritdoc/>
    public bool CreateRoot(string name, byte[] content) {
      if (Locate(null, name).File != null) {
        return false;
      }
      Put(null, name, content);
      return true;
    }

    /// <inheritdoc/>
    public byte[] Read(string device, string path) => ReadFile(device, path);

    /// <inheritdoc/>
    public string Version(string device, string path) {
      // The folder's metadata, listed afresh (another PC may have written since): Drive raises a version on every change.
      (string folder, string name) = Split(device, path);
      string parent = Folder(folder, create: false);
      if (parent == null) {
        return null;
      }
      Listing listing = ListingOf(parent, fresh: true);
      Entry e;
      lock (this.gate) {
        listing.Files.TryGetValue(name, out e);
      }
      return e == null ? null : e.Version ?? e.Modified.Ticks.ToString(CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public void Write(string device, string path, byte[] content) => Put(device, path, content);

    /// <inheritdoc/>
    public void ReplaceIndex(string device, byte[] content) => Put(device, SyncFolder.IndexName, content);

    /// <inheritdoc/>
    public IReadOnlyList<SyncStoreFile> List(string device, string folder) {
      string id = Folder(device + "/" + folder, create: false);
      if (id == null) {
        return Array.Empty<SyncStoreFile>();
      }
      List<Entry> children = Children(id);
      lock (this.gate) {
        this.listings[id] = new Listing(children);
      }
      return children.Where(e => !e.IsFolder).Select(e => new SyncStoreFile(e.Name, e.Modified, e.Size)).ToList();
    }

    /// <inheritdoc/>
    public void Delete(string device, string path) {
      (string parent, string name, Entry e) = Locate(device, path);
      if (e == null) {
        return;
      }
      using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Delete, Api + "/" + Uri.EscapeDataString(e.Id)))) {
        if (r.StatusCode != HttpStatusCode.NotFound) {
          this.http.Ensure(r);
        }
      }
      lock (this.gate) {
        if (this.listings.TryGetValue(parent, out Listing listing) && listing.Files.TryGetValue(name, out Entry known) && known.Id == e.Id) {
          listing.Files.Remove(name);
        }
      }
    }
  }
  /// <summary>
  /// OneDrive through Microsoft Graph, in MDSHO's app folder (Apps/MDSHO, scope Files.ReadWrite.AppFolder): sync.json and
  /// one subfolder per PC, addressed by path. A PUT writes a file whole in one call, so the index needs no rename, and a
  /// GET reads one. The engine reads a new file before writing it; after a few misses in a folder in one round
  /// (<see cref="IsReachable"/> starts one) the folder is listed, and the next misses there cost no request.
  /// </summary>
  public sealed class OneDriveStore : ISyncStore, ISyncAccount, ISyncFileVersions {
    private const string Base = "https://graph.microsoft.com/v1.0/me/drive/special/approot";
    // Misses in a folder in one round before it is listed: a round that reads only a few missing files lists nothing.
    private const int MissesBeforeListing = 2;
    private readonly CloudHttp http;
    // This round's file names by folder path (listed folders only), kept up to date with what this store writes.
    private readonly Dictionary<string, HashSet<string>> known = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> misses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private readonly object gate = new object();

    /// <summary>The store over the Graph calls.</summary>
    public OneDriveStore(CloudHttp http) {
      this.http = http ?? throw new ArgumentNullException(nameof(http));
    }

    /// <inheritdoc/>
    public string Kind => SyncKinds.OneDrive;

    private static string Item(string device, string path) {
      string full = device == null ? path : device + "/" + path;
      return Base + ":/" + string.Join("/", full.Split('/').Select(Uri.EscapeDataString));
    }

    private byte[] Get(string url) {
      using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Get, url))) {
        return r.StatusCode == HttpStatusCode.NotFound ? null : this.http.Bytes(r);
      }
    }

    private HttpResponseMessage PutContent(string url, byte[] content) {
      return this.http.Send(() => new HttpRequestMessage(HttpMethod.Put, url) {
        Content = new ByteArrayContent(content) { Headers = { ContentType = new MediaTypeHeaderValue("application/octet-stream") } }
      });
    }

    // Every child of a folder (all pages); empty when the folder is not there.
    private List<JsonElement> Children(string url) {
      List<JsonElement> all = new List<JsonElement>();
      string next = url;
      while (next != null) {
        string current = next;
        using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Get, current))) {
          if (r.StatusCode == HttpStatusCode.NotFound) {
            return all;
          }
          using (JsonDocument doc = this.http.Json(r)) {
            all.AddRange(doc.RootElement.GetProperty("value").EnumerateArray().Select(e => e.Clone()));
            next = doc.RootElement.TryGetProperty("@odata.nextLink", out JsonElement n) ? n.GetString() : null;
          }
        }
      }
      return all;
    }

    /// <summary>
    /// The signed-in account, so every PC can be checked for the same account: the email Graph puts on the app folder's
    /// creator, else its name; or "". Read from the app folder, because MDSHO asks only for Files.ReadWrite.AppFolder:
    /// reading the user (/me) would need User.Read, which Graph refuses.
    /// </summary>
    public string Account() {
      using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Get, Base + "?$select=createdBy")))
      using (JsonDocument doc = this.http.Json(r)) {
        if (doc.RootElement.TryGetProperty("createdBy", out JsonElement by) && by.ValueKind == JsonValueKind.Object
          && by.TryGetProperty("user", out JsonElement user) && user.ValueKind == JsonValueKind.Object) {
          foreach (string field in new[] { "email", "displayName" }) {
            if (user.TryGetProperty(field, out JsonElement v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(v.GetString())) {
              return v.GetString();
            }
          }
        }
        return "";
      }
    }

    /// <inheritdoc/>
    /// <remarks>A sync round starts here, so the folders are listed afresh in it.</remarks>
    public bool IsReachable() {
      lock (this.gate) {
        this.known.Clear();
        this.misses.Clear();
      }
      // The first call makes the app folder.
      using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Get, Base + "?$select=id"))) {
        this.http.Ensure(r);
        return true;
      }
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> Devices() {
      return Children(Base + "/children?$select=name,folder&$top=200")
        .Where(e => e.TryGetProperty("folder", out _)).Select(e => e.GetProperty("name").GetString())
        .Where(n => !n.StartsWith(".", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    /// <inheritdoc/>
    public byte[] ReadRoot(string name) => Get(Item(null, name) + ":/content");

    /// <inheritdoc/>
    public bool CreateRoot(string name, byte[] content) {
      using (HttpResponseMessage r = PutContent(Item(null, name) + ":/content?@microsoft.graph.conflictBehavior=fail", content)) {
        if (r.StatusCode == HttpStatusCode.Conflict) {
          return false;
        }
        this.http.Ensure(r);
        return true;
      }
    }

    // A file's folder path and name.
    private static (string Folder, string Name) Split(string device, string path) {
      string full = device == null ? path : device + "/" + path;
      int slash = full.LastIndexOf('/');
      return (slash < 0 ? "" : full.Substring(0, slash), slash < 0 ? full : full.Substring(slash + 1));
    }

    private static string ChildrenUrl(string folder, string select) {
      return (folder.Length == 0 ? Base + "/children" : Item(null, folder) + ":/children") + "?$select=" + select + "&$top=200";
    }

    // Keeps this round's file names of a folder up to date (only for a folder listed this round).
    private void Known(string folder, string name, bool there) {
      lock (this.gate) {
        if (this.known.TryGetValue(folder, out HashSet<string> names)) {
          if (there) {
            names.Add(name);
          } else {
            names.Remove(name);
          }
        }
      }
    }

    /// <inheritdoc/>
    public byte[] Read(string device, string path) {
      (string folder, string name) = Split(device, path);
      bool list;
      lock (this.gate) {
        if (this.known.TryGetValue(folder, out HashSet<string> names) && !names.Contains(name)) {
          return null;
        }
      }
      byte[] bytes = Get(Item(device, path) + ":/content");
      if (bytes != null) {
        return bytes;
      }
      lock (this.gate) {
        if (this.known.TryGetValue(folder, out HashSet<string> names)) {
          names.Remove(name);
          return null;
        }
        this.misses[folder] = (this.misses.TryGetValue(folder, out int count) ? count : 0) + 1;
        list = this.misses[folder] >= MissesBeforeListing;
      }
      if (list) {
        HashSet<string> names = new HashSet<string>(Children(ChildrenUrl(folder, "name,file")).Where(e => e.TryGetProperty("file", out _))
          .Select(e => e.GetProperty("name").GetString()), StringComparer.OrdinalIgnoreCase);
        lock (this.gate) {
          this.known[folder] = names;
        }
      }
      return null;
    }

    /// <inheritdoc/>
    public string Version(string device, string path) {
      // The item's metadata only: its eTag changes on every write.
      byte[] meta = Get(Item(device, path) + "?$select=eTag,lastModifiedDateTime");
      if (meta == null) {
        return null;
      }
      using (JsonDocument doc = JsonDocument.Parse(meta)) {
        JsonElement root = doc.RootElement;
        return root.TryGetProperty("eTag", out JsonElement tag) ? tag.GetString() : CloudHttp.Time(root, "lastModifiedDateTime").Ticks.ToString(CultureInfo.InvariantCulture);
      }
    }

    /// <inheritdoc/>
    public void Write(string device, string path, byte[] content) {
      using (HttpResponseMessage r = PutContent(Item(device, path) + ":/content", content)) {
        this.http.Ensure(r);
      }
      (string folder, string name) = Split(device, path);
      Known(folder, name, there: true);
    }

    /// <inheritdoc/>
    public void ReplaceIndex(string device, byte[] content) => Write(device, SyncFolder.IndexName, content);

    /// <inheritdoc/>
    public IReadOnlyList<SyncStoreFile> List(string device, string folder) {
      string path = device + "/" + folder;
      List<SyncStoreFile> files = Children(ChildrenUrl(path, "name,file,lastModifiedDateTime,size"))
        .Where(e => e.TryGetProperty("file", out _))
        .Select(e => new SyncStoreFile(e.GetProperty("name").GetString(), CloudHttp.Time(e, "lastModifiedDateTime"),
          CloudHttp.Size(e))).ToList();
      lock (this.gate) {
        this.known[path] = new HashSet<string>(files.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
      }
      return files;
    }

    /// <inheritdoc/>
    public void Delete(string device, string path) {
      using (HttpResponseMessage r = this.http.Send(() => new HttpRequestMessage(HttpMethod.Delete, Item(device, path)))) {
        if (r.StatusCode != HttpStatusCode.NotFound) {
          this.http.Ensure(r);
        }
      }
      (string folder, string name) = Split(device, path);
      Known(folder, name, there: false);
    }
  }
}
