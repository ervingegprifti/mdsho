using System;
using MDSHO.Common;

namespace MDSHO.Data {

  /// <summary>
  /// Tells when data was saved: after a write outside a transaction, or when the outermost transaction commits. Sync
  /// listens to it, so it runs when something changed instead of checking on a timer.
  /// </summary>
  public static class DataChanges {
    /// <summary>Raised on the thread that saved. Listeners must be quick and must not throw.</summary>
    public static event Action Saved;

    /// <summary>Drops every listener (tests: a service one test left running must not hear the next test's saves).</summary>
    internal static void ClearListeners() {
      Saved = null;
    }

    internal static void Raise() {
      Action saved = Saved;
      if (saved == null) {
        return;
      }
      foreach (Action listener in saved.GetInvocationList()) {
        try {
          listener();
        } catch (Exception ex) {
          AppLog.Warning(ex, "A data change listener failed");
        }
      }
    }
  }
}
