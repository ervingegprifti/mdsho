using MDSHO.Common;

namespace MDSHO.ViewModels {

  /// <summary>What MDSHO says when a hotkey can't send its keys: a bold heading, then the text.</summary>
  public sealed class HotkeyMessage {
    /// <summary>The title of the message window.</summary>
    public const string Caption = "MDSHO";
    /// <summary>The bold first line when the send failed in an unexpected way.</summary>
    public const string CouldNotSendText = "MDSHO could not send the keys.";
    /// <summary>The line below <see cref="CouldNotSendText"/>.</summary>
    public const string TryAgainText = "Try again. If it keeps failing, right-click the button and choose Edit hotkey... to check it.";

    /// <summary>The bold first line.</summary>
    public string Heading { get; }
    /// <summary>The text below the heading.</summary>
    public string Text { get; }

    private HotkeyMessage(string heading, string text) {
      Heading = heading;
      Text = text;
    }

    /// <summary>The name in quotes, or "this button" for null (a blurred name).</summary>
    internal static string Named(string name) => name == null ? "this button" : "\"" + name + "\"";

    /// <summary>The message for an outcome, or null when there is nothing to say (sent, or already sending).</summary>
    /// <param name="outcome">What the send did.</param>
    /// <param name="button">The hotkey's settings.</param>
    /// <param name="name">The button's name, or null while it is blurred: the text then says "this button".</param>
    /// <param name="singleClick">True in a panel set to Single click to open: the text says "click".</param>
    public static HotkeyMessage For(HotkeyOutcome outcome, HotkeyButton button, string name, bool singleClick) {
      string app = AppNames.Display(button?.AppName);
      string keys = KeyCombo.TryParse(button?.Keys, out KeyCombo combo) ? combo.DisplayText : "the keys";
      string click = singleClick ? "click" : "double-click";
      string named = Named(name);
      switch (outcome) {
        case HotkeyOutcome.NotOpen:
          return new HotkeyMessage(app + " is not open", "Open " + app + ", then " + click + " " + named + " again.");
        case HotkeyOutcome.NotInFront:
          return new HotkeyMessage("Couldn't bring " + app + " to the front",
            "Windows kept another window in front, so the keys were not sent. " + (singleClick ? "Click" : "Double-click") + " the button again.");
        case HotkeyOutcome.Elevated:
          return new HotkeyMessage("Can't send keys to this app",
            app + " runs as administrator, and Windows doesn't let MDSHO send keys to it. Press " + keys + " in " + app + " yourself.");
        case HotkeyOutcome.NoWindowAfterStart:
          return new HotkeyMessage(app + " didn't open a window",
            "MDSHO started " + app + " but waited " + (int)HotkeySender.StartLimit.TotalSeconds + " seconds for its window. The keys were not sent.");
        case HotkeyOutcome.StartFailed:
          return new HotkeyMessage("Couldn't start " + app,
            "Windows could not start " + button?.AppPath + ". Right-click the button, choose Edit hotkey..., and pick the app again.");
        case HotkeyOutcome.NoWindowWithTitle:
          return new HotkeyMessage("No " + app + " window has that title",
            "No window of " + app + " has \"" + button?.TitleFilter + "\" in its title, so the keys were not sent.");
        case HotkeyOutcome.Refused:
          return new HotkeyMessage("Windows doesn't let apps send " + keys + ".", "Press " + keys + " yourself.");
        case HotkeyOutcome.KeysHeld:
          return new HotkeyMessage("Keys are still held down",
            "Let go of all keys, then " + click + " " + named + " again. The keys were not sent.");
        case HotkeyOutcome.SendFailed:
          return new HotkeyMessage("Couldn't send the keys", "Windows did not take the keys. Try again.");
        case HotkeyOutcome.NoKeys:
          return new HotkeyMessage("No keys to send", "Right-click " + named + ", choose Edit hotkey..., and press the keys to send.");
        case HotkeyOutcome.NoApp:
          return new HotkeyMessage("No app to send the keys to", "Right-click " + named + ", choose Edit hotkey..., and pick the app.");
        default:
          return null;
      }
    }
  }
}
