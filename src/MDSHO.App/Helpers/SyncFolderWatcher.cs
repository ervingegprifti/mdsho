using System;
using System.IO;

namespace MDSHO.Helpers {

  /// <summary>
  /// Watches the sync folder with a FileSystemWatcher and tells each changed path (on a background thread). When Windows
  /// drops events (too many at once) it tells every PC's index, so sync runs a round to be sure. When the folder goes away
  /// (a drive unplugged, a network drive gone, the folder deleted) it stops watching and tells the folder itself: sync
  /// then runs a round and watches again once the folder is back. Nothing here ever throws on Windows' thread (that
  /// would end MDSHO).
  /// </summary>
  public sealed class SyncFolderWatcher : ViewModels.ISyncFolderWatcher {
    private readonly object gate = new object();
    private FileSystemWatcher watcher;

    public bool IsWatching {
      get {
        lock (this.gate) {
          return this.watcher != null;
        }
      }
    }

    public void Watch(string folder, Action<string> changed) {
      Stop();
      FileSystemWatcher w = new FileSystemWatcher(folder) {
        IncludeSubdirectories = true,
        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        InternalBufferSize = 64 * 1024
      };
      Action<string> tell = path => {
        try {
          changed(path);
        } catch (Exception ex) {
          Common.AppLog.Warning(ex, "A change in the sync folder could not be told");
        }
      };
      w.Changed += (s, e) => tell(e.FullPath);
      w.Created += (s, e) => tell(e.FullPath);
      w.Deleted += (s, e) => tell(e.FullPath);
      w.Renamed += (s, e) => tell(e.FullPath);
      w.Error += (s, e) => {
        try {
          Common.AppLog.Warning(e.GetException(), "The sync folder watcher missed changes");
          if (e.GetException() is InternalBufferOverflowException && Directory.Exists(folder)) {
            foreach (string device in Directory.GetDirectories(folder)) {
              tell(Path.Combine(device, Data.SyncFolder.IndexName));
            }
            return;
          }
          // Windows stopped watching (the folder went away or can't be read): stop cleanly and say so.
          Lost(w);
          tell(folder);
        } catch (Exception ex) {
          Common.AppLog.Warning(ex, "The sync folder watcher could not handle an error");
          Lost(w);
          tell(folder);
        }
      };
      w.EnableRaisingEvents = true;
      lock (this.gate) {
        this.watcher = w;
      }
    }

    // Drops a watcher Windows stopped, unless another one took its place meanwhile.
    private void Lost(FileSystemWatcher w) {
      lock (this.gate) {
        if (ReferenceEquals(this.watcher, w)) {
          this.watcher = null;
        }
      }
      try {
        w.Dispose();
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "The sync folder watcher could not be closed");
      }
    }

    public void Stop() {
      FileSystemWatcher w;
      lock (this.gate) {
        w = this.watcher;
        this.watcher = null;
      }
      w?.Dispose();
    }
  }
}
