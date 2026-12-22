using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MDSHO.Common {

  /// <summary>What a hotkey button does when its app isn't open.</summary>
  public enum HotkeyWhenClosed {
    /// <summary>Says the app is not open (the default).</summary>
    TellMe = 0,
    /// <summary>Starts the app, waits for its window, then sends the keys.</summary>
    StartIt = 1
  }

  /// <summary>
  /// A hotkey button's settings: the keys (saved text such as "Alt+O"), the app by program name ("scrcpy.exe"), an
  /// optional part of the window title, what to do when the app isn't open, and where the app is on this PC (may be empty).
  /// </summary>
  public sealed record HotkeyButton(string Keys, string AppName, string TitleFilter, HotkeyWhenClosed WhenClosed, string AppPath) {
    /// <summary>A new hotkey: no keys, no app, Tell me.</summary>
    public static HotkeyButton Empty { get; } = new HotkeyButton("", "", "", HotkeyWhenClosed.TellMe, "");
  }

  /// <summary>One key going down or up.</summary>
  public readonly record struct KeyStroke(int Key, bool Up);

  /// <summary>Modifier keys plus one key, to send to an app. Unlike a <see cref="Hotkey"/>, a key alone is fine.</summary>
  public sealed class KeyCombo : IEquatable<KeyCombo> {
    // Keys an app can be sent that the global shortcut can't use: Windows or the keyboard takes them first.
    private static readonly Dictionary<int, string> extraNames = new Dictionary<int, string> {
      [0x1B] = "Esc", [0x2C] = "Print Screen",
      [0xAD] = "Mute", [0xAE] = "Volume Down", [0xAF] = "Volume Up",
      [0xB0] = "Next Track", [0xB1] = "Previous Track", [0xB3] = "Play/Pause"
    };

    private static readonly (HotkeyModifiers Modifier, string Name)[] modifierNames = {
      (HotkeyModifiers.Control, "Ctrl"), (HotkeyModifiers.Shift, "Shift"), (HotkeyModifiers.Alt, "Alt"), (HotkeyModifiers.Win, "Win")
    };

    public KeyCombo(HotkeyModifiers modifiers, int key) {
      Modifiers = modifiers;
      Key = key;
    }

    public HotkeyModifiers Modifiers { get; }
    /// <summary>The Win32 virtual key code.</summary>
    public int Key { get; }

    /// <summary>The saved text: "Ctrl+Shift+F13".</summary>
    public string Text => string.Join("+", Parts());
    /// <summary>For people: "Ctrl + Shift + F13".</summary>
    public string DisplayText => string.Join(" + ", Parts());

    private List<string> Parts() {
      List<string> parts = ModifierNames(Modifiers);
      parts.Add(KeyName(Key) ?? ("Key " + Key));
      return parts;
    }

    private static List<string> ModifierNames(HotkeyModifiers modifiers) {
      return modifierNames.Where(m => (modifiers & m.Modifier) != 0).Select(m => m.Name).ToList();
    }

    /// <summary>The key's name, or null for a modifier or a key that can't be sent.</summary>
    public static string KeyName(int key) {
      return Hotkey.KeyName(key) ?? (extraNames.TryGetValue(key, out string name) ? name : null);
    }

    /// <summary>"Ctrl + Win" for the modifiers alone.</summary>
    public static string ModifiersDisplay(HotkeyModifiers modifiers) {
      return string.Join(" + ", ModifierNames(modifiers));
    }

    /// <summary>Shift, Ctrl, Alt or Win, either side.</summary>
    public static bool IsModifierKey(int key) {
      return key == 0x10 || key == 0x11 || key == 0x12 || key == 0x5B || key == 0x5C || (key >= 0xA0 && key <= 0xA5);
    }

    /// <summary>Reads the saved text. Spaces and case don't matter; anything invalid gives false and null.</summary>
    public static bool TryParse(string text, out KeyCombo combo) {
      combo = null;
      if (string.IsNullOrWhiteSpace(text)) {
        return false;
      }
      string[] parts = text.Split('+');
      HotkeyModifiers modifiers = HotkeyModifiers.None;
      for (int i = 0; i < parts.Length - 1; i++) {
        string name = parts[i].Trim();
        HotkeyModifiers modifier = modifierNames.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)).Modifier;
        if (modifier == HotkeyModifiers.None || (modifiers & modifier) != 0) {
          return false;
        }
        modifiers |= modifier;
      }
      int? key = KeyByName(parts[parts.Length - 1].Trim());
      if (key == null) {
        return false;
      }
      combo = new KeyCombo(modifiers, key.Value);
      return true;
    }

    private static int? KeyByName(string name) {
      if (name.Length == 0) {
        return null;
      }
      for (int key = 1; key <= 0xFE; key++) {
        string keyName = KeyName(key);
        if (keyName != null && string.Equals(keyName, name, StringComparison.OrdinalIgnoreCase)) {
          return key;
        }
      }
      return null;
    }

    public bool Equals(KeyCombo other) => other != null && other.Modifiers == Modifiers && other.Key == Key;
    public override bool Equals(object obj) => Equals(obj as KeyCombo);
    public override int GetHashCode() => ((int)Modifiers << 16) ^ Key;
    public override string ToString() => Text;
  }

  /// <summary>Whether keys can be sent to an app.</summary>
  public enum KeyComboCheck {
    /// <summary>Fine.</summary>
    Ok,
    /// <summary>Sent, but Windows acts on it instead of the app.</summary>
    Warning,
    /// <summary>Windows ignores it when an app sends it: not saved, not sent.</summary>
    Refused
  }

  /// <summary>Keys Windows won't take from an app, and keys it keeps for itself.</summary>
  public static class KeyComboRules {
    private const int VK_TAB = 0x09, VK_ESCAPE = 0x1B, VK_DELETE = 0x2E, VK_L = 0x4C;

    public static KeyComboCheck Check(KeyCombo combo) {
      if (combo == null) {
        return KeyComboCheck.Ok;
      }
      HotkeyModifiers m = combo.Modifiers;
      bool ctrl = (m & HotkeyModifiers.Control) != 0, alt = (m & HotkeyModifiers.Alt) != 0, win = (m & HotkeyModifiers.Win) != 0;
      // Ctrl+Alt+Delete is the secure attention sequence and Win+L locks the PC: Windows ignores both from SendInput.
      if ((ctrl && alt && combo.Key == VK_DELETE) || (win && combo.Key == VK_L)) {
        return KeyComboCheck.Refused;
      }
      // Window switching: Windows acts on these, the app never sees them.
      if (((alt || win) && combo.Key == VK_TAB) || (alt && combo.Key == VK_ESCAPE)) {
        return KeyComboCheck.Warning;
      }
      return KeyComboCheck.Ok;
    }

    /// <summary>A sentence for the edit window, or null when the keys are fine.</summary>
    public static string Explain(KeyCombo combo) {
      switch (Check(combo)) {
        case KeyComboCheck.Refused:
          return "Windows doesn't let apps send " + combo.DisplayText + ".";
        case KeyComboCheck.Warning:
          return combo.DisplayText + " goes to Windows, not to the app: it switches windows.";
        default:
          return null;
      }
    }
  }

  /// <summary>The key strokes of a combination.</summary>
  public static class KeyStrokes {
    private static readonly (HotkeyModifiers Modifier, int Key)[] modifierKeys = {
      (HotkeyModifiers.Control, 0x11), (HotkeyModifiers.Shift, 0x10), (HotkeyModifiers.Alt, 0x12), (HotkeyModifiers.Win, 0x5B)
    };

    /// <summary>Modifiers down (Ctrl, Shift, Alt, Win), the key down and up, then the modifiers up in reverse.</summary>
    public static IReadOnlyList<KeyStroke> For(KeyCombo combo) {
      List<int> held = modifierKeys.Where(m => (combo.Modifiers & m.Modifier) != 0).Select(m => m.Key).ToList();
      List<KeyStroke> strokes = held.Select(k => new KeyStroke(k, false)).ToList();
      strokes.Add(new KeyStroke(combo.Key, false));
      strokes.Add(new KeyStroke(combo.Key, true));
      for (int i = held.Count - 1; i >= 0; i--) {
        strokes.Add(new KeyStroke(held[i], true));
      }
      return strokes;
    }

    /// <summary>
    /// Keys whose scan code needs the extended flag: the arrows and the block above them, Win, Print Screen, Num /, the
    /// right Ctrl and Alt, and the media keys. Without it Windows reads them as the number pad.
    /// </summary>
    public static bool IsExtended(int key) {
      return (key >= 0x21 && key <= 0x28) || key == 0x2C || key == 0x2D || key == 0x2E
        || key == 0x5B || key == 0x5C || key == 0x5D || key == 0x6F || key == 0x90
        || key == 0xA3 || key == 0xA5 || (key >= 0xA6 && key <= 0xB7);
    }
  }

  /// <summary>Apps by program name.</summary>
  public static class AppNames {
    /// <summary>The name to show: the program name without ".exe".</summary>
    public static string Display(string exeName) {
      string name = FromPath(exeName);
      return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
    }

    /// <summary>True when a saved program name and a running program (name or path) are the same app.</summary>
    public static bool Same(string saved, string running) {
      string a = Display(saved), b = Display(running);
      return a.Length > 0 && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The program name of a path: "scrcpy.exe".</summary>
    public static string FromPath(string path) {
      if (string.IsNullOrWhiteSpace(path)) {
        return "";
      }
      try {
        return Path.GetFileName(path.Trim());
      } catch (ArgumentException) {
        return path.Trim();
      }
    }
  }

  /// <summary>A visible top-level window of an app.</summary>
  public sealed record AppWindow(IntPtr Handle, string Title, string ExePath);

  /// <summary>The windows of running apps.</summary>
  public interface IAppWindows {
    /// <summary>The app's windows you can switch to, the one used last first.</summary>
    IReadOnlyList<AppWindow> WindowsOf(string exeName);
    bool IsMinimized(IntPtr window);
    void Restore(IntPtr window);
    void BringToFront(IntPtr window);
    IntPtr Foreground { get; }
  }

  /// <summary>Whether a mouse button or a key is held down now.</summary>
  public interface IKeyboardState {
    bool AnyKeyDown();
  }

  /// <summary>Sends key strokes to the foreground window in one go.</summary>
  public interface IKeyStrokeSender {
    /// <summary>False when Windows took fewer strokes than sent.</summary>
    bool Send(IReadOnlyList<KeyStroke> strokes);
  }

  /// <summary>Starts an app.</summary>
  public interface IAppStarter {
    /// <summary>False when the program isn't there or Windows can't start it.</summary>
    bool Start(string exePath);
  }

  /// <summary>What a hotkey's send did.</summary>
  public enum HotkeyOutcome {
    Sent, NoKeys, Refused, NoApp, NotOpen, NoWindowWithTitle, StartFailed, NoWindowAfterStart, Elevated, NotInFront, KeysHeld, SendFailed, AlreadySending
  }

  /// <summary>The outcome, and the path of the app's program when a window of it was found (else empty).</summary>
  public sealed record HotkeyResult(HotkeyOutcome Outcome, string SeenAppPath);

  /// <summary>
  /// Sends a hotkey button's keys to its app: waits until the mouse button and the keys are let go, finds the app's
  /// window (the title filter picks one, else the one used last), brings it to the front and checks it got there, then
  /// sends all strokes in one call. Anything that isn't right sends nothing.
  /// </summary>
  public sealed class HotkeySender {
    /// <summary>Time for the window to take the keyboard after it comes to the front.</summary>
    public static readonly TimeSpan FocusWait = TimeSpan.FromMilliseconds(100);
    public static readonly TimeSpan ReleasePoll = TimeSpan.FromMilliseconds(50);
    /// <summary>Keys still held after this send nothing (a stuck Ctrl would change what the app gets).</summary>
    public static readonly TimeSpan ReleaseLimit = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan StartPoll = TimeSpan.FromMilliseconds(250);
    /// <summary>How long a started app gets to show its window.</summary>
    public static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(10);

    private readonly IAppWindows windows;
    private readonly IElevationCheck elevation;
    private readonly IKeyboardState keyboard;
    private readonly IKeyStrokeSender keys;
    private readonly IAppStarter starter;
    private readonly IPasteDelay delay;
    private int sending;

    public HotkeySender(IAppWindows windows, IElevationCheck elevation, IKeyboardState keyboard, IKeyStrokeSender keys, IAppStarter starter, IPasteDelay delay) {
      this.windows = windows ?? throw new ArgumentNullException(nameof(windows));
      this.elevation = elevation ?? throw new ArgumentNullException(nameof(elevation));
      this.keyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
      this.keys = keys ?? throw new ArgumentNullException(nameof(keys));
      this.starter = starter ?? throw new ArgumentNullException(nameof(starter));
      this.delay = delay ?? throw new ArgumentNullException(nameof(delay));
    }

    /// <summary>True while a send runs; another one is ignored meanwhile.</summary>
    public bool IsSending => Volatile.Read(ref this.sending) != 0;

    public async Task<HotkeyResult> SendAsync(HotkeyButton button) {
      if (Interlocked.CompareExchange(ref this.sending, 1, 0) != 0) {
        return Result(HotkeyOutcome.AlreadySending);
      }
      try {
        return await SendOnceAsync(button ?? HotkeyButton.Empty);
      } finally {
        Volatile.Write(ref this.sending, 0);
      }
    }

    private async Task<HotkeyResult> SendOnceAsync(HotkeyButton button) {
      if (!KeyCombo.TryParse(button.Keys, out KeyCombo combo)) {
        return Result(HotkeyOutcome.NoKeys);
      }
      if (KeyComboRules.Check(combo) == KeyComboCheck.Refused) {
        return Result(HotkeyOutcome.Refused);
      }
      string app = (button.AppName ?? "").Trim();
      if (app.Length == 0) {
        return Result(HotkeyOutcome.NoApp);
      }
      if (!await WaitForKeysUpAsync()) {
        return Result(HotkeyOutcome.KeysHeld);
      }

      string filter = (button.TitleFilter ?? "").Trim();
      IReadOnlyList<AppWindow> all = this.windows.WindowsOf(app);
      AppWindow window = Pick(all, filter);
      if (window == null) {
        if (all.Count > 0) {
          return Result(HotkeyOutcome.NoWindowWithTitle);
        }
        string path = (button.AppPath ?? "").Trim();
        if (button.WhenClosed != HotkeyWhenClosed.StartIt || path.Length == 0) {
          return Result(HotkeyOutcome.NotOpen);
        }
        if (!this.starter.Start(path)) {
          return Result(HotkeyOutcome.StartFailed);
        }
        int polls = (int)(StartLimit.Ticks / StartPoll.Ticks);
        for (int i = 0; i < polls && window == null; i++) {
          await this.delay.Delay(StartPoll);
          window = Pick(this.windows.WindowsOf(app), filter);
        }
        if (window == null) {
          return Result(HotkeyOutcome.NoWindowAfterStart);
        }
      }

      string seen = window.ExePath ?? "";
      // An app running as administrator ignores keys from MDSHO: say so instead of sending into nothing.
      if (this.elevation.IsBlockedByElevation(window.Handle)) {
        return new HotkeyResult(HotkeyOutcome.Elevated, seen);
      }
      if (this.windows.IsMinimized(window.Handle)) {
        this.windows.Restore(window.Handle);
      }
      this.windows.BringToFront(window.Handle);
      await this.delay.Delay(FocusWait);
      if (this.windows.Foreground != window.Handle) {
        return new HotkeyResult(HotkeyOutcome.NotInFront, seen);
      }
      bool sent = this.keys.Send(KeyStrokes.For(combo));
      return new HotkeyResult(sent ? HotkeyOutcome.Sent : HotkeyOutcome.SendFailed, seen);
    }

    // The first window (the one used last) whose title contains the filter; a blank filter takes any.
    private static AppWindow Pick(IReadOnlyList<AppWindow> found, string filter) {
      return found.FirstOrDefault(w => filter.Length == 0 || (w.Title ?? "").Contains(filter, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> WaitForKeysUpAsync() {
      TimeSpan waited = TimeSpan.Zero;
      while (this.keyboard.AnyKeyDown()) {
        if (waited >= ReleaseLimit) {
          return false;
        }
        await this.delay.Delay(ReleasePoll);
        waited += ReleasePoll;
      }
      return true;
    }

    private static HotkeyResult Result(HotkeyOutcome outcome) => new HotkeyResult(outcome, "");
  }
}
