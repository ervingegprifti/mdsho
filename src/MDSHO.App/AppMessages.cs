using System.Windows;
using MDSHO.Common;
using MDSHO.Data;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>
  /// The app's messages, each in the one MDSHO dialog (<see cref="MdshoMessage"/>) with its wording, buttons, default and
  /// answer. Questions, destructive actions and errors get the warning icon; plain results get the info icon.
  /// </summary>
  public static class AppMessages {
    private const string RestoreCaption = "Restore MDSHO data";
    private const string ExitCaption = "Exit MDSHO";
    private const string RestartCaption = "Restart MDSHO";

    /// <summary>A second MDSHO was started.</summary>
    public static void AlreadyRunning() {
      MdshoMessage.Show(null, "MDSHO already running", "MDSHO seems to be running already. Please check the taskbar.", MessageIcon.Info);
    }

    /// <summary>A problem found while opening the data at startup.</summary>
    public static void StartupWarning(string message, string caption) {
      MdshoMessage.Show(null, caption, message, MessageIcon.Warning);
    }

    /// <summary>Yes / No / Cancel with a backup (Enter restores it), OK / Cancel without one (Enter exits, so nothing starts empty by
    /// mistake). The question says what each button does.</summary>
    public static DatabaseRecoveryChoice AskDatabaseRecovery(string question, bool hasBackup) {
      if (hasBackup) {
        MessageResult answer = MdshoMessage.Show(null, DatabaseStartup.RecoveryCaption, question, MessageIcon.Warning, MessageButtons.YesNoCancel, MessageResult.Yes);
        return answer == MessageResult.Yes ? DatabaseRecoveryChoice.RestoreBackup
          : answer == MessageResult.No ? DatabaseRecoveryChoice.StartEmpty : DatabaseRecoveryChoice.Exit;
      }
      MessageResult ok = MdshoMessage.Show(null, DatabaseStartup.RecoveryCaption, question, MessageIcon.Warning, MessageButtons.OKCancel, MessageResult.Cancel);
      return ok == MessageResult.OK ? DatabaseRecoveryChoice.StartEmpty : DatabaseRecoveryChoice.Exit;
    }

    /// <summary>What Start with Windows did.</summary>
    public static void AutoStart(string message) {
      MdshoMessage.Show(null, AutoStartController.MessageTitle, message, MessageIcon.Info);
    }

    /// <summary>Exit MDSHO from the tray: true to exit.</summary>
    public static bool ConfirmExit() {
      return MdshoMessage.Show(null, ExitCaption, "Are you sure you want to exit MDSHO?", MessageIcon.Warning, MessageButtons.YesNo, MessageResult.No) == MessageResult.Yes;
    }

    /// <summary>Exit while notes could not be saved: true to exit anyway.</summary>
    public static bool ConfirmExitOverUnsavedNotes(string question) {
      return MdshoMessage.Show(null, ExitCaption, question, MessageIcon.Warning, MessageButtons.YesNo, MessageResult.No) == MessageResult.Yes;
    }

    /// <summary>Restart MDSHO from the tray or a panel's title menu: true to restart.</summary>
    public static bool ConfirmRestart() {
      return MdshoMessage.Show(null, RestartCaption, "Are you sure you want to restart MDSHO?", MessageIcon.Warning, MessageButtons.YesNo, MessageResult.No) == MessageResult.Yes;
    }

    /// <summary>Restart while notes could not be saved: true to restart anyway.</summary>
    public static bool ConfirmRestartOverUnsavedNotes(string question) {
      return MdshoMessage.Show(null, RestartCaption, question, MessageIcon.Warning, MessageButtons.YesNo, MessageResult.No) == MessageResult.Yes;
    }

    /// <summary>A picture pasted in a note did not go in, and why.</summary>
    public static void ImageNotPasted(Window owner, string message) {
      MdshoMessage.Show(owner, "Paste picture", message, MessageIcon.Info);
    }

    /// <summary>A link in a note could not be opened. The address stays out of it: it is the note's own text.</summary>
    public static void LinkNotOpened(Window owner) {
      MdshoMessage.Show(owner, "Open link", "This link could not be opened. Check that Windows has a default browser.", MessageIcon.Info);
    }

    /// <summary>Export data finished.</summary>
    public static void ExportDone(string message) {
      MdshoMessage.Show(null, "Export MDSHO data", message, MessageIcon.Info);
    }

    /// <summary>Restore asks once: Yes replaces this PC's data (No is the default).</summary>
    public static bool ConfirmRestore(Window owner, string question) {
      return MdshoMessage.Show(owner, RestoreCaption, question, MessageIcon.Warning, MessageButtons.YesNo, MessageResult.No) == MessageResult.Yes;
    }

    /// <summary>Restore while notes could not be saved: true to restore anyway.</summary>
    public static bool ConfirmRestoreOverUnsavedNotes(Window owner, string unsavedNotes) {
      string question = unsavedNotes + "\n\nRestore anyway? What you typed in them since the last save will be lost.";
      return MdshoMessage.Show(owner, RestoreCaption, question, MessageIcon.Warning, MessageButtons.YesNo, MessageResult.No) == MessageResult.Yes;
    }

    /// <summary>Restore finished (MDSHO restarts next).</summary>
    public static void RestoreDone(Window owner, string message) {
      MdshoMessage.Show(owner, RestoreCaption, message, MessageIcon.Info);
    }

    /// <summary>
    /// Delete window asks twice, with the panel's icon set; true only after Yes both times. The last warning puts No first,
    /// so a second click in the same place doesn't delete.
    /// </summary>
    public static bool ConfirmDeletePanel(Window owner, bool solidIcons) {
      if (MdshoMessage.Show(owner, "Delete window confirmation", "This window and all its shortcuts will be deleted. Do you want to delete this window?",
          MessageIcon.Warning, MessageButtons.YesNo, MessageResult.No, solidIcons) != MessageResult.Yes) {
        return false;
      }
      return MdshoMessage.Show(owner, "Delete window warning", "One last warning. Do you want to delete this window? All its shortcuts will be gone.",
        MessageIcon.Warning, MessageButtons.NoYes, MessageResult.No, solidIcons) == MessageResult.Yes;
    }

    /// <summary>Virtual files (from a zip or a phone) were dropped on a panel: with the panel's icon set.</summary>
    public static void VirtualFilesDropped(bool solidIcons) {
      string message = "To create this kind of shortcut please do:\n";
      message += "1. Drag to create a desktop shortcut first,\n";
      message += "2. Drag the shortcut from desktop to MDSHO";
      MdshoMessage.Show(null, "Information", message, MessageIcon.Info, MessageButtons.OK, MessageResult.None, solidIcons);
    }
  }
}
