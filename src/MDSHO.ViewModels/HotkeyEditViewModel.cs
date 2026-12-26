using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using MDSHO.Common;

namespace MDSHO.ViewModels {

  /// <summary>An app running now, for the app list of the Edit hotkey window.</summary>
  public sealed record RunningApp(string ExePath, int Windows) {
    /// <summary>The program name, such as "scrcpy.exe".</summary>
    public string ExeName => AppNames.FromPath(this.ExePath);
    /// <summary>The name shown, such as "scrcpy".</summary>
    public string Name => AppNames.Display(this.ExeName);
  }

  /// <summary>A key of the Other keys menu: one that Windows or MDSHO takes before the keys box sees it.</summary>
  public sealed record OtherKey(string Label, int Key);

  /// <summary>
  /// The Edit hotkey window: the name (in the title), the keys, the app (required), an optional part of the window
  /// title and what to do when the app isn't open. Nothing is written to the button until <see cref="Save"/>.
  /// </summary>
  public sealed class HotkeyEditViewModel : ObservableObject {
    /// <summary>The keys box without keys.</summary>
    public const string NoKeysText = "Click here, then press the keys";
    /// <summary>The keys box while it waits for the keys.</summary>
    public const string RecordingText = "Press the keys…";
    /// <summary>The note under the keys box when the keys need no warning.</summary>
    public const string KeysHint = "Click the box and press the keys. Backspace clears them, Esc cancels.";

    private const int VK_BACK = 0x08, VK_ESCAPE = 0x1B;
    private static readonly IconGlyphs fallbackIcons = new IconGlyphs(true);

    /// <summary>The keys Windows or MDSHO takes before the box sees them. F13 to F24 go in their own submenu.</summary>
    public static IReadOnlyList<OtherKey> OtherKeys { get; } = BuildOtherKeys();

    private static IReadOnlyList<OtherKey> BuildOtherKeys() {
      List<int> keys = new List<int> { 0x2C, 0x13, 0x1B };
      for (int f = 13; f <= 24; f++) {
        keys.Add(0x6F + f);
      }
      keys.AddRange(new[] { 0xB3, 0xB0, 0xB1, 0xAF, 0xAE, 0xAD });
      return keys.Select(k => new OtherKey(KeyCombo.KeyName(k), k)).ToList();
    }

    private readonly ShortcutViewModel shortcut;
    private readonly (string Name, HotkeyButton Button) opened;
    private string name;
    private HotkeyModifiers modifiers;
    private int? key;
    private bool isRecording;
    private string appName;
    private string appPath;
    private string titleFilter;
    private HotkeyWhenClosed whenClosed;
    private bool isTesting;

    /// <summary>Loads the hotkey into the window.</summary>
    /// <param name="shortcut">The hotkey button.</param>
    /// <param name="isNew">True when it was just made.</param>
    /// <param name="runningApps">The apps with a window now, for the app list.</param>
    public HotkeyEditViewModel(ShortcutViewModel shortcut, bool isNew, IReadOnlyList<RunningApp> runningApps) {
      this.shortcut = shortcut ?? throw new ArgumentNullException(nameof(shortcut));
      this.IsNew = isNew;
      this.RunningApps = (runningApps ?? Array.Empty<RunningApp>()).ToList();
      HotkeyButton saved = shortcut.Hotkey ?? HotkeyButton.Empty;
      this.name = shortcut.Name ?? "";
      if (KeyCombo.TryParse(saved.Keys, out KeyCombo combo)) {
        this.modifiers = combo.Modifiers;
        this.key = combo.Key;
      }
      this.appName = saved.AppName ?? "";
      this.appPath = saved.AppPath ?? "";
      this.titleFilter = saved.TitleFilter ?? "";
      this.whenClosed = saved.WhenClosed;
      this.opened = (this.name, Current());
    }

    /// <summary>True when the hotkey was just made.</summary>
    public bool IsNew { get; }
    /// <summary>The apps with a window now.</summary>
    public IReadOnlyList<RunningApp> RunningApps { get; }
    /// <summary>The icon set of the button's panel.</summary>
    public IconGlyphs Icons => this.shortcut.OwningPanel?.Appearance?.Icons ?? fallbackIcons;

    /// <summary>The button's name, shown and renamed in the window's title.</summary>
    public string Name {
      get { return this.name; }
      set { SetProperty(ref this.name, value ?? ""); }
    }

    // ---- Keys ----

