using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using MDSHO.Common;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.8.1: closing MDSHO. Its windows go at once, the last steps run in the background, and a small window says what it
  /// is doing when that takes more than a second.
  /// </summary>
  public class ExitFlowTests {

    #region STEPS
    [Fact]
    public void The_steps_run_in_order_and_each_ones_time_is_logged() {
      List<string> ran = new List<string>();
      ExitSteps steps = new ExitSteps()
        .Add("backup", "Backing up", say => { ran.Add("backup"); Thread.Sleep(60); })
        .Add("sync", null, say => ran.Add("sync"));
      using (LogCapture log = new LogCapture()) {
        steps.Run();
        Assert.Equal(2, log.Messages.Count);
        Assert.Matches(@"^Exit step backup took [1-9]\d+ ms$", log.Messages[0]);
        Assert.Matches(@"^Exit step sync took \d+ ms$", log.Messages[1]);
      }
      Assert.Equal(new[] { "backup", "sync" }, ran);
    }

    [Fact]
    public void A_step_that_fails_is_logged_and_the_next_one_runs() {
      bool ran = false;
      ExitSteps steps = new ExitSteps().Add("backup", "", say => throw new IOException("no")).Add("sync", "", say => ran = true);
      using (LogCapture log = new LogCapture()) {
        steps.Run();
        Assert.Contains(log.Messages, m => m.Contains("Exit step backup failed"));
      }
      Assert.True(ran);
      Assert.True(steps.Wait(TimeSpan.Zero));
    }

    [Fact]
    public void The_text_says_the_step_and_a_step_can_change_it() {
      List<string> texts = new List<string>();
      ExitSteps steps = new ExitSteps();
      steps.TextChanged += () => texts.Add(steps.Text);
      steps.Add("backup", "Backing up", say => { }).Add("sync", null, say => say("Sending your last changes"));
      steps.Run();
      Assert.Equal(new[] { "Backing up", "Sending your last changes" }, texts);
    }

    [Fact]
    public void Windows_signing_out_can_wait_for_the_steps() {
      using (ManualResetEventSlim release = new ManualResetEventSlim()) {
        ExitSteps steps = new ExitSteps().Add("backup", "", say => release.Wait(TimeSpan.FromSeconds(10)));
        Task run = Task.Run(steps.Run);
        Assert.False(steps.Wait(TimeSpan.FromMilliseconds(100)));
        release.Set();
        Assert.True(steps.Wait(TimeSpan.FromSeconds(10)));
        run.Wait();
      }
    }
    #endregion STEPS

    #region FLOW
    private sealed class Flow {
      public readonly ScreenSetupTests.FakeTimer Show = new ScreenSetupTests.FakeTimer(), GiveUp = new ScreenSetupTests.FakeTimer();
      public readonly List<Action> Background = new List<Action>();
      public int Finished;
      public Action<string> Say;
      public ExitFlow Exit;
      public Flow() {
        ExitSteps steps = new ExitSteps().Add("backup", "Backing up", say => { Say = say; During?.Invoke(); });
        Exit = new ExitFlow(steps, Show, GiveUp, Background.Add, action => action(), () => Finished++);
      }
      public Action During;
      public void RunSteps() { foreach (Action a in Background.ToList()) { a(); } }
    }

    private static void InApp(Action body) {
      WpfAppHost.Run(() => {
        using (new FakeAppServices()) {
          try {
            body();
          } finally {
            WindowThemes.Apply(WindowThemeKind.Light);
            WpfAppHost.Pump();
          }
        }
      });
    }

    [Fact]
    public void The_steps_run_in_the_background_and_MDSHO_ends_after_them() {
      InApp(() => {
        Flow flow = new Flow();
        flow.Exit.Start();
        Assert.Single(flow.Background);
        Assert.Equal(0, flow.Finished);
        flow.RunSteps();
        Assert.Equal(1, flow.Finished);
      });
    }

    [Fact]
    public void A_quick_exit_shows_no_window() {
      InApp(() => {
        Flow flow = new Flow();
        flow.Exit.Start();
        Assert.Equal(TimeSpan.FromSeconds(1), flow.Show.Delay);
        flow.RunSteps();
        Assert.False(flow.Show.Running);
        Assert.False(flow.GiveUp.Running);
        Assert.Null(flow.Exit.Window);
      });
    }

    [Fact]
    public void After_a_second_a_window_says_the_step_until_MDSHO_ends() {
      InApp(() => {
        Flow flow = new Flow();
        ClosingWindow window = null;
        flow.During = () => {
          flow.Show.Fire();
          window = flow.Exit.Window;
          Assert.True(window.IsVisible);
          Assert.Equal("Backing up", window.Step);
          flow.Say("Sending your last changes");
          Assert.Equal("Sending your last changes", window.Step);
        };
        flow.Exit.Start();
        flow.RunSteps();
        Assert.NotNull(window);
        Assert.False(window.IsVisible);
        Assert.Equal(1, flow.Finished);
      });
    }

    [Fact]
    public void Steps_that_never_end_are_given_up_and_MDSHO_ends_once() {
      InApp(() => {
        Flow flow = new Flow();
        flow.Exit.Start();
        Assert.Equal(ExitFlow.GiveUpAfter, flow.GiveUp.Delay);
        using (LogCapture log = new LogCapture()) {
          flow.GiveUp.Fire();
          Assert.Contains(log.Messages, m => m.Contains("Exit took longer than 60 s"));
        }
        Assert.Equal(1, flow.Finished);
        flow.RunSteps();
        Assert.Equal(1, flow.Finished);
      });
    }

    [Fact]
    public void Every_window_goes_also_one_a_dialog_belongs_to() {
      InApp(() => {
        Window Make() => new Window { Left = -10000, Top = -10000, Width = 50, Height = 50, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        Window panel = Make(), dialog = Make(), hidden = Make();
        try {
          panel.Show();
          dialog.Owner = panel;
          dialog.Show();
          ExitFlow.HideWindows(new[] { panel, dialog, hidden });
          Assert.False(panel.IsVisible);
          Assert.False(dialog.IsVisible);
        } finally {
          dialog.Close();
          panel.Close();
          hidden.Close();
        }
      });
    }

    [Fact]
    public void An_open_menu_or_list_goes_too() {
      InApp(() => {
        Border place = new Border();
        Window panel = new Window { Left = -10000, Top = -10000, Width = 50, Height = 50, ShowActivated = false, ShowInTaskbar = false,
          WindowStartupLocation = WindowStartupLocation.Manual, Content = place };
        System.Windows.Controls.Primitives.Popup popup = new System.Windows.Controls.Primitives.Popup { PlacementTarget = place, StaysOpen = true, Child = new TextBlock { Text = "x" } };
        ContextMenu menu = new ContextMenu { PlacementTarget = place, StaysOpen = true, ItemsSource = new[] { "One" } };
        try {
          panel.Show();
          popup.IsOpen = true;
          menu.IsOpen = true;
          WpfAppHost.Pump();
          ExitFlow.HideWindows(new[] { panel });
          Assert.False(popup.IsOpen);
          Assert.False(menu.IsOpen);
        } finally {
          popup.IsOpen = false;
          menu.IsOpen = false;
          panel.Close();
        }
      });
    }

    [Fact]
    public void A_modal_dialog_goes_too_and_its_code_goes_on() {
      InApp(() => {
        Window dialog = new Window { Left = -10000, Top = -10000, Width = 50, Height = 50, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        bool gone = false;
        dialog.Loaded += (s, e) => dialog.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => {
          ExitFlow.HideWindows(new[] { dialog });
          gone = !dialog.IsVisible;
          // Ends the test also when it is still there.
          dialog.Dispatcher.BeginInvoke(new Action(dialog.Close));
        }));
        Assert.NotEqual(true, dialog.ShowDialog());
        Assert.True(gone);
      });
    }
    #endregion FLOW

    #region WINDOW
    private static void Shown(Action<ClosingWindow> check) {
      InApp(() => {
        ClosingWindow window = new ClosingWindow { Step = "Backing up" };
        window.Show();
        try {
          WpfAppHost.Pump();
          check(window);
        } finally {
          window.Close();
        }
      });
    }

    private static T Named<T>(Window window, string name) where T : class => Assert.IsAssignableFrom<T>(window.FindName(name));

    [Fact]
    public void The_window_says_Closing_MDSHO_and_the_step_and_has_no_buttons() {
      Shown(window => {
        Assert.Equal("Closing MDSHO...", Named<TextBlock>(window, "TextHeading").Text);
        Assert.Equal("Backing up", Named<TextBlock>(window, "TextStep").Text);
        window.Step = "Sending your last changes";
        Assert.Equal("Sending your last changes", Named<TextBlock>(window, "TextStep").Text);
        Assert.Empty(WpfAppHost.VisualDescendants<Button>(window).Where(b => b.IsVisible));
      });
    }

    [Fact]
    public void The_window_takes_no_focus_and_no_place_in_the_taskbar() {
      Shown(window => {
        Assert.False(window.ShowActivated);
        Assert.False(window.IsActive);
        Assert.False(window.ShowInTaskbar);
        Assert.False(window.Focusable);
        Assert.True(window.Topmost);
      });
    }

    [Fact]
    public void The_window_is_in_the_centre_of_the_primary_screen() {
      Shown(window => {
        ScreenInfo screen = AppServices.Current.Screens.PrimaryScreen();
        Rect bounds = DialogPlacement.PhysicalBoundsOf(window);
        Assert.InRange(bounds.X + bounds.Width / 2, screen.WorkingArea.X + screen.WorkingArea.Width / 2 - 2, screen.WorkingArea.X + screen.WorkingArea.Width / 2 + 2);
        Assert.InRange(bounds.Y + bounds.Height / 2, screen.WorkingArea.Y + screen.WorkingArea.Height / 2 - 2, screen.WorkingArea.Y + screen.WorkingArea.Height / 2 + 2);
      });
    }

    [Fact]
    public void Screen_readers_hear_it_without_the_focus() {
      Shown(window => {
        Assert.Equal("Closing MDSHO...", AutomationProperties.GetName(window));
        TextBlock step = Named<TextBlock>(window, "TextStep");
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(step));
        Assert.Equal("Closing MDSHO... Backing up", UIElementAutomationPeer.CreatePeerForElement(step).GetName());
      });
    }

    [Theory]
    [InlineData(WindowThemeKind.Light)]
    [InlineData(WindowThemeKind.Dark)]
    public void The_window_follows_the_window_theme(WindowThemeKind theme) {
      InApp(() => {
        WindowThemes.Apply(theme);
        ClosingWindow window = new ClosingWindow();
        window.Show();
        try {
          Color Of(object brush) => ((SolidColorBrush)brush).Color;
          Assert.True(WindowThemes.GetIsThemed(window));
          Assert.Equal(Of(WindowThemes.ActiveDictionary["Theme.WindowBackground"]), Of(window.Background));
          Assert.Equal(Of(WindowThemes.ActiveDictionary["Theme.Text"]), Of(Named<TextBlock>(window, "TextHeading").Foreground));
          Assert.Equal(Of(WindowThemes.ActiveDictionary["Theme.Text"]), Of(Named<TextBlock>(window, "TextStep").Foreground));
        } finally {
          window.Close();
        }
      });
    }
    #endregion WINDOW

    #region APP
    private static string AppSource() {
      return File.ReadAllText(Path.Combine(ThirdPartyNoticesTests.RepoRoot(), "src", "MDSHO.App", "App.xaml.cs")).Replace("\r\n", "\n");
    }

    private static string Block(string source, string start) {
      int begin = source.IndexOf(start, StringComparison.Ordinal);
      Assert.True(begin >= 0, start);
      return source.Substring(begin, source.IndexOf("\n    }", begin, StringComparison.Ordinal) - begin);
    }

    private static void InOrder(string text, params string[] parts) {
      int at = -1;
      foreach (string part in parts) {
        int next = text.IndexOf(part, at + 1, StringComparison.Ordinal);
        Assert.True(next > at, "Missing or too early: " + part);
        at = next;
      }
    }

    [Fact]
    public void Exit_asks_about_unsaved_notes_first_then_the_windows_and_the_tray_icon_go_then_the_steps_run() {
      InOrder(Block(AppSource(), "    private void ExitMdshoCore(bool restarting) {"),
        "TextEditWindow.SaveOpenNotesForExit();", "ConfirmExitOverUnsavedNotes(question)", "return;", "TellClosing();",
        "ExitFlow.HideWindows(", "notifyIcon?.Dispose();", ".Start();");
    }

    [Fact]
    public void Windows_signing_out_saves_the_notes_and_waits_for_the_backup() {
      InOrder(Block(AppSource(), "    private void SessionEnds() {"), "exitSteps", "Wait(", "TextEditWindow.SaveOpenNotesForExit();", ".Run();");
    }

    [Fact]
    public void The_backup_is_made_before_the_sync() {
      InOrder(Block(AppSource(), "    private static ExitSteps NewExitSteps("), "\"Backing up\"", "BackUpOnExit()", "SyncOnExit(", "\"Sending your last changes\"");
    }

    [Fact]
    public void Changes_from_other_PCs_open_no_panel_while_MDSHO_closes() {
      InOrder(Block(AppSource(), "    private void ShowSyncedChanges("), "if (this.exiting) {", "ApplySync(");
    }
    #endregion APP
  }
}
