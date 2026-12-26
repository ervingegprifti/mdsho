using System;
using System.Windows;
using System.Windows.Threading;
using MDSHO.Common;

namespace MDSHO {

  /// <summary>Tells the user about typing that could not be saved because its window had to close, and offers to copy it.</summary>
  public static class UnsavedText {

    /// <summary>The line below the heading.</summary>
    public const string Hint = "Use Copy text to keep what you typed.";

    /// <summary>Shows the message: (title, heading, text to copy, solid icons). Tests replace it.</summary>
    public static Action<string, string, string, bool> Show { get; set; } = ShowMessage;

    /// <summary>Shows the message once the windows that close have closed.</summary>
    public static void Tell(string title, string heading, string text, bool solidIcons) => Show(title, heading, text, solidIcons);

    private static void ShowMessage(string title, string heading, string text, bool solidIcons) {
      Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => {
        try {
          MessageWindow window = new MessageWindow(title, heading, Hint, MessageIcon.Warning, MessageButtons.OK, MessageResult.OK, solidIcons);
          window.AddExtraButton("ButtonCopyText", "Copy text", () => Copy(text));
          MdshoMessage.Place(window, null);
          MdshoMessage.ShowWindow(window);
        } catch (Exception ex) {
          ErrorDialog.ShowDialog(ex);
        }
      }));
    }

    private static void Copy(string text) {
      try {
        ErrorWindow.CopyText(text);
      } catch (Exception ex) {
        ErrorDialog.ShowDialog("The text could not be copied.", ex);
      }
    }
  }
}