    /// <summary>The keys; null while there are none (or only Win from Other keys).</summary>
    public KeyCombo Keys => this.key == null ? null : new KeyCombo(this.modifiers, this.key.Value);
    /// <summary>True when Win is part of the keys.</summary>
    public bool HasWin => (this.modifiers & HotkeyModifiers.Win) != 0;
    /// <summary>True while the box waits for the keys.</summary>
    public bool IsRecording => this.isRecording;
    /// <summary>What the keys box shows.</summary>
    public string KeysText {
      get {
        if (this.isRecording) { return RecordingText; }
        if (this.Keys != null) { return this.Keys.DisplayText; }
        if (this.modifiers != HotkeyModifiers.None) {
          return KeyCombo.ModifiersDisplay(this.modifiers) + " + …";
        }
        return NoKeysText;
      }
    }
    /// <summary>The note under the keys box: why the keys can't be sent or go to Windows, else how the box works.</summary>
    public string KeysNote => (this.Keys == null ? null : KeyComboRules.Explain(this.Keys)) ?? KeysHint;
    /// <summary>True when the note says the keys can't be sent (shown in red).</summary>
    public bool KeysNoteIsError => this.Keys != null && KeyComboRules.Check(this.Keys) == KeyComboCheck.Refused;

    /// <summary>The box waits for the keys.</summary>
    public void StartRecording() {
      if (!this.isRecording) {
        this.isRecording = true;
        RefreshKeys();
      }
    }

    /// <summary>Stops waiting without a change.</summary>
    public void CancelRecording() {
      if (this.isRecording) {
        this.isRecording = false;
        RefreshKeys();
      }
    }

    /// <summary>A key pressed in the box. True when the box used it.</summary>
    public bool KeyPressed(HotkeyModifiers pressedModifiers, int pressedKey) {
      if (!this.isRecording) {
        return false;
      }
      if (pressedModifiers == HotkeyModifiers.None && pressedKey == VK_ESCAPE) {
        CancelRecording();
        return true;
      }
      if (pressedModifiers == HotkeyModifiers.None && pressedKey == VK_BACK) {
        this.modifiers = HotkeyModifiers.None;
        this.key = null;
        this.isRecording = false;
        RefreshKeys();
        return true;
      }
      if (KeyCombo.IsModifierKey(pressedKey) || KeyCombo.KeyName(pressedKey) == null) {
        // Keep waiting for a key that can be sent.
        return true;
      }
      this.modifiers = pressedModifiers;
      this.key = pressedKey;
      this.isRecording = false;
      RefreshKeys();
      return true;
    }

    /// <summary>A key of the Other keys menu: it replaces the key and keeps the modifiers.</summary>
    public void UseOtherKey(int otherKey) {
      this.isRecording = false;
      this.key = otherKey;
      RefreshKeys();
    }

    /// <summary>Adds Win to the keys, or takes it away.</summary>
    public void ToggleWin() {
      this.isRecording = false;
      this.modifiers ^= HotkeyModifiers.Win;
      RefreshKeys();
    }

    private void RefreshKeys() {
      OnPropertyChanged(nameof(this.Keys));
      OnPropertyChanged(nameof(this.HasWin));
      OnPropertyChanged(nameof(this.IsRecording));
      OnPropertyChanged(nameof(this.KeysText));
      OnPropertyChanged(nameof(this.KeysNote));
      OnPropertyChanged(nameof(this.KeysNoteIsError));
      OnPropertyChanged(nameof(this.CanSave));
    }

    // ---- App ----

    /// <summary>The app by program name, such as "scrcpy.exe"; empty until one is picked.</summary>
    public string AppName => this.appName;
    /// <summary>Where the app's program is on this PC; may be empty.</summary>
    public string AppPath => this.appPath;
    /// <summary>The app's name as shown, such as "scrcpy".</summary>
    public string AppDisplay => AppNames.Display(this.appName);
    /// <summary>"scrcpy is open now (2 windows)." when the app runs now; else empty.</summary>
    public string AppStatus {
      get {
        if (this.appName.Length == 0) {
          return "";
        }
        RunningApp running = this.RunningApps.FirstOrDefault(a => AppNames.Same(this.appName, a.ExePath));
        if (running == null) {
          return "";
        }
        return this.AppDisplay + " is open now (" + running.Windows + (running.Windows == 1 ? " window)." : " windows).");
      }
    }

    /// <summary>Picks a running app.</summary>
    public void ChooseApp(RunningApp app) {
      if (app != null) {
        SetApp(app.ExeName, app.ExePath);
      }
    }

    /// <summary>Picks an app's program file (Browse).</summary>
    public void ChooseAppFile(string path) {
      if (!string.IsNullOrWhiteSpace(path)) {
        SetApp(AppNames.FromPath(path), path);
      }
    }

