using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>Duplicate in a button's menu (Ctrl+D): a copy right below the button, in panels and their clones.</summary>
  public class DuplicateButtonTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly AppViewModel app = new AppViewModel();
    private readonly PanelViewModel win;

    public DuplicateButtonTests() { win = app.AddPanel("TEST", 0, 0); }
    public void Dispose() { db.Dispose(); }

    private ShortcutViewModel Group(string name, ShortcutViewModel parent = null) {
      ShortcutViewModel g = ViewModelFactory.NewGroupShortcut(app, parent, parent == null ? win : null);
      g.Name = name;
      (parent?.Children ?? win.RootShortcuts).Add(g);
      return g;
    }
    private static string[] Names(IEnumerable<ShortcutViewModel> list) => list.Select(s => s.Name).ToArray();
    private string[] SavedRoots() => DataStore.Shortcuts.GetRoots(win.ID).Select(s => s.Name).ToArray();

    [Fact]
    public void The_copy_goes_right_below_and_keeps_its_place_in_the_database() {
      ShortcutViewModel a = Group("a");
      Group("b");
      Group("c");
      a.DuplicateShortcutCommand.Execute(null);
      Assert.Equal(new[] { "a", "a", "b", "c" }, Names(win.RootShortcuts));
      Assert.Same(a, win.RootShortcuts[0]);
      Assert.NotEqual(a.ID, win.RootShortcuts[1].ID);
      Assert.NotEqual(a.Guid, win.RootShortcuts[1].Guid);
      Assert.Equal(win.RootShortcuts.Select(s => s.ID), DataStore.Shortcuts.GetRoots(win.ID).Select(s => s.ID));
    }

    [Fact]
    public void The_others_do_not_count_as_changed() {
      ShortcutViewModel a = Group("a");
      Group("b");
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5, ChangedBy = 'other-pc'");
      a.DuplicateShortcutCommand.Execute(null);
      Assert.Equal(3, win.RootShortcuts.Count);
      Assert.Equal(2, db.Scalar("SELECT COUNT(*) FROM Shortcuts WHERE ChangedAt = 5 AND ChangedBy = 'other-pc'"));
    }

    [Fact]
    public void A_group_is_copied_with_everything_in_it_and_stays_in_its_group() {
      ShortcutViewModel top = Group("top"), inner = Group("inner", top);
      Group("last", top);
      Group("leaf", inner);
      inner.DuplicateShortcutCommand.Execute(null);
      Assert.Equal(new[] { "inner", "inner", "last" }, Names(top.Children));
      Assert.Equal(new[] { "leaf" }, Names(top.Children[1].Children));
      Assert.Same(top, top.Children[1].ParentShortcut);
      Assert.NotEqual(inner.Children[0].ID, top.Children[1].Children[0].ID);
      Assert.Single(win.RootShortcuts);
    }

    [Fact]
    public void A_note_keeps_its_text_mark_and_comment() {
      ShortcutViewModel top = Group("top");
      top.NewNoteShortcutCommand.Execute(null);
      ShortcutViewModel note = top.Children.Single();
      note.SaveNoteText("hello");
      note.MarkShortcutCommand.Execute("#FFFF0000");
      note.DuplicateShortcutCommand.Execute(null);
      Shortcut saved = DataStore.Shortcuts.Get(top.Children[1].ID);
      Assert.Equal((1L, "hello", 1L, "#FFFF0000"), (saved.IsNote, saved.NoteText, saved.IsMarked, saved.MarkColor));
    }

    [Fact]
    public void The_shortcut_file_is_copied_too() {
      List<ShortcutViewModel> made = new List<ShortcutViewModel>();
      string file = Path.Combine(db.Folder, "a.txt");
      File.WriteAllText(file, "x");
      IShellLinkWriter old = ShortcutFileService.LinkWriter;
      ShortcutFileService.LinkWriter = new MDSHO.Infrastructure.ShellLinkWriter();
      try {
        win.AddDroppedFiles(new[] { file }, null, win, made);
      } finally {
        ShortcutFileService.LinkWriter = old;
      }
      win.RootShortcuts.Add(made[0]);
      made[0].DuplicateShortcutCommand.Execute(null);
      ShortcutViewModel copy = win.RootShortcuts[1];
      Assert.NotEqual(made[0].Guid, copy.Guid);
      Assert.Equal(File.ReadAllBytes(Paths.GetShortcutFilePath(made[0].Guid, made[0].Ext)), File.ReadAllBytes(Paths.GetShortcutFilePath(copy.Guid, copy.Ext)));
    }

    [Fact]
    public void In_a_clone_the_copy_shows_in_the_panel_and_the_clone() {
      ShortcutViewModel a = Group("a");
      Group("b");
      win.ClonePanel("SCREEN2", 0, 0);
      PanelViewModel clone = win.Clones.Single();
      Assert.True(clone.HandleKey(ShortcutKey.D, ShortcutModifiers.Control, a, false));
      Assert.Equal(new[] { "a", "a", "b" }, Names(win.RootShortcuts));
      Assert.Equal(new[] { "a", "a", "b" }, Names(clone.RootShortcuts));
      Assert.Equal(new[] { "a", "a", "b" }, SavedRoots());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_was_cut_or_copied_stays_ready_to_paste(bool cut) {
      ShortcutViewModel a = Group("a"), b = Group("b"), target = Group("target");
      (cut ? a.CutShortcutCommand : a.CopyShortcutCommand).Execute(null);
      b.DuplicateShortcutCommand.Execute(null);
      Assert.Equal(new[] { "a", "b", "b", "target" }, Names(win.RootShortcuts));
      target.PasteShortcutCommand.Execute(null);
      Assert.Equal(new[] { "a" }, Names(target.Children));
      Assert.Equal(!cut, win.RootShortcuts.Contains(a));
    }

    [Fact]
    public void Ctrl_D_does_nothing_without_a_button_or_while_renaming() {
      ShortcutViewModel a = Group("a");
      Assert.False(win.HandleKey(ShortcutKey.D, ShortcutModifiers.Control, null, false));
      Assert.False(win.HandleKey(ShortcutKey.D, ShortcutModifiers.None, a, false));
      Assert.False(win.HandleKey(ShortcutKey.D, ShortcutModifiers.Control, a, true));
      Assert.Single(win.RootShortcuts);
      Assert.Equal(ShortcutKey.D, MDSHO.Helpers.KeyInput.ToShortcutKey(System.Windows.Input.Key.D));
    }

    [Fact]
    public void A_failed_copy_leaves_nothing_behind() {
      ShortcutViewModel top = Group("top");
      Group("leaf", top);
      db.Exec("CREATE TRIGGER no_copy BEFORE INSERT ON Shortcuts WHEN NEW.Name = 'leaf' BEGIN SELECT RAISE(ABORT, 'no'); END;");
      Assert.ThrowsAny<Exception>(() => app.DuplicateShortcut(top));
      Assert.Single(win.RootShortcuts);
      Assert.Equal(2, db.Scalar("SELECT COUNT(*) FROM Shortcuts"));
    }
  }
}
