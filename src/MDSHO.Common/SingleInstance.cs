using System;
using System.Diagnostics;
using System.Threading;

namespace MDSHO.Common {

  /// <summary>
  /// The lock that lets only one MDSHO run (for each user session, database and sync lab profile). An MDSHO that is
  /// closing says so with a named event, so one started meanwhile waits for it instead of saying MDSHO runs already.
  /// Acquire and Dispose must run on the same thread: a mutex belongs to a thread.
  /// </summary>
  public sealed class SingleInstance : IDisposable {
    private static readonly TimeSpan Slice = TimeSpan.FromMilliseconds(100);

    private readonly string closingName;
    private Mutex mutex;
    private bool owned;
    private EventWaitHandle closing;

    /// <summary>The lock with this name.</summary>
    public SingleInstance(string name) {
      this.closingName = name + "-closing";
      this.mutex = new Mutex(false, name);
    }

    /// <summary>True when <see cref="Acquire"/> waited for an MDSHO that was closing.</summary>
    public bool WaitedForClosing { get; private set; }

    /// <summary>
    /// Takes the lock. When another MDSHO has it, false at once, unless that one is closing: then this waits for it, at
    /// most <paramref name="waitForClosing"/>.
    /// </summary>
    public bool Acquire(TimeSpan waitForClosing) {
      Stopwatch watch = Stopwatch.StartNew();
      bool acquired = TryTake(TimeSpan.Zero);
      while (!acquired && OtherIsClosing() && watch.Elapsed < waitForClosing) {
        WaitedForClosing = true;
        acquired = TryTake(Slice);
      }
      // It may have ended between the last try and the look at its event.
      return acquired || TryTake(TimeSpan.Zero);
    }

    private bool TryTake(TimeSpan wait) {
      try {
        this.owned = this.mutex.WaitOne(wait, false);
      } catch (AbandonedMutexException) {
        // The other MDSHO ended without releasing the lock; it is this one's now.
        this.owned = true;
      }
      return this.owned;
    }

    private bool OtherIsClosing() {
      try {
        if (EventWaitHandle.TryOpenExisting(this.closingName, out EventWaitHandle other)) {
          other.Dispose();
          return true;
        }
        return false;
      } catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.IO.IOException) {
        return false;
      }
    }

    /// <summary>This MDSHO is closing: from now on another one that starts waits for it. Windows drops this when it ends.</summary>
    public void TellClosing() {
      this.closing ??= new EventWaitHandle(true, EventResetMode.ManualReset, this.closingName);
    }

    /// <summary>Releases the lock.</summary>
    public void Dispose() {
      if (this.mutex != null) {
        if (this.owned) {
          this.mutex.ReleaseMutex();
          this.owned = false;
        }
        this.mutex.Dispose();
        this.mutex = null;
      }
      this.closing?.Dispose();
      this.closing = null;
    }
  }
}