    private void SetApp(string exeName, string path) {
      this.appName = exeName ?? "";
      this.appPath = path ?? "";
      OnPropertyChanged(nameof(this.AppName));
      OnPropertyChanged(nameof(this.AppPath));
      OnPropertyChanged(nameof(this.AppDisplay));
      OnPropertyChanged(nameof(this.AppStatus));
      OnPropertyChanged(nameof(this.CanSave));
    }

    /// <summary>A part of the title of the window to send to; empty = the app's most recent window.</summary>
    public string TitleFilter {
      get { return this.titleFilter; }
      set { SetProperty(ref this.titleFilter, value ?? ""); }
    }

    /// <summary>If the app isn't open: say so (the default).</summary>
    public bool TellMeWhenClosed {
      get { return this.whenClosed == HotkeyWhenClosed.TellMe; }
      set { if (value) { SetWhenClosed(HotkeyWhenClosed.TellMe); } }
    }

    /// <summary>If the app isn't open: start it, wait for its window, then send.</summary>
    public bool StartItWhenClosed {
      get { return this.whenClosed == HotkeyWhenClosed.StartIt; }
      set { SetWhenClosed(value ? HotkeyWhenClosed.StartIt : HotkeyWhenClosed.TellMe); }
    }

    private void SetWhenClosed(HotkeyWhenClosed value) {
      if (this.whenClosed != value) {
        this.whenClosed = value;
        OnPropertyChanged(nameof(this.TellMeWhenClosed));
        OnPropertyChanged(nameof(this.StartItWhenClosed));
      }
    }

    // ---- Save and Test ----

    /// <summary>True when there are keys Windows takes from an app and an app to send them to.</summary>
    public bool CanSave => this.Keys != null && KeyComboRules.Check(this.Keys) != KeyComboCheck.Refused && this.appName.Length > 0;

    /// <summary>What the window shows now, as the button's settings.</summary>
    public HotkeyButton Current() {
      return new HotkeyButton(this.Keys?.Text ?? "", this.appName, this.titleFilter, this.whenClosed, this.appPath);
    }

    /// <summary>The hotkey button this window edits.</summary>
    public ShortcutViewModel Shortcut => this.shortcut;

    /// <summary>True when something was changed since the window opened.</summary>
    public bool HasChanges => this.opened != (this.name, Current());

    /// <summary>The settings as text, for Copy text when the changes can't be saved.</summary>
    public string AsText {
      get {
        List<string> lines = new List<string> { "Keys: " + (this.Keys?.DisplayText ?? ""), "App: " + this.appName };
        if (this.appPath.Length > 0) { lines.Add("Path: " + this.appPath); }
        if (this.titleFilter.Length > 0) { lines.Add("Window title contains: " + this.titleFilter); }
        lines.Add("If the app isn't open: " + (this.whenClosed == HotkeyWhenClosed.StartIt ? "Start it" : "Tell me"));
        return string.Join(Environment.NewLine, lines);
      }
    }

    /// <summary>Writes the name and the settings to the button. False (nothing written) while it can't be saved.</summary>
    public bool Save() {
      if (!this.CanSave) {
        return false;
      }
      if (!string.IsNullOrWhiteSpace(this.name) && this.name != this.shortcut.Name) {
        this.shortcut.Name = this.name;
      }
      this.shortcut.SaveHotkey(Current());
      return true;
    }

    /// <summary>True while Test waits or sends.</summary>
    public bool IsTesting {
      get { return this.isTesting; }
      private set { SetProperty(ref this.isTesting, value); }
    }

    /// <summary>
    /// Sends what the window shows (not saved) and says how it went. No countdown: the sender waits until the mouse
    /// button and any keys are let go, then brings the app to the front itself.
    /// </summary>
    public async Task TestAsync() {
      if (!this.CanSave || this.isTesting) {
        return;
      }
      HotkeyButton current = Current();
      this.IsTesting = true;
      try {
        HotkeyResult result = await ShortcutViewModel.SendHotkey(current);
        HotkeyMessage message = HotkeyMessage.For(result.Outcome, current, this.shortcut.IsNameBlurred ? null : this.name, false);
        if (message != null) {
          using (this.shortcut.PanelIcons()) {
            Dialogs.ShowInfo(HotkeyMessage.Caption, message.Heading, message.Text);
          }
        }
      } catch (Exception ex) {
        AppLog.Warning(ex, "A hotkey test could not send its keys");
        using (this.shortcut.PanelIcons()) {
          Dialogs.ShowError(this.shortcut.IsNameBlurred ? ShortcutViewModel.BlurredCaption : this.name, HotkeyMessage.CouldNotSendText, HotkeyMessage.TryAgainText);
        }
      } finally {
        this.IsTesting = false;
      }
    }
  }
}
