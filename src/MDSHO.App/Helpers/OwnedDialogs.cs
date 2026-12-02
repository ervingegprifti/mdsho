using System.Linq;
using System.Windows;

namespace MDSHO.Helpers {

  /// <summary>A dialog with something typed in it: how it closes when the window it belongs to goes away.</summary>
  public interface ICloseWithOwner {
    /// <summary>Closes without asking. False when it is asking something already: it closes by itself once that returns.</summary>
    bool CloseWithOwner();
  }

  /// <summary>
  /// Closes the dialogs of a window that is closing. Windows destroys a window's owned windows before the window itself,
  /// and a modal dialog destroyed that way never returns from ShowDialog, so MDSHO would stay disabled with no visible
  /// window. They close through WPF first, the innermost first. (A sync can remove a panel while any dialog is open.)
  /// </summary>
  public static class OwnedDialogs {

    /// <summary>
    /// Closes the dialogs <paramref name="owner"/> owns, directly or through another dialog; a note is no dialog and stays
    /// open without an owner. False when one can't close yet (see <see cref="ICloseWithOwner"/>): close the owner later.
    /// </summary>
    public static bool CloseAll(Window owner) {
      PinnedPanels.ReleaseNotes(owner);
      bool closed = true;
      foreach (Window dialog in owner.OwnedWindows.Cast<Window>().ToList()) {
        bool inner = CloseAll(dialog);
        if (dialog is ICloseWithOwner asks) {
          inner &= asks.CloseWithOwner();
        } else if (inner) {
          dialog.Close();
        }
        closed &= inner;
      }
      return closed;
    }
  }
}
