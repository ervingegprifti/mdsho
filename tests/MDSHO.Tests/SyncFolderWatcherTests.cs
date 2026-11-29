using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using MDSHO.Helpers;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The app's sync folder watcher (a FileSystemWatcher). When the folder goes away (a USB drive unplugged, a network
  /// drive gone, the folder deleted) Windows reports an error: MDSHO keeps running, stops watching and says so with the
  /// folder itself, so sync runs a round and watches again once the folder is back.
  /// </summary>
  public class SyncFolderWatcherTests : IDisposable {
    private readonly string folder = Path.Combine(Path.GetTempPath(), "MDSHO-watch-" + Guid.NewGuid().ToString("N"));
    private readonly SyncFolderWatcher watcher = new SyncFolderWatcher();
    private readonly ConcurrentQueue<string> changed = new ConcurrentQueue<string>();

    public SyncFolderWatcherTests() {
      Directory.CreateDirectory(Path.Combine(folder, "other-pc"));
    }

    public void Dispose() {
      watcher.Stop();
      if (Directory.Exists(folder)) {
        Directory.Delete(folder, true);
      }
    }

    private void WaitFor(Func<bool> done) {
      for (int i = 0; i < 250 && !done(); i++) {
        System.Threading.Thread.Sleep(20);
      }
    }

    [Fact]
    public void A_file_another_PC_writes_is_told() {
      watcher.Watch(folder, path => changed.Enqueue(path));
      Assert.True(watcher.IsWatching);
      string index = Path.Combine(folder, "other-pc", "index.json");
      File.WriteAllText(index, "{}");
      WaitFor(() => changed.Contains(index));
      Assert.Contains(index, changed);
    }

    [Fact]
    public void A_folder_that_goes_away_stops_the_watching_without_a_crash_and_says_so() {
      watcher.Watch(folder, path => changed.Enqueue(path));
      Directory.Delete(folder, true);
      WaitFor(() => !watcher.IsWatching);
      Assert.False(watcher.IsWatching);
      WaitFor(() => changed.Contains(folder));
      Assert.Contains(folder, changed);
    }

    [Fact]
    public void Stop_watches_nothing() {
      watcher.Watch(folder, path => changed.Enqueue(path));
      watcher.Stop();
      Assert.False(watcher.IsWatching);
    }
  }
}
