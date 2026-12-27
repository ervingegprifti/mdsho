using System;
using System.Threading;

namespace MDSHO.Data {

  /// <summary>A round ended because MDSHO is closing (see <see cref="SyncStop"/>).</summary>
  public sealed class SyncStoppedException : Exception {
    /// <summary>Creates the exception.</summary>
    public SyncStoppedException() : base("The sync round was stopped: MDSHO is closing.") { }
  }

  /// <summary>
  /// Lets MDSHO close while a sync round runs. After <see cref="Ask"/> the round reads, saves and sends nothing more: it
  /// ends at its next step. Only while it saves the other PCs' changes here (the data, then the shortcut files) it must
  /// finish first, so MDSHO waits for that with <see cref="WaitSaved"/>. It can end anywhere else, also in the middle of
  /// an upload: the other PCs use nothing before the index that names it is written.
  /// </summary>
  public sealed class SyncStop {
    private readonly object gate = new object();
    private bool asked;
    private bool saving;

    /// <summary>Asks the round to end at its next step.</summary>
    public void Ask() {
      lock (this.gate) {
        this.asked = true;
      }
    }

    /// <summary>Waits while the round saves the other PCs' changes here. False when it still does after the limit.</summary>
    public bool WaitSaved(TimeSpan limit) {
      lock (this.gate) {
        long end = Environment.TickCount64 + (long)limit.TotalMilliseconds;
        while (this.saving) {
          long left = end - Environment.TickCount64;
          if (left <= 0) {
            return false;
          }
          Monitor.Wait(this.gate, TimeSpan.FromMilliseconds(left));
        }
        return true;
      }
    }

    internal void EnterSaving() {
      lock (this.gate) {
        ThrowIfAsked();
        this.saving = true;
      }
    }

    internal void LeaveSaving() {
      lock (this.gate) {
        this.saving = false;
        Monitor.PulseAll(this.gate);
      }
    }

    internal void ThrowIfAsked() {
      lock (this.gate) {
        if (this.asked) {
          throw new SyncStoppedException();
        }
      }
    }
  }
}
