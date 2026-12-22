using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MDSHO.Common;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Hotkey buttons (2.3.0): the keys (<see cref="KeyCombo"/>), the keys Windows won't take or keeps for itself
  /// (<see cref="KeyComboRules"/>), and the send itself (<see cref="HotkeySender"/>) with fake Windows parts: wait for held
  /// keys, find the app's window, refuse an elevated one, bring it to the front, check it is in front, then one send.
  /// </summary>
  public class KeyComboTests {
    private const int VK_O = 0x4F;

    [Theory]
    [InlineData("Alt+O", HotkeyModifiers.Alt, 0x4F, "Alt + O")]
    [InlineData("Ctrl+Shift+F13", HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x7C, "Ctrl + Shift + F13")]
    [InlineData("Win+Print Screen", HotkeyModifiers.Win, 0x2C, "Win + Print Screen")]
    [InlineData("Play/Pause", HotkeyModifiers.None, 0xB3, "Play/Pause")]
    [InlineData("Volume Up", HotkeyModifiers.None, 0xAF, "Volume Up")]
    [InlineData("Volume Down", HotkeyModifiers.None, 0xAE, "Volume Down")]
    [InlineData("Mute", HotkeyModifiers.None, 0xAD, "Mute")]
    [InlineData("Next Track", HotkeyModifiers.None, 0xB0, "Next Track")]
    [InlineData("Previous Track", HotkeyModifiers.None, 0xB1, "Previous Track")]
    [InlineData("Alt+Esc", HotkeyModifiers.Alt, 0x1B, "Alt + Esc")]
    [InlineData("F24", HotkeyModifiers.None, 0x87, "F24")]
    [InlineData("Pause", HotkeyModifiers.None, 0x13, "Pause")]
    public void Keys_are_saved_as_text_and_read_back(string text, HotkeyModifiers modifiers, int key, string display) {
      Assert.True(KeyCombo.TryParse(text, out KeyCombo combo));
      Assert.Equal(modifiers, combo.Modifiers);
      Assert.Equal(key, combo.Key);
      Assert.Equal(text, combo.Text);
      Assert.Equal(display, combo.DisplayText);
      Assert.Equal(combo, new KeyCombo(modifiers, key));
    }

    [Theory]
    [InlineData("alt+o")]
    [InlineData(" Alt + O ")]
    public void Reading_ignores_case_and_spaces(string text) {
      Assert.True(KeyCombo.TryParse(text, out KeyCombo combo));
      Assert.Equal(new KeyCombo(HotkeyModifiers.Alt, VK_O), combo);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Alt")]
    [InlineData("Alt+")]
    [InlineData("Alt+Alt+O")]
    [InlineData("Hyper+O")]
    [InlineData("Alt+O+P")]
    [InlineData("Off")]
    public void Anything_else_is_no_keys(string text) {
      Assert.False(KeyCombo.TryParse(text, out KeyCombo combo));
      Assert.Null(combo);
    }

    [Fact]
    public void A_key_alone_is_fine_and_the_order_of_modifiers_is_ctrl_shift_alt_win() {
      Assert.Equal("O", new KeyCombo(HotkeyModifiers.None, VK_O).Text);
      Assert.Equal("Ctrl+Shift+Alt+Win+O", new KeyCombo(HotkeyModifiers.Win | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Control, VK_O).Text);
    }

    [Theory]
    [InlineData(0x10)]
    [InlineData(0x11)]
    [InlineData(0x12)]
    [InlineData(0x5B)]
    [InlineData(0x5C)]
    [InlineData(0xA0)]
    [InlineData(0xA5)]
    public void Modifier_keys_are_never_the_key(int key) {
      Assert.True(KeyCombo.IsModifierKey(key));
      Assert.Null(KeyCombo.KeyName(key));
    }

    [Fact]
    public void The_keys_go_down_modifiers_first_and_come_up_in_reverse() {
      KeyCombo combo = new KeyCombo(HotkeyModifiers.Control | HotkeyModifiers.Alt, VK_O);
      Assert.Equal(new[] {
        new KeyStroke(0x11, false), new KeyStroke(0x12, false), new KeyStroke(VK_O, false),
        new KeyStroke(VK_O, true), new KeyStroke(0x12, true), new KeyStroke(0x11, true)
      }, KeyStrokes.For(combo));
      Assert.Equal(new[] { new KeyStroke(0x5B, false), new KeyStroke(0x2C, false), new KeyStroke(0x2C, true), new KeyStroke(0x5B, true) },
        KeyStrokes.For(new KeyCombo(HotkeyModifiers.Win, 0x2C)));
    }

    [Theory]
    [InlineData(0x25, true)]
    [InlineData(0x2E, true)]
    [InlineData(0x5B, true)]
    [InlineData(0xB3, true)]
    [InlineData(0xAF, true)]
    [InlineData(0x2C, true)]
    [InlineData(0x4F, false)]
    [InlineData(0x12, false)]
    [InlineData(0x70, false)]
    public void Arrows_navigation_win_and_media_keys_are_extended_keys(int key, bool extended) {
      Assert.Equal(extended, KeyStrokes.IsExtended(key));
    }

    [Theory]
    [InlineData("Ctrl+Alt+Delete")]
    [InlineData("Ctrl+Shift+Alt+Delete")]
    [InlineData("Win+L")]
    [InlineData("Ctrl+Win+L")]
    public void Keys_windows_never_takes_from_an_app_are_refused(string text) {
      KeyCombo.TryParse(text, out KeyCombo combo);
      Assert.Equal(KeyComboCheck.Refused, KeyComboRules.Check(combo));
      Assert.Equal("Windows doesn't let apps send " + combo.DisplayText + ".", KeyComboRules.Explain(combo));
    }

    [Theory]
    [InlineData("Alt+Tab")]
    [InlineData("Win+Tab")]
    [InlineData("Alt+Esc")]
    [InlineData("Alt+Shift+Tab")]
    public void Keys_windows_keeps_for_itself_get_a_warning(string text) {
      KeyCombo.TryParse(text, out KeyCombo combo);
      Assert.Equal(KeyComboCheck.Warning, KeyComboRules.Check(combo));
      Assert.Equal(combo.DisplayText + " goes to Windows, not to the app: it switches windows.", KeyComboRules.Explain(combo));
    }

    [Theory]
    [InlineData("Alt+O")]
    [InlineData("Ctrl+Delete")]
    [InlineData("L")]
    [InlineData("Tab")]
    [InlineData("Esc")]
    [InlineData("Ctrl+Alt+End")]
    public void Other_keys_are_fine(string text) {
      KeyCombo.TryParse(text, out KeyCombo combo);
      Assert.Equal(KeyComboCheck.Ok, KeyComboRules.Check(combo));
      Assert.Null(KeyComboRules.Explain(combo));
    }

    [Theory]
    [InlineData("scrcpy.exe", "scrcpy")]
    [InlineData("SCRCPY.EXE", "SCRCPY")]
    [InlineData("notepad", "notepad")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void An_app_shows_by_its_file_name_without_exe(string exe, string shown) {
      Assert.Equal(shown, AppNames.Display(exe));
    }

    [Theory]
    [InlineData("scrcpy.exe", @"C:\Tools\scrcpy\SCRCPY.exe", true)]
    [InlineData("scrcpy.exe", "scrcpy", true)]
    [InlineData("scrcpy", "scrcpy.exe", true)]
    [InlineData("scrcpy.exe", "scrcpy-noconsole.exe", false)]
    [InlineData("", "scrcpy.exe", false)]
    public void Apps_match_by_program_name_ignoring_case_folder_and_exe(string saved, string running, bool same) {
      Assert.Equal(same, AppNames.Same(saved, running));
    }

    [Theory]
    [InlineData(@"C:\Tools\scrcpy\scrcpy.exe", "scrcpy.exe")]
    [InlineData("scrcpy.exe", "scrcpy.exe")]
    [InlineData("", "")]
    public void The_program_name_of_a_path_is_its_file_name(string path, string name) {
      Assert.Equal(name, AppNames.FromPath(path));
    }
  }

  /// <summary>What "held down" means before a send: keyboard keys and the mouse buttons (2.3.1).</summary>
  public class KeyboardStateTests {
    [Theory]
    [InlineData(0x01)] // left mouse button: still down after a double click's second press, or while Test is pressed
    [InlineData(0x02)] // right
    [InlineData(0x04)] // middle
    [InlineData(0x05)] // X1
    [InlineData(0x06)] // X2
    [InlineData(0x12)] // Alt
    [InlineData(0x4F)] // O
    [InlineData(0xFE)]
    public void Mouse_buttons_and_keys_count_as_held(int key) {
      Assert.Contains(key, MDSHO.Infrastructure.KeyboardState.WatchedKeys);
    }
  }

  public class HotkeySenderTests {
    private const int VK_O = 0x4F;
    private static readonly IntPtr Phone1 = new IntPtr(101), Phone2 = new IntPtr(102), Other = new IntPtr(200);

    // ---- Fakes: what Windows does, and what MDSHO asked of it, in order ----

    private readonly List<string> calls = new List<string>();

    private sealed class FakeWindows : IAppWindows {
      private readonly HotkeySenderTests t;
      public FakeWindows(HotkeySenderTests t) { this.t = t; }
      public List<AppWindow> Windows = new List<AppWindow>();
      public HashSet<IntPtr> Minimized = new HashSet<IntPtr>();
      public bool FrontWorks = true;
      public IntPtr Front = new IntPtr(999);
      public IReadOnlyList<AppWindow> WindowsOf(string exeName) {
        t.calls.Add("find " + exeName);
        return Windows.Where(w => AppNames.Same(exeName, w.ExePath)).ToList();
      }
      public bool IsMinimized(IntPtr window) => Minimized.Contains(window);
      public void Restore(IntPtr window) { t.calls.Add("restore " + window); Minimized.Remove(window); }
      public void BringToFront(IntPtr window) {
        t.calls.Add("front " + window);
        if (FrontWorks) { Front = window; }
      }
      public IntPtr Foreground => Front;
    }

    private sealed class FakeElevation : IElevationCheck {
      public HashSet<IntPtr> Elevated = new HashSet<IntPtr>();
      public bool IsBlockedByElevation(IntPtr window) => Elevated.Contains(window);
    }

    private sealed class FakeKeyboard : IKeyboardState {
      public int HeldPolls;
      public bool AnyKeyDown() {
        if (HeldPolls > 0) { HeldPolls--; return true; }
        return false;
      }
    }

    private sealed class FakeKeys : IKeyStrokeSender {
      private readonly HotkeySenderTests t;
      public FakeKeys(HotkeySenderTests t) { this.t = t; }
      public List<IReadOnlyList<KeyStroke>> Sent = new List<IReadOnlyList<KeyStroke>>();
      public bool Works = true;
      public IntPtr ForegroundAtSend;
      public FakeWindows Windows;
      public bool Send(IReadOnlyList<KeyStroke> strokes) {
        t.calls.Add("send");
        ForegroundAtSend = Windows.Foreground;
        Sent.Add(strokes);
        return Works;
      }
    }

    private sealed class FakeStarter : IAppStarter {
      private readonly HotkeySenderTests t;
      public FakeStarter(HotkeySenderTests t) { this.t = t; }
      public bool Works = true;
      public Action Started;
      public bool Start(string exePath) {
        t.calls.Add("start " + exePath);
        if (Works) { Started?.Invoke(); }
        return Works;
      }
    }

    private sealed class FakeDelay : IPasteDelay {
      private readonly HotkeySenderTests t;
      public FakeDelay(HotkeySenderTests t) { this.t = t; }
      public List<TimeSpan> Waits = new List<TimeSpan>();
      public Action OnWait;
      public Task Delay(TimeSpan time) {
        t.calls.Add("wait " + time.TotalMilliseconds);
        Waits.Add(time);
        OnWait?.Invoke();
        return Task.CompletedTask;
      }
    }

    private readonly FakeWindows windows;
    private readonly FakeElevation elevation = new FakeElevation();
    private readonly FakeKeyboard keyboard = new FakeKeyboard();
    private readonly FakeKeys keys;
    private readonly FakeStarter starter;
    private readonly FakeDelay delay;
    private readonly HotkeySender sender;

    public HotkeySenderTests() {
      windows = new FakeWindows(this);
      keys = new FakeKeys(this) { Windows = windows };
      starter = new FakeStarter(this);
      delay = new FakeDelay(this);
      sender = new HotkeySender(windows, elevation, keyboard, keys, starter, delay);
    }

    private static HotkeyButton Button(string keys = "Alt+O", string app = "scrcpy.exe", string title = "", HotkeyWhenClosed whenClosed = HotkeyWhenClosed.TellMe, string path = "") {
      return new HotkeyButton(keys, app, title, whenClosed, path);
    }

    private static AppWindow Window(IntPtr handle, string title, string path = @"C:\Tools\scrcpy\scrcpy.exe") {
      return new AppWindow(handle, title, path);
    }

    private static readonly KeyStroke[] AltO = {
      new KeyStroke(0x12, false), new KeyStroke(VK_O, false), new KeyStroke(VK_O, true), new KeyStroke(0x12, true)
    };

    // ---- The send ----

    [Fact]
    public async Task It_brings_the_apps_window_to_the_front_waits_checks_and_sends_the_keys_in_one_call() {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      HotkeyResult result = await sender.SendAsync(Button());
      Assert.Equal(HotkeyOutcome.Sent, result.Outcome);
      Assert.Equal(new[] { "find scrcpy.exe", "front 101", "wait 100", "send" }, calls);
      Assert.Equal(AltO, Assert.Single(keys.Sent));
      Assert.Equal(Phone1, keys.ForegroundAtSend);
      Assert.Equal(TimeSpan.FromMilliseconds(100), HotkeySender.FocusWait);
    }

    [Fact]
    public async Task It_tells_where_the_app_runs_from_so_the_pc_can_start_it_later() {
      windows.Windows.Add(Window(Phone1, "SM-G991B", @"D:\scrcpy\scrcpy.exe"));
      HotkeyResult result = await sender.SendAsync(Button());
      Assert.Equal(@"D:\scrcpy\scrcpy.exe", result.SeenAppPath);
    }

    [Fact]
    public async Task Of_several_windows_it_takes_the_most_recently_used_one() {
      // Windows lists them front to back.
      windows.Windows.Add(Window(Phone2, "Pixel 8"));
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      await sender.SendAsync(Button());
      Assert.Contains("front 102", calls);
      Assert.DoesNotContain("front 101", calls);
    }

    [Fact]
    public async Task The_title_filter_picks_the_window_whose_title_contains_it_ignoring_case() {
      windows.Windows.Add(Window(Phone2, "Pixel 8"));
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      HotkeyResult result = await sender.SendAsync(Button(title: "sm-g991"));
      Assert.Equal(HotkeyOutcome.Sent, result.Outcome);
      Assert.Contains("front 101", calls);
      Assert.DoesNotContain("front 102", calls);
    }

    [Fact]
    public async Task A_blank_title_filter_is_no_filter() {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      Assert.Equal(HotkeyOutcome.Sent, (await sender.SendAsync(Button(title: "   "))).Outcome);
    }

    [Fact]
    public async Task Windows_of_other_apps_never_count() {
      windows.Windows.Add(Window(Other, "SM-G991B", @"C:\Windows\notepad.exe"));
      HotkeyResult result = await sender.SendAsync(Button());
      Assert.Equal(HotkeyOutcome.NotOpen, result.Outcome);
      Assert.Empty(keys.Sent);
    }

    [Fact]
    public async Task A_minimised_window_is_restored_before_it_is_brought_to_the_front() {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      windows.Minimized.Add(Phone1);
      await sender.SendAsync(Button());
      Assert.Equal(new[] { "find scrcpy.exe", "restore 101", "front 101", "wait 100", "send" }, calls);
    }

    [Fact]
    public async Task When_windows_keeps_another_window_in_front_nothing_is_sent() {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      windows.FrontWorks = false;
      HotkeyResult result = await sender.SendAsync(Button());
      Assert.Equal(HotkeyOutcome.NotInFront, result.Outcome);
      Assert.Empty(keys.Sent);
    }

    [Fact]
    public async Task An_app_that_runs_as_administrator_gets_nothing_not_even_the_focus() {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      elevation.Elevated.Add(Phone1);
      HotkeyResult result = await sender.SendAsync(Button());
      Assert.Equal(HotkeyOutcome.Elevated, result.Outcome);
      Assert.Empty(keys.Sent);
      Assert.DoesNotContain(calls, c => c.StartsWith("front", StringComparison.Ordinal) || c.StartsWith("restore", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_failed_send_says_so() {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      keys.Works = false;
      Assert.Equal(HotkeyOutcome.SendFailed, (await sender.SendAsync(Button())).Outcome);
    }

    // ---- Held keys ----

    [Fact]
    public async Task It_waits_until_held_keys_are_let_go_before_anything_else() {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      keyboard.HeldPolls = 3;
      HotkeyResult result = await sender.SendAsync(Button());
      Assert.Equal(HotkeyOutcome.Sent, result.Outcome);
      Assert.Equal(new[] { "wait 50", "wait 50", "wait 50", "find scrcpy.exe" }, calls.Take(4));
    }

    [Fact]
    public async Task Keys_still_held_after_the_limit_send_nothing() {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      keyboard.HeldPolls = int.MaxValue;
      HotkeyResult result = await sender.SendAsync(Button());
      Assert.Equal(HotkeyOutcome.KeysHeld, result.Outcome);
      Assert.Empty(keys.Sent);
      Assert.DoesNotContain(calls, c => c.StartsWith("front", StringComparison.Ordinal));
      Assert.Equal(HotkeySender.ReleaseLimit, TimeSpan.FromMilliseconds(delay.Waits.Sum(w => w.TotalMilliseconds)));
      Assert.Equal(TimeSpan.FromSeconds(3), HotkeySender.ReleaseLimit);
    }

    // ---- Keys that can't be sent, no keys, no app ----

    [Theory]
    [InlineData("Ctrl+Alt+Delete")]
    [InlineData("Win+L")]
    public async Task Keys_windows_won_t_take_are_refused_before_anything_happens(string combo) {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      HotkeyResult result = await sender.SendAsync(Button(keys: combo));
      Assert.Equal(HotkeyOutcome.Refused, result.Outcome);
      Assert.Empty(calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nonsense")]
    public async Task No_keys_send_nothing(string combo) {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      Assert.Equal(HotkeyOutcome.NoKeys, (await sender.SendAsync(Button(keys: combo))).Outcome);
      Assert.Empty(calls);
    }

    [Fact]
    public async Task No_app_sends_nothing() {
      Assert.Equal(HotkeyOutcome.NoApp, (await sender.SendAsync(Button(app: " "))).Outcome);
      Assert.Empty(calls);
    }

    [Fact]
    public async Task Alt_tab_is_still_sent_the_edit_window_only_warns() {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      Assert.Equal(HotkeyOutcome.Sent, (await sender.SendAsync(Button(keys: "Alt+Tab"))).Outcome);
    }

    // ---- The app isn't open ----

    [Fact]
    public async Task Tell_me_says_the_app_is_not_open_and_starts_nothing() {
      HotkeyResult result = await sender.SendAsync(Button(path: @"C:\Tools\scrcpy\scrcpy.exe"));
      Assert.Equal(HotkeyOutcome.NotOpen, result.Outcome);
      Assert.DoesNotContain(calls, c => c.StartsWith("start", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_title_filter_no_window_matches_says_so_and_starts_nothing() {
      windows.Windows.Add(Window(Phone2, "Pixel 8"));
      HotkeyResult result = await sender.SendAsync(Button(title: "SM-G991B", whenClosed: HotkeyWhenClosed.StartIt, path: @"C:\Tools\scrcpy\scrcpy.exe"));
      Assert.Equal(HotkeyOutcome.NoWindowWithTitle, result.Outcome);
      Assert.Empty(keys.Sent);
      Assert.DoesNotContain(calls, c => c.StartsWith("start", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Start_it_starts_the_app_waits_for_its_window_then_sends() {
      int polls = 0;
      delay.OnWait = () => {
        // The window shows after the third wait.
        if (calls.Any(c => c.StartsWith("start", StringComparison.Ordinal)) && ++polls == 3) {
          windows.Windows.Add(Window(Phone1, "SM-G991B"));
        }
      };
      HotkeyResult result = await sender.SendAsync(Button(whenClosed: HotkeyWhenClosed.StartIt, path: @"C:\Tools\scrcpy\scrcpy.exe"));
      Assert.Equal(HotkeyOutcome.Sent, result.Outcome);
      Assert.Equal(new[] {
        "find scrcpy.exe", @"start C:\Tools\scrcpy\scrcpy.exe",
        "wait 250", "find scrcpy.exe", "wait 250", "find scrcpy.exe", "wait 250", "find scrcpy.exe",
        "front 101", "wait 100", "send"
      }, calls);
      Assert.Equal(AltO, Assert.Single(keys.Sent));
    }

    [Fact]
    public async Task Start_it_with_a_title_filter_waits_for_that_window() {
      int polls = 0;
      delay.OnWait = () => {
        polls++;
        if (polls == 1) { windows.Windows.Add(Window(Phone2, "Loading")); }
        if (polls == 2) { windows.Windows.Insert(0, Window(Phone1, "SM-G991B")); }
      };
      HotkeyResult result = await sender.SendAsync(Button(title: "SM-G991B", whenClosed: HotkeyWhenClosed.StartIt, path: @"C:\Tools\scrcpy\scrcpy.exe"));
      Assert.Equal(HotkeyOutcome.Sent, result.Outcome);
      Assert.Contains("front 101", calls);
    }

    [Fact]
    public async Task Start_it_gives_up_after_ten_seconds_without_a_window() {
      HotkeyResult result = await sender.SendAsync(Button(whenClosed: HotkeyWhenClosed.StartIt, path: @"C:\Tools\scrcpy\scrcpy.exe"));
      Assert.Equal(HotkeyOutcome.NoWindowAfterStart, result.Outcome);
      Assert.Empty(keys.Sent);
      Assert.Equal(TimeSpan.FromSeconds(10), HotkeySender.StartLimit);
      Assert.Equal(40, delay.Waits.Count(w => w == HotkeySender.StartPoll));
    }

    [Fact]
    public async Task Start_it_without_a_known_path_on_this_pc_says_not_open() {
      HotkeyResult result = await sender.SendAsync(Button(whenClosed: HotkeyWhenClosed.StartIt, path: ""));
      Assert.Equal(HotkeyOutcome.NotOpen, result.Outcome);
      Assert.DoesNotContain(calls, c => c.StartsWith("start", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Start_it_that_windows_can_t_start_says_so() {
      starter.Works = false;
      HotkeyResult result = await sender.SendAsync(Button(whenClosed: HotkeyWhenClosed.StartIt, path: @"C:\Gone\scrcpy.exe"));
      Assert.Equal(HotkeyOutcome.StartFailed, result.Outcome);
      Assert.Empty(keys.Sent);
    }

    [Fact]
    public async Task Start_it_still_checks_elevation_and_the_front() {
      starter.Started = () => windows.Windows.Add(Window(Phone1, "SM-G991B"));
      elevation.Elevated.Add(Phone1);
      HotkeyResult result = await sender.SendAsync(Button(whenClosed: HotkeyWhenClosed.StartIt, path: @"C:\Tools\scrcpy\scrcpy.exe"));
      Assert.Equal(HotkeyOutcome.Elevated, result.Outcome);
      Assert.Empty(keys.Sent);
    }

    // ---- One at a time ----

    [Fact]
    public async Task A_second_send_while_one_runs_is_ignored() {
      windows.Windows.Add(Window(Phone1, "SM-G991B"));
      TaskCompletionSource<bool> gate = new TaskCompletionSource<bool>();
      HotkeySender slow = new HotkeySender(windows, elevation, keyboard, keys, starter, new GateDelay(gate.Task));
      Task<HotkeyResult> first = slow.SendAsync(Button());
      Assert.True(slow.IsSending);
      HotkeyResult second = await slow.SendAsync(Button());
      Assert.Equal(HotkeyOutcome.AlreadySending, second.Outcome);
      gate.SetResult(true);
      Assert.Equal(HotkeyOutcome.Sent, (await first).Outcome);
      Assert.False(slow.IsSending);
      Assert.Single(keys.Sent);
    }

    private sealed class GateDelay : IPasteDelay {
      private readonly Task gate;
      public GateDelay(Task gate) { this.gate = gate; }
      public Task Delay(TimeSpan time) => gate;
    }
  }
}
