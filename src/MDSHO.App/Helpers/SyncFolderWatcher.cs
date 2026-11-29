using System;
using System.IO;

namespace MDSHO.Helpers {

  /// <summary>
  /// Watches the sync folder with a FileSystemWatcher and tells each changed path (on a background thread). When Windows
  /// drops events (too many at once) it tells every PC's index, so sync runs a round to be sure.
  /// </summary>
  public sealed class SyncFolderWatcher : ViewModels.ISyncFolderWatcher {
    private FileSystemWatcher watcher;

    public void Watch(string folder, Action<string> changed) {
      Stop();
      FileSystemWatcher w = new FileSystemWatcher(folder) {
        IncludeSubdirectories = true,
        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        InternalBufferSize = 64 * 1024
      };
      w.Changed += (s, e) => changed(e.FullPath);
      w.Created += (s, e) => changed(e.FullPath);
      w.Deleted += (s, e) => changed(e.FullPath);
      w.Renamed += (s, e) => changed(e.FullPath);
      w.Error += (s, e) => {
        Common.AppLog.Warning(e.GetException(), "The sync folder watcher missed changes");
        foreach (string device in Directory.GetDirectories(folder)) {
          changed(Path.Combine(device, Data.SyncFolder.IndexName));
        }
      };
      w.EnableRaisingEvents = true;
      this.watcher = w;
    }

    public void Stop() {
      this.watcher?.Dispose();
      this.watcher = null;
    }
  }
}
