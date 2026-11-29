using System;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// "Set name the same as value" on a run command (2.2.2): it names the button after its command line, as the tooltip
  /// and Copy command text show it, the same way the snippet item uses the snippet text.
  /// </summary>
  public class SetNameFromCommandTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly Action<ShortcutViewModel, bool> oldEditor = ShortcutViewModel.OpenRunCommandEditor;
    private readonly AppViewModel app = new AppViewModel();
    private readonly DesktopWindowViewModel win;

    public SetNameFromCommandTests() {
      ShortcutViewModel.OpenRunCommandEditor = (s, isNew) => { };
      win = app.AddWindow("TEST", 0, 0);
    }
    public void Dispose() {
      ShortcutViewModel.OpenRunCommandEditor = oldEditor;
      db.Dispose();
    }

    private ShortcutViewModel Group(string name) {
      ShortcutViewModel g = ViewModelFactory.NewGroupShortcut(app, null, win);
      win.RootShortcuts.Add(g);
      g.Name = name;
      return g;
    }
    private ShortcutViewModel Command(ShortcutViewModel parent, string fileName, string arguments) {
      ShortcutViewModel s = ViewModelFactory.NewProcessCommandShortcut(app, parent, parent == null ? win : null);
      (parent == null ? win.RootShortcuts : parent.Children).Add(s);
      s.ProcessFileName = fileName;
      s.ProcessArguments = arguments;
      return s;
    }

    [Fact]
    public void A_run_command_shows_set_name_the_same_as_value() {
      Assert.True(Command(null, "cmd.exe", "/K dir").ShowSetNameTheSameAsValue);
    }

    [Fact]
    public void Groups_links_and_notes_do_not_show_it() {
      Assert.False(Group("G").ShowSetNameTheSameAsValue);
      ShortcutViewModel link = ViewModelFactory.NewShortcut(app, null, win, "n", @"C:\Windows\notepad.exe", ".exe", "");
      Assert.False(link.ShowSetNameTheSameAsValue);
      Assert.False(ViewModelFactory.NewNoteShortcut(app, null, win).ShowSetNameTheSameAsValue);
    }

    [Fact]
    public void It_renames_a_run_command_to_its_command_line_with_the_group_values_filled_in() {
      ShortcutViewModel cmd = Command(Group("Prod {SRV01}"), "cmd.exe", "/K ping {=1}");
      Assert.True(cmd.SetNameTheSameAsValueCommand.CanExecute(null));
      cmd.SetNameTheSameAsValueCommand.Execute(null);
      Assert.Equal("cmd.exe /K ping SRV01", cmd.Name);
      Assert.Equal(cmd.CommandLineText, cmd.Name);
    }

    [Fact]
    public void An_empty_command_keeps_its_name_and_the_item_is_disabled() {
      ShortcutViewModel cmd = Command(null, "", "");
      cmd.Name = "Keep";
      Assert.False(cmd.SetNameTheSameAsValueCommand.CanExecute(null));
      cmd.SetNameTheSameAsValueCommand.Execute(null);
      Assert.Equal("Keep", cmd.Name);
    }

    [Fact]
    public void The_item_is_enabled_once_the_command_gets_a_program() {
      ShortcutViewModel cmd = Command(null, "", "");
      bool changed = false;
      cmd.SetNameTheSameAsValueCommand.CanExecuteChanged += (s, e) => changed = true;
      cmd.ProcessFileName = "notepad.exe";
      Assert.True(changed);
      Assert.True(cmd.SetNameTheSameAsValueCommand.CanExecute(null));
    }
  }
}
