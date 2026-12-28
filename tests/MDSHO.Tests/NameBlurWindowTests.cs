using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using MDSHO.Common;
using MDSHO.Controls;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>Blurred names outside the panels: window titles, the taskbar, messages and the log.</summary>
  public class NameBlurWindowTests {
    private const string Secret = "Zanzibar";

    private sealed class Fixture {
      public AppViewModel App = new AppViewModel();
      public PanelViewModel Panel;
      public ShortcutViewModel Group;
      public ShortcutViewModel Note;
      public ShortcutViewModel Command;
      public ShortcutViewModel Snippet;
      public ShortcutViewModel Hotkey;
      public ShortcutViewModel Link;
      public readonly List<string> Said = new List<string>();
    }

    private static void With(Action<Fixture> check) {
      WpfAppHost.Run(() => {
        Func<string, string, bool> oldConfirm = Dialogs.Confirm;
        Action<string, string, string> oldError = Dialogs.ShowError, oldInfo = Dialogs.ShowInfo;
        using (TempDb db = new TempDb())
        using (LogCapture log = new LogCapture()) {
          Fixture f = new Fixture();
          Dialogs.Confirm = (text, caption) => { f.Said.Add(caption + "|" + text); return false; };
          Dialogs.ShowError = (a, b, c) => f.Said.Add(a + "|" + b + "|" + c);
          Dialogs.ShowInfo = (a, b, c) => f.Said.Add(a + "|" + b + "|" + c);
          try {
            f.Panel = f.App.AddPanel("TEST", 0, 0);
            f.Panel.Appearance.Title = Secret + " panel";
            f.Group = Add(f.Panel.RootShortcuts, ViewModelFactory.NewGroupShortcut(f.App, null, f.Panel), "{" + Secret + "-SRV} {host=" + Secret + "}");
            f.Note = Add(f.Group.Children, ViewModelFactory.NewNoteShortcut(f.App, f.Group, null), Secret + " note");
            f.Command = Add(f.Group.Children, ViewModelFactory.NewProcessCommandShortcut(f.App, f.Group, null), Secret + " command");
            f.Command.ProcessFileName = "cmd.exe";
            f.Command.ProcessArguments = "/K ping {=1}";
            f.Snippet = Add(f.Panel.RootShortcuts, ViewModelFactory.NewSnippetShortcut(f.App, null, f.Panel), Secret + " snippet");
            f.Hotkey = Add(f.Panel.RootShortcuts, ViewModelFactory.NewHotkeyShortcut(f.App, null, f.Panel), Secret + " hotkey");
            f.Link = Add(f.Panel.RootShortcuts, ViewModelFactory.NewShortcut(f.App, null, f.Panel, "x", @"C:\x", "", Guid.NewGuid().ToString()), Secret + " link");
            check(f);
            Assert.DoesNotContain(Secret, log.AllText);
          } finally {
            Dialogs.Confirm = oldConfirm;
            Dialogs.ShowError = oldError;
            Dialogs.ShowInfo = oldInfo;
          }
        }
      });
    }

    private static ShortcutViewModel Add(ICollection<ShortcutViewModel> list, ShortcutViewModel item, string name) {
      item.Name = name;
      list.Add(item);
      return item;
    }

    private static T Shown<T>(T window, Action<T> check) where T : Window {
      window.ShowActivated = false;
      window.ShowInTaskbar = false;
      window.WindowStartupLocation = WindowStartupLocation.Manual;
      window.Left = window.Top = -10000;
      try {
        window.Show();
        WpfAppHost.Pump();
        check(window);
      } finally {
        window.Close();
        WpfAppHost.Pump();
      }
      return window;
    }

    private static BlurredName Blur(DependencyObject window) => WpfAppHost.VisualDescendants<BlurredName>(window).SingleOrDefault(b => b.IsVisible);
    private static string Kind(Window window) => window.Title.Replace(" DEBUG", "");

    // The window's title, and everything its parts hold or say.
    private static void AssertNoSecret(Window window) {
      List<string> texts = new List<string> { window.Title };
      foreach (FrameworkElement e in WpfAppHost.VisualDescendants<FrameworkElement>(window)) {
        texts.Add(AutomationProperties.GetName(e));
        texts.Add(e.ToolTip as string);
        if (e is TextBlock t) { texts.Add(t.Text); }
        if (e is TextBox b) { texts.Add(b.Text); }
        if (e is ContentControl c) { texts.Add(c.Content as string); }
        texts.Add(UIElementAutomationPeer.CreatePeerForElement(e)?.GetName());
      }
      Assert.DoesNotContain(texts, t => t != null && t.Contains(Secret, StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<(string kind, ShortcutViewModel button, Func<Window> make)> NameWindows(Fixture f) {
      yield return ("Note", f.Note, () => TextEditWindow.ForNote(f.Note));
      yield return ("Snippet", f.Snippet, () => TextEditWindow.ForSnippet(f.Snippet));
      yield return ("Comment", f.Link, () => TextEditWindow.ForComment(f.Link));
      yield return ("Run command", f.Command, () => RunCommandWindow.Create(f.Command, false, null));
      yield return ("Hotkey", f.Hotkey, () => HotkeyWindow.Create(f.Hotkey, false, null, Array.Empty<RunningApp>()));
    }

    [Fact]
    public void A_window_of_a_blurred_button_has_a_blurred_title_and_only_its_kind_in_the_taskbar() {
      With(f => {
        f.Panel.SetNameBlurred(true);
        foreach ((string kind, ShortcutViewModel button, Func<Window> make) in NameWindows(f)) {
          Window made = make();
          Assert.Equal(kind, Kind(made)); // before it shows
          Shown(made, w => {
            BlurredName blur = Blur(w);
            Assert.True(blur != null, kind + " has no blurred title");
            Assert.Equal(NameBlurs.StandIn(button.Name, button.ID), blur.StandIn);
            Assert.Equal(((TextBlock)w.FindName("TextTitle")).Foreground.ToString(), blur.Foreground.ToString());
            AssertNoSecret(w);
          });
        }
      });
    }

    [Fact]
    public void An_open_window_follows_Blur_and_Unblur_in_the_panel() {
      With(f => {
        foreach ((string kind, ShortcutViewModel button, Func<Window> make) in NameWindows(f)) {
          Shown(make(), w => {
            TextBlock title = (TextBlock)w.FindName("TextTitle");
            Assert.Equal((button.Name, button.Name, true), (Kind(w), title.Text, title.IsVisible));
            Assert.Null(Blur(w));
            f.Panel.SetNameBlurred(true);
            WpfAppHost.Pump();
            Assert.Equal(kind, Kind(w));
            Assert.NotNull(Blur(w));
            AssertNoSecret(w);
            button.SetNameBlurred(false);
            WpfAppHost.Pump();
            Assert.Equal((button.Name, button.Name, true), (Kind(w), title.Text, title.IsVisible));
            f.Panel.SetNameBlurred(false);
            Assert.Null(Blur(w));
          });
        }
      });
    }

    [Fact]
    public void An_open_note_follows_also_after_sync_built_its_button_again() {
      With(f => {
        Shown(TextEditWindow.ForNote(f.Note), w => {
          SyncResult result = new SyncResult();
          result.ChangedPanels.Add(f.Panel.ID);
          f.App.ApplySync(result, p => { }, p => { });
          Assert.NotSame(f.Note, f.App.FindButtons(f.Note.ID).Single());
          f.App.FindButtons(f.Group.ID).Single().SetNameBlurred(true);
          Assert.Equal("Note", Kind(w));
          Assert.NotNull(Blur(w));
          f.App.ApplySync(result, p => { }, p => { });
          Assert.Equal("Note", Kind(w));
          f.Panel.SetNameBlurred(true);
          f.App.SetAllPanelsBlurred(false);
          Assert.Equal("Note", Kind(w)); // its group is still blurred by itself
          f.App.FindButtons(f.Group.ID).Single().SetNameBlurred(false);
          Assert.Equal(Secret + " note", Kind(w));
        });
      });
    }

    [Fact]
    public void An_open_note_follows_its_button_to_a_blurred_group() {
      With(f => {
        ShortcutViewModel other = Add(f.Panel.RootShortcuts, ViewModelFactory.NewGroupShortcut(f.App, null, f.Panel), "Other");
        other.SetNameBlurred(true);
        Shown(TextEditWindow.ForNote(f.Note), w => {
          f.Note.CutShortcutCommand.Execute(null);
          other.PasteShortcutCommand.Execute(null);
          WpfAppHost.Pump();
          Assert.True(f.App.FindButtons(f.Note.ID).Single().IsNameBlurred);
          Assert.Equal("Note", Kind(w));
        });
      });
    }

    [Fact]
    public void A_blurred_title_is_not_renamed_by_slow_clicks() {
      With(f => {
        Shown(TextEditWindow.ForNote(f.Note), w => {
          TextBlock title = (TextBlock)w.FindName("TextTitle");
          TitleMouse.Click(title);
          TitleMouse.Wait(TitleMouse.DoubleClickTime + 150);
          TitleMouse.Click(title);
          // Blurred while the second click still waits.
          f.Panel.SetNameBlurred(true);
          Assert.False(TitleMouse.WaitFor(() => w.IsRenamingTitle, TitleMouse.DoubleClickTime * 2));
          Assert.False(title.IsVisible);
          // The panel's F2 path still opens a box with the real name, and nothing of it stays behind.
          w.BeginRenameTitle();
          TextBox edit = (TextBox)w.FindName("TextTitleEdit");
          Assert.Equal(Secret + " note", edit.Text);
          Assert.Null(Blur(w));
          edit.Text = Secret + " again";
          w.EndRenameTitle(save: true);
          WpfAppHost.Pump();
          Assert.Equal(Secret + " again", f.Note.Name);
          Assert.NotNull(Blur(w));
          AssertNoSecret(w);
        });
      });
    }

    [Fact]
    public void Redacted_words_Settings_and_colours_leave_the_name_out() {
      With(f => {
        f.Panel.SetNameBlurred(true);
        Shown(new RedactedWordsWindow(TextEditWindow.ForNote(f.Note)), w => {
          Assert.Equal("Redacted words", Kind(w));
          Assert.NotNull(Blur(w));
          AssertNoSecret(w);
          f.Panel.SetNameBlurred(false);
          Assert.Equal(Secret + " note - Redacted words", Kind(w));
          Assert.Null(Blur(w));
          f.Panel.SetNameBlurred(true);
        });
        Shown(new ColorsWindow(f.Panel), w => { Assert.Equal("Window colours", Kind(w)); AssertNoSecret(w); });
        Shown(new ColorsWindow(f.Note), w => { Assert.Equal("Note colours", Kind(w)); AssertNoSecret(w); });
        SettingsWindow settings = new SettingsWindow(f.Panel);
        Assert.Equal("Settings", Kind(settings));
        settings.Close();
        f.Panel.SetNameBlurred(false);
        ColorsWindow shown = new ColorsWindow(f.Panel);
        Assert.Equal("Window colours: " + Secret + " panel", Kind(shown));
        shown.Close();
      });
    }

    [Fact]
    public void The_command_window_hides_the_values_of_a_blurred_group() {
      With(f => {
        f.Group.SetNameBlurred(true);
        f.Command.SetNameBlurred(false);
        RunCommandViewModel vm = new RunCommandViewModel(f.Command, false);
        Assert.DoesNotContain(Secret, vm.Preview);
        Assert.Contains("ping {=1}", vm.Preview);
        Assert.Null(vm.Error);
        Assert.Equal(new[] { "{=1}", "{=2}" }, vm.ShownGroupValues.Select(v => v.Label));
        Assert.Equal(new[] { "{=1}", "{=2}" }, vm.ShownGroupValues.Select(v => v.Token));
        f.Command.Name = "Ping";
        Shown(RunCommandWindow.Create(f.Command, false, null), w => {
          Assert.Equal("Ping", Kind(w));
          AssertNoSecret(w);
        });
        f.Group.SetNameBlurred(false);
        Assert.Contains("ping " + Secret + "-SRV", new RunCommandViewModel(f.Command, false).Preview);
      });
    }

    [Fact]
    public void Questions_and_messages_say_this_button() {
      Func<HotkeyButton, Task<HotkeyResult>> oldSend = ShortcutViewModel.SendHotkey;
      Func<string, Task<PasteOutcome>> oldPaste = ShortcutViewModel.PasteValue;
      try {
        With(f => {
          f.Panel.SetNameBlurred(true);
          f.Link.DeleteShortcutCommand.Execute(null);
          Assert.Equal("Delete shortcut confirmation|Delete this button?", f.Said.Last());
          f.Group.DeleteShortcutCommand.Execute(null);
          Assert.Equal("Delete group confirmation|Delete this group and everything in it (2 shortcuts, 0 groups)?", f.Said.Last());
          f.Command.ProcessArguments = "{=9}";
          f.Command.Run();
          Assert.StartsWith("This button|", f.Said.Last(), StringComparison.Ordinal);
          f.Hotkey.SaveHotkey(new HotkeyButton("Ctrl+S", "a.exe", "", HotkeyWhenClosed.TellMe, ""));
          ShortcutViewModel.SendHotkey = b => Task.FromResult(new HotkeyResult(HotkeyOutcome.NotOpen, ""));
          f.Hotkey.SendHotkeyForUserAsync().Wait();
          Assert.EndsWith("click this button again.", f.Said.Last(), StringComparison.Ordinal);
          ShortcutViewModel.SendHotkey = b => throw new InvalidOperationException("x");
          f.Hotkey.SendHotkeyForUserAsync().Wait();
          Assert.StartsWith("This button|", f.Said.Last(), StringComparison.Ordinal);
          f.Snippet.SaveSnippetText("v");
          ShortcutViewModel.PasteValue = t => Task.FromResult(PasteOutcome.NoTarget);
          f.Snippet.PasteForUserAsync().Wait();
          Assert.Contains("click this button.", f.Said.Last());
          Assert.DoesNotContain(f.Said, s => s.Contains(Secret, StringComparison.OrdinalIgnoreCase));
          int before = f.Said.Count;
          f.Panel.SetNameBlurred(false);
          f.Link.DeleteShortcutCommand.Execute(null);
          Assert.Equal("Delete shortcut confirmation|Delete shortcut '" + Secret + " link'?", f.Said[before]);
        });
      } finally {
        ShortcutViewModel.SendHotkey = oldSend;
        ShortcutViewModel.PasteValue = oldPaste;
      }
    }

    [Fact]
    public void Every_message_text_can_do_without_the_name() {
      foreach (HotkeyOutcome outcome in Enum.GetValues<HotkeyOutcome>()) {
        string text = HotkeyMessage.For(outcome, new HotkeyButton("Ctrl+S", "a.exe", "T", HotkeyWhenClosed.TellMe, "a"), null, false)?.Text ?? "";
        Assert.DoesNotContain("\"\"", text);
      }
      Assert.Equal("Right-click this button, choose Edit hotkey..., and press the keys to send.", HotkeyMessage.For(HotkeyOutcome.NoKeys, HotkeyButton.Empty, null, false).Text);
      Assert.Contains("Right-click this button, choose Copy snippet text", ClipboardPasteMessage.For(PasteOutcome.Elevated, null, false).Text);
    }

    [Fact]
    public void Unsaved_typing_is_told_without_the_name() {
      With(f => {
        f.Panel.SetNameBlurred(true);
        List<string> told = new List<string>();
        Action<string, string, string, bool> old = UnsavedText.Show;
        UnsavedText.Show = (title, heading, text, solid) => told.Add(heading);
        try {
          TextEditWindow comment = TextEditWindow.ForComment(f.Link);
          RunCommandWindow run = RunCommandWindow.Create(f.Command, false, null);
          HotkeyWindow hotkey = HotkeyWindow.Create(f.Hotkey, false, null, Array.Empty<RunningApp>());
          ((RunCommandViewModel)run.DataContext).Arguments = "changed";
          hotkey.ViewModel.UseOtherKey(0x7C);
          Shown(run, w => w.CloseWithOwner());
          Shown(hotkey, w => w.CloseWithOwner());
          Shown(comment, w => {
            w.Editor.Text = "typed";
            DataStore.Shortcuts.Delete(f.Link.ID);
            w.CloseWithOwner();
          });
          Assert.Equal(new[] {
            "The changes to this button were not saved, because the panel was closed.",
            "The changes to this button were not saved, because the panel was closed.",
            "The comment of this button could not be saved, because the button was deleted."
          }, told);
        } finally {
          UnsavedText.Show = old;
        }
      });
    }
  }
}
