using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using MDSHO.Common;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A panel that goes away (another PC deleted it) closes every modal window it owns, also through another dialog, from
  /// the innermost out: Windows would destroy them without ending their ShowDialog, and MDSHO would hang. Typing in one of
  /// them never blocks that and is never lost without a word.
  /// </summary>
  public class OwnedDialogsCloseTests {

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr hWnd);

    private sealed class Fixture {
      public TempDb Db;
      public AppViewModel App;
      public PanelViewModel Removed;
      public PanelView View;
      public ShortcutViewModel Button;
      public readonly List<Window> Opened = new List<Window>();
      public readonly List<MessageWindow> Told = new List<MessageWindow>();
      // What to do once the next dialog is open.
      public readonly Queue<Action> Steps = new Queue<Action>();

      public T Last<T>() where T : Window { return Opened.OfType<T>().Last(); }
      public void Remove() {
        DataStore.Shortcuts.Delete(Button.ID);
        DataStore.Panels.Delete(Removed.ID);
        SyncResult sync = new SyncResult { FolderReachable = true, Applied = true };
        sync.RemovedPanels.Add(Removed.ID);
        App.ApplySync(sync, w => { }, w => w.CloseThisWindow(null));
      }
    }

    // Opens the first dialog; each step runs inside the loop of the dialog opened before it, and the last step takes the
    // panel away. All dialogs must return.
    private static void Run(Func<AppViewModel, PanelViewModel, ShortcutViewModel> button, Action<Fixture> first, Action<Fixture>[] steps, Action<Fixture> check = null, Action<Fixture> remove = null) {
      Fixture f = new Fixture();
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          f.Db = db;
          f.App = new AppViewModel();
          f.Removed = f.App.AddPanel("Removed", 400, 100);
          f.View = new PanelView(f.Removed) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
          PanelView other = new PanelView(f.App.AddPanel("Kept", 100, 100)) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
          Action<ShortcutViewModel, bool> oldRun = ShortcutViewModel.OpenRunCommandEditor;
          Action<ShortcutViewModel> oldSnippet = ShortcutViewModel.OpenSnippetEditor, oldNote = ShortcutViewModel.OpenNoteEditor;
          ShortcutViewModel.OpenRunCommandEditor = (s, isNew) => { };
          ShortcutViewModel.OpenSnippetEditor = s => { };
          ShortcutViewModel.OpenNoteEditor = s => { };
          Func<Window, bool?> oldCore = ModalClickFeedback.ShowDialogCore;
          Func<TextEditWindow, bool?> oldText = TextEditWindow.ShowTextDialog;
          Action<Window, Point> oldMove = DialogPlacement.MoveToPhysical;
          Func<MessageWindow, MessageResult> oldMessage = MdshoMessage.ShowWindow;
          Action<ShortcutViewModel> oldDeleted = ShortcutViewModel.NotesDeleted;
          ShortcutViewModel.NotesDeleted = TextEditWindow.CloseNotesOf;
          DialogPlacement.MoveToPhysical = (w, p) => { };
          WpfBridge.Connect();
          // The message about unsaved text is recorded instead of shown.
          MdshoMessage.ShowWindow = w => {
            if (w.FindName("ButtonCopyText") != null) {
              f.Told.Add(w);
              return MessageResult.OK;
            }
            return oldMessage(w);
          };
          ModalClickFeedback.ShowDialogCore = w => {
            f.Opened.Add(w);
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.ShowActivated = false;
            w.ShowInTaskbar = false;
            w.Left = w.Top = -10000;
            w.ContentRendered += (s, e) => {
              if (f.Steps.Count > 0) {
                w.Dispatcher.BeginInvoke(DispatcherPriority.Background, f.Steps.Dequeue());
              }
            };
            return w.ShowDialog();
          };
          TextEditWindow.ShowTextDialog = w => ModalClickFeedback.ShowDialogCore(w);
          bool returned = false, stuck = false;
          DispatcherTimer watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
          watchdog.Tick += (s, e) => {
            stuck = !returned;
            // A regression must fail the test, not hang it.
            foreach (Window w in f.Opened) {
              if (typeof(Window).GetField("_dispatcherFrame", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(w) is DispatcherFrame frame) {
                frame.Continue = false;
              }
            }
          };
          try {
            other.Show();
            f.View.Show();
            f.Button = button(f.App, f.Removed);
            f.Removed.RootShortcuts.Add(f.Button);
            WpfAppHost.Pump();
            foreach (Action<Fixture> step in steps) {
              f.Steps.Enqueue(() => step(f));
            }
            f.Steps.Enqueue(() => (remove ?? (x => x.Remove()))(f));
            watchdog.Start();
            first(f);
            returned = true;
            watchdog.Stop();
            WpfAppHost.Pump();
            WpfAppHost.Pump();
            Assert.False(stuck, "A dialog was destroyed with its owner: its ShowDialog never returned. Opened: " + string.Join(", ", f.Opened.Select(w => w.GetType().Name)));
            Assert.Empty(f.Steps);
            Assert.Equal(steps.Length + 1, f.Opened.Count);
            Assert.All(f.Opened, w => Assert.False(w.IsVisible, w.GetType().Name + " is still open"));
            Assert.False(f.View.IsVisible);
            Assert.True(IsWindowEnabled(new WindowInteropHelper(other).Handle), "The other panel stayed disabled.");
            Assert.False(ComponentDispatcher.IsThreadModal);
            check?.Invoke(f);
          } finally {
            watchdog.Stop();
            ShortcutViewModel.OpenRunCommandEditor = oldRun;
            ShortcutViewModel.OpenSnippetEditor = oldSnippet;
            ShortcutViewModel.OpenNoteEditor = oldNote;
            ModalClickFeedback.ShowDialogCore = oldCore;
            TextEditWindow.ShowTextDialog = oldText;
            DialogPlacement.MoveToPhysical = oldMove;
            MdshoMessage.ShowWindow = oldMessage;
            ShortcutViewModel.NotesDeleted = oldDeleted;
            foreach (MessageWindow w in f.Told) { w.Close(); }
            foreach (Window w in f.Opened.Where(w => w.IsVisible)) { w.Close(); }
            foreach (TextEditWindow w in TextEditWindow.OpenNoteWindows.ToList()) { w.Close(); }
            if (f.View.IsVisible) { f.View.Close(); }
            other.Close();
            WpfAppHost.Pump();
          }
        });
      }
    }

    private static ShortcutViewModel Command(AppViewModel app, PanelViewModel panel) {
      ShortcutViewModel command = ViewModelFactory.NewProcessCommandShortcut(app, null, panel);
      command.Name = "Ping";
      command.ProcessFileName = "cmd.exe";
      return command;
    }

    private static ShortcutViewModel Snippet(AppViewModel app, PanelViewModel panel) {
      ShortcutViewModel snippet = ViewModelFactory.NewSnippetShortcut(app, null, panel);
      snippet.Name = "Address";
      return snippet;
    }

    private static ShortcutViewModel Note(AppViewModel app, PanelViewModel panel) {
      ShortcutViewModel note = ViewModelFactory.NewNoteShortcut(app, null, panel);
      note.Name = "Ideas";
      return note;
    }

    private static void Prompt(Window owner) {
      Assert.Equal(MessageResult.No, MdshoMessage.Show(owner, "Title", "Question?", MessageIcon.Warning, MessageButtons.YesNo, MessageResult.No));
    }

    private static readonly Action<Fixture>[] Nothing = new Action<Fixture>[0];

    private static void Type(Fixture f, string text) {
      ((TextBox)f.Last<TextEditWindow>().FindName("TextComment")).Text = text;
    }

    private static string Heading(MessageWindow told) {
      return ((TextBlock)told.FindName("TextHeading")).Text;
    }

    // ---- Every modal window of a panel ----

    [Fact]
    public void Restore_over_Settings() {
      Run(Command, f => f.View.ShowSettingsWindow(), new Action<Fixture>[] { f => App.ShowRestoreWindow(f.Last<SettingsWindow>()) });
    }

    [Fact]
    public void A_prompt_over_Restore_over_Settings() {
      Run(Command, f => f.View.ShowSettingsWindow(), new Action<Fixture>[] {
        f => App.ShowRestoreWindow(f.Last<SettingsWindow>()),
        f => Assert.False(AppMessages.ConfirmRestore(f.Last<RestoreWindow>(), "Restore?"))
      });
    }

    [Fact]
    public void A_prompt_over_Settings() {
      Run(Command, f => f.View.ShowSettingsWindow(), new Action<Fixture>[] { f => Assert.False(SettingsWindow.ConfirmSyncSwitch(f.Last<SettingsWindow>(), "Switch?")) });
    }

    [Fact]
    public void Run_command() {
      Run(Command, f => RunCommandWindow.ShowFor(f.Button, false), Nothing, f => Assert.Empty(f.Told));
    }

    [Fact]
    public void Examples_and_a_prompt_over_Run_command() {
      Run(Command, f => RunCommandWindow.ShowFor(f.Button, false), new Action<Fixture>[] {
        f => ModalClickFeedback.ShowDialog(f.Last<RunCommandWindow>().CreateExamples()),
        f => Prompt(f.Last<RunCommandExamplesWindow>())
      });
    }

    [Fact]
    public void A_comment() {
      Run(Command, f => TextEditWindow.ShowCommentFor(f.Button), Nothing, f => Assert.Empty(f.Told));
    }

    [Fact]
    public void A_snippet_with_a_prompt_over_it() {
      Run(Snippet, f => TextEditWindow.ShowSnippetFor(f.Button), new Action<Fixture>[] { f => Prompt(f.Last<TextEditWindow>()) }, f => Assert.Empty(f.Told));
    }

    [Fact]
    public void A_prompt_over_the_panel() {
      Run(Command, f => Prompt(f.View), Nothing);
    }

    [Fact]
    public void Deleting_the_panel_is_asked_while_a_sync_deletes_it() {
      Run(Command, f => Assert.False(AppMessages.ConfirmDeletePanel(f.View, true)), Nothing);
    }

    [Fact]
    public void The_colours_of_a_note_the_sync_deletes() {
      Run(Note, f => {
        ColorsWindow colours = new ColorsWindow(f.Button) { Owner = OpenNote(f) };
        ModalClickFeedback.ShowDialog(colours);
      }, Nothing, f => Assert.Empty(TextEditWindow.OpenNoteWindows));
    }

    [Fact]
    public void A_note_the_panel_owns_stays_open_when_only_the_panel_window_closes() {
      Run(Note, f => {
        OpenNote(f);
        Prompt(f.View);
      }, Nothing, f => {
        TextEditWindow note = Assert.Single(TextEditWindow.OpenNoteWindows);
        Assert.True(note.IsVisible);
        Assert.Null(note.Owner);
      }, f => f.View.Close());
    }

    // A new note: its panel is the owner.
    private static TextEditWindow OpenNote(Fixture f) {
      Action<TextEditWindow> old = TextEditWindow.PlaceNoteWindow;
      TextEditWindow.PlaceNoteWindow = w => {
        w.Owner = f.View;
        w.ShowActivated = false;
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = w.Top = -10000;
      };
      try {
        TextEditWindow.ShowNoteFor(f.Button);
      } finally {
        TextEditWindow.PlaceNoteWindow = old;
      }
      return TextEditWindow.OpenNoteWindows.Single();
    }

    // ---- Typing ----

    private static void CopyFrom(MessageWindow told, string expected) {
      List<string> copied = new List<string>();
      Action<string> old = ErrorWindow.CopyText;
      ErrorWindow.CopyText = copied.Add;
      try {
        Button copy = (Button)told.FindName("ButtonCopyText");
        Assert.Equal("Copy text", copy.Content);
        copy.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, copy));
        Assert.Equal(expected, Assert.Single(copied).Replace("\r\n", "\n"));
      } finally {
        ErrorWindow.CopyText = old;
      }
    }

    [Fact]
    public void Typing_in_a_comment_whose_button_was_deleted_is_offered_to_copy() {
      Run(Command, f => TextEditWindow.ShowCommentFor(f.Button), Nothing, f => {
        MessageWindow told = Assert.Single(f.Told);
        Assert.Equal("The comment of 'Ping' could not be saved, because the button was deleted.", Heading(told));
        CopyFrom(told, "typed just now");
      }, f => {
        Type(f, "typed just now");
        f.Remove();
      });
    }

    [Fact]
    public void Typing_the_autosave_wrote_after_the_button_was_deleted_is_offered_too() {
      Run(Snippet, f => TextEditWindow.ShowSnippetFor(f.Button), Nothing, f => {
        MessageWindow told = Assert.Single(f.Told);
        Assert.Equal("The snippet of 'Address' could not be saved, because the button was deleted.", Heading(told));
        CopyFrom(told, "saved to nowhere");
      }, f => {
        DataStore.Shortcuts.Delete(f.Button.ID);
        Type(f, "saved to nowhere");
        Assert.True(f.Last<TextEditWindow>().SaveNoteNow());
        f.Remove();
      });
    }

    [Fact]
    public void Typing_in_a_comment_whose_button_is_still_there_is_saved() {
      // A clone closes under its comment: the button lives on in the panel.
      Run(Command, f => TextEditWindow.ShowCommentFor(f.Button), Nothing, f => {
        Assert.Empty(f.Told);
        Assert.Equal("typed just now", DataStore.Shortcuts.Get(f.Button.ID).Comment);
      }, f => {
        Type(f, "typed just now");
        f.View.Close();
      });
    }

    [Fact]
    public void A_comment_that_asks_whether_to_lose_its_typing_does_not_block_and_the_typing_is_offered() {
      // The save fails, the user closes the comment and gets the question; then the panel goes away.
      Run(Command, f => TextEditWindow.ShowCommentFor(f.Button), new Action<Fixture>[] {
        f => {
          Type(f, "typed just now");
          f.Db.Exec("CREATE TRIGGER fail BEFORE UPDATE ON Shortcuts BEGIN SELECT RAISE(ABORT, 'disk full'); END;");
          f.Last<TextEditWindow>().Close();
        }
      }, f => {
        MessageWindow told = Assert.Single(f.Told);
        Assert.StartsWith("The comment of 'Ping' could not be saved: ", Heading(told));
        CopyFrom(told, "typed just now");
      }, f => f.View.Close());
    }

    [Fact]
    public void Changes_in_Run_command_are_offered_to_copy() {
      Run(Command, f => RunCommandWindow.ShowFor(f.Button, false), Nothing, f => {
        MessageWindow told = Assert.Single(f.Told);
        Assert.Equal("The changes to 'Ping' were not saved, because the panel was closed.", Heading(told));
        CopyFrom(told, "cmd.exe\nping SRV02\nC:\\Work");
      }, f => {
        RunCommandViewModel vm = (RunCommandViewModel)f.Last<RunCommandWindow>().DataContext;
        vm.Arguments = "ping SRV02";
        vm.WorkingFolder = "C:\\Work";
        f.Remove();
      });
    }
  }
}
