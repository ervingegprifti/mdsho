using System;
using System.Collections.Generic;
using System.Linq;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Blur and Unblur: what shows is the nearest own value going up from the button through its groups to its panel. A name
  /// blurred by itself stays blurred, and no move, paste, drag or copy uncovers a name.
  /// </summary>
  public class NameBlurRuleTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly AppViewModel app = new AppViewModel();
    private readonly PanelViewModel one;
    private readonly PanelViewModel two;

    public NameBlurRuleTests() {
      one = app.AddPanel("TEST", 0, 0);
      two = app.AddPanel("TEST", 0, 0);
    }

    public void Dispose() => db.Dispose();

    private ShortcutViewModel Note(PanelViewModel panel) {
      ShortcutViewModel note = ViewModelFactory.NewNoteShortcut(app, null, panel);
      panel.RootShortcuts.Add(note);
      return note;
    }

    private ShortcutViewModel Note(ShortcutViewModel group) {
      ShortcutViewModel note = ViewModelFactory.NewNoteShortcut(app, group, null);
      group.Children.Add(note);
      return note;
    }

    private ShortcutViewModel Group(PanelViewModel panel) {
      ShortcutViewModel group = ViewModelFactory.NewGroupShortcut(app, null, panel);
      panel.RootShortcuts.Add(group);
      return group;
    }

    private ShortcutViewModel Group(ShortcutViewModel parent) {
      ShortcutViewModel group = ViewModelFactory.NewGroupShortcut(app, parent, null);
      parent.Children.Add(group);
      return group;
    }

    private static void Drag(ShortcutViewModel item, ShortcutViewModel toGroup, PanelViewModel toPanel, int at = -1) {
      System.Collections.IList from = (System.Collections.IList)item.ParentShortcut?.Children ?? item.ParentPanel.RootShortcuts;
      System.Collections.IList to = (System.Collections.IList)toGroup?.Children ?? toPanel.RootShortcuts;
      ViewModelFactory.ApplyShortcutMove(from, to, at < 0 ? to.Count : at, toGroup, toPanel, new[] { item }, null);
    }

    // What the item shows, checked against what a restart would show, and its own value as stored.
    private static (bool Blurred, long Own) State(ShortcutViewModel item) {
      AppViewModel again = ViewModelFactory.CreateAppViewModel(System.IO.Path.GetTempPath());
      ShortcutViewModel reread = Assert.Single(again.FindButtons(item.ID));
      Assert.Equal(item.IsNameBlurred, reread.IsNameBlurred);
      Assert.Equal(item.NameBlur, reread.NameBlur);
      return (item.IsNameBlurred, item.NameBlur);
    }

    [Fact]
    public void Every_name_shows_at_first() {
      ShortcutViewModel inside = Note(Group(one));
      Assert.Equal((false, NameBlurs.NotSet), State(inside));
      Assert.False(one.IsNameBlurred);
      Assert.False(app.AreAllPanelsBlurred);
    }

    [Fact]
    public void Blur_on_a_button_covers_only_that_button() {
      ShortcutViewModel note = Note(one);
      ShortcutViewModel other = Note(one);
      note.SetNameBlurred(true);
      Assert.Equal((true, NameBlurs.Blurred), State(note));
      Assert.Equal((false, NameBlurs.NotSet), State(other));
      note.SetNameBlurred(false);
      Assert.Equal((false, NameBlurs.NotSet), State(note));
    }

    [Fact]
    public void Blur_on_a_group_covers_it_and_everything_inside() {
      ShortcutViewModel outer = Group(one);
      ShortcutViewModel inner = Group(outer);
      ShortcutViewModel deep = Note(inner);
      ShortcutViewModel beside = Note(one);
      outer.SetNameBlurred(true);
      Assert.All(new[] { outer, inner, deep }, s => Assert.True(State(s).Blurred));
      Assert.False(State(beside).Blurred);
      Assert.False(one.IsNameBlurred);
      outer.SetNameBlurred(false);
      Assert.All(new[] { outer, inner, deep }, s => Assert.Equal((false, NameBlurs.NotSet), State(s)));
    }

    [Fact]
    public void Blur_on_a_panel_covers_its_title_and_every_button_but_no_other_panel() {
      ShortcutViewModel deep = Note(Group(one));
      ShortcutViewModel elsewhere = Note(two);
      one.SetNameBlurred(true);
      Assert.True(one.IsNameBlurred);
      Assert.Equal(NameBlurs.Blurred, DataStore.Panels.Get(one.ID).NameBlur);
      Assert.Equal((true, NameBlurs.NotSet), State(deep));
      Assert.False(State(elsewhere).Blurred);
      Assert.False(two.IsNameBlurred);
    }

    [Fact]
    public void Unblur_on_one_button_shows_only_that_one_in_a_blurred_panel() {
      ShortcutViewModel group = Group(one);
      ShortcutViewModel note = Note(group);
      ShortcutViewModel other = Note(group);
      one.SetNameBlurred(true);
      note.SetNameBlurred(false);
      Assert.Equal((false, NameBlurs.Shown), State(note));
      Assert.True(State(group).Blurred && State(other).Blurred && one.IsNameBlurred);
      note.SetNameBlurred(true);
      Assert.True(State(note).Blurred);
    }

    [Fact]
    public void Unblur_on_a_group_in_a_blurred_panel_shows_the_group_and_its_buttons() {
      ShortcutViewModel group = Group(one);
      ShortcutViewModel note = Note(group);
      one.SetNameBlurred(true);
      group.SetNameBlurred(false);
      Assert.Equal((false, NameBlurs.Shown), State(group));
      Assert.Equal((false, NameBlurs.NotSet), State(note));
    }

    [Fact]
    public void A_button_blurred_by_itself_stays_blurred_after_its_panel_and_group_are_blurred_and_unblurred() {
      ShortcutViewModel group = Group(one);
      ShortcutViewModel own = Note(group);
      ShortcutViewModel plain = Note(group);
      own.SetNameBlurred(true);
      one.SetNameBlurred(true);
      one.SetNameBlurred(false);
      Assert.Equal((true, NameBlurs.Blurred), State(own));
      Assert.False(State(plain).Blurred);
      group.SetNameBlurred(true);
      group.SetNameBlurred(false);
      Assert.True(State(own).Blurred);
      Assert.False(State(plain).Blurred || State(group).Blurred);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Blur_and_Unblur_on_a_panel_or_group_forget_what_was_shown_inside(bool blur) {
      ShortcutViewModel group = Group(one);
      ShortcutViewModel note = Note(group);
      one.SetNameBlurred(true);
      note.SetNameBlurred(false);
      one.SetNameBlurred(blur);
      Assert.Equal((blur, NameBlurs.NotSet), State(note));
      one.SetNameBlurred(true);
      note.SetNameBlurred(false);
      group.SetNameBlurred(blur);
      Assert.Equal((blur, NameBlurs.NotSet), State(note));
    }

    [Fact]
    public void All_panels_blurs_the_rest_while_any_shows_and_shows_all_only_when_all_are_blurred() {
      ShortcutViewModel own = Note(two);
      ShortcutViewModel plain = Note(two);
      own.SetNameBlurred(true);
      one.SetNameBlurred(true);
      Assert.False(app.AreAllPanelsBlurred);
      app.SetAllPanelsBlurred(true);
      Assert.True(app.AreAllPanelsBlurred && one.IsNameBlurred && two.IsNameBlurred && State(plain).Blurred);
      app.SetAllPanelsBlurred(false);
      Assert.False(app.AreAllPanelsBlurred || one.IsNameBlurred || two.IsNameBlurred || State(plain).Blurred);
      Assert.True(State(own).Blurred);
    }

    [Fact]
    public void A_new_panel_starts_blurred_only_while_all_panels_are() {
      one.SetNameBlurred(true);
      Assert.False(app.AddPanel("TEST", 0, 0).IsNameBlurred);
      app.SetAllPanelsBlurred(true);
      PanelViewModel late = app.AddPanel("TEST", 0, 0);
      Assert.True(late.IsNameBlurred);
      Assert.Equal(NameBlurs.Blurred, DataStore.Panels.Get(late.ID).NameBlur);
    }

    [Fact]
    public void A_new_button_in_a_blurred_panel_or_group_is_blurred_and_shows_when_that_is_unblurred() {
      ShortcutViewModel group = Group(one);
      group.SetNameBlurred(true);
      ShortcutViewModel note = Note(group);
      Assert.Equal((true, NameBlurs.NotSet), State(note));
      two.SetNameBlurred(true);
      Assert.True(State(Note(two)).Blurred);
      group.SetNameBlurred(false);
      Assert.False(State(note).Blurred);
    }

    [Fact]
    public void A_clone_follows_its_panel() {
      ShortcutViewModel note = Note(one);
      one.ClonePanel("S2", 0, 0);
      PanelViewModel clone = one.Clones.Single();
      clone.SetNameBlurred(true);
      Assert.True(one.IsNameBlurred && clone.IsNameBlurred && State(note).Blurred);
      Assert.Same(note, clone.RootShortcuts.Single());
      one.SetNameBlurred(false);
      Assert.False(one.IsNameBlurred || clone.IsNameBlurred || State(note).Blurred);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_button_dragged_or_pasted_out_of_a_blurred_place_stays_blurred(bool paste) {
      ShortcutViewModel fromPanel = Note(one);
      ShortcutViewModel group = Group(one);
      ShortcutViewModel fromGroup = Note(group);
      one.SetNameBlurred(true);
      foreach (ShortcutViewModel item in new[] { fromPanel, fromGroup }) {
        if (paste) {
          item.CutShortcutCommand.Execute(null);
          two.PasteShortcutCommand.Execute(null);
        } else {
          Drag(item, null, two);
        }
        Assert.Same(two, item.ParentPanel);
        Assert.Equal((true, NameBlurs.Blurred), State(item));
      }
    }

    [Fact]
    public void A_moved_group_stays_blurred_with_all_inside_and_a_shown_button_in_it_stays_shown() {
      ShortcutViewModel group = Group(one);
      ShortcutViewModel inside = Note(group);
      ShortcutViewModel shown = Note(group);
      one.SetNameBlurred(true);
      shown.SetNameBlurred(false);
      Drag(group, null, two);
      Assert.Equal((true, NameBlurs.Blurred), State(group));
      Assert.Equal((true, NameBlurs.NotSet), State(inside));
      Assert.Equal((false, NameBlurs.Shown), State(shown));
    }

    [Fact]
    public void A_shown_button_moved_into_a_blurred_place_is_blurred() {
      ShortcutViewModel plain = Note(two);
      ShortcutViewModel group = Group(one);
      ShortcutViewModel shown = Note(one);
      one.SetNameBlurred(true);
      shown.SetNameBlurred(false);
      Drag(plain, null, one);
      Assert.Equal((true, NameBlurs.NotSet), State(plain));
      Drag(shown, group, null);
      Assert.Equal((true, NameBlurs.NotSet), State(shown));
      // A shown button that leaves for a panel that shows its names needs no value of its own.
      shown.SetNameBlurred(false);
      Drag(shown, null, two);
      Assert.Equal((false, NameBlurs.NotSet), State(shown));
    }

    [Fact]
    public void A_shown_button_that_only_changes_place_in_its_list_stays_shown() {
      ShortcutViewModel shown = Note(one);
      Note(one);
      one.SetNameBlurred(true);
      shown.SetNameBlurred(false);
      Drag(shown, null, one);
      Assert.Same(shown, one.RootShortcuts.Last());
      Assert.Equal((false, NameBlurs.Shown), State(shown));
    }

    [Fact]
    public void A_copy_of_a_blurred_group_stays_blurred_where_names_show() {
      ShortcutViewModel group = Group(one);
      ShortcutViewModel own = Note(group);
      Note(group);
      own.SetNameBlurred(true);
      ShortcutViewModel shown = Note(group);
      one.SetNameBlurred(true);
      shown.SetNameBlurred(false);
      group.CopyShortcutCommand.Execute(null);
      two.PasteShortcutCommand.Execute(null);
      ShortcutViewModel copy = two.RootShortcuts.Single();
      Assert.Equal((true, NameBlurs.Blurred), State(copy));
      Assert.Equal(new[] { (true, NameBlurs.Blurred), (true, NameBlurs.NotSet), (false, NameBlurs.Shown) }, copy.Children.Select(State));
      Assert.Equal((true, NameBlurs.NotSet), State(group));
    }

    [Fact]
    public void A_copy_of_a_shown_button_follows_where_it_lands() {
      ShortcutViewModel note = Note(two);
      note.CopyShortcutCommand.Execute(null);
      two.PasteShortcutCommand.Execute(null);
      Assert.Equal((false, NameBlurs.NotSet), State(two.RootShortcuts.Last()));
      one.SetNameBlurred(true);
      note.CopyShortcutCommand.Execute(null);
      one.PasteShortcutCommand.Execute(null);
      Assert.Equal((true, NameBlurs.NotSet), State(one.RootShortcuts.Last()));
    }

    [Fact]
    public void Everything_that_follows_the_changed_item_is_told_once() {
      ShortcutViewModel group = Group(one);
      ShortcutViewModel note = Note(group);
      List<string> raised = new List<string>();
      note.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(ShortcutViewModel.IsNameBlurred)) { raised.Add("note"); } };
      one.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(PanelViewModel.IsNameBlurred)) { raised.Add("panel"); } };
      one.SetNameBlurred(true);
      Assert.Equal(new[] { "note", "panel" }, raised.OrderBy(r => r));
      raised.Clear();
      Drag(group, null, two);
      Assert.Contains("note", raised);
    }

    [Fact]
    public void A_failed_save_leaves_the_names_as_they_were() {
      ShortcutViewModel note = Note(one);
      db.Exec("CREATE TRIGGER StopBlur BEFORE UPDATE OF NameBlur ON Shortcuts BEGIN SELECT RAISE(ABORT, 'stopped'); END;");
      Assert.ThrowsAny<Exception>(() => note.SetNameBlurred(true));
      Assert.Equal((false, NameBlurs.NotSet), State(note));
    }

    [Fact]
    public void After_a_sync_that_moved_a_button_the_reloaded_panels_follow_the_saved_blur() {
      ShortcutViewModel note = Note(one);
      one.SetNameBlurred(true);
      // As the sync engine leaves it: moved, and marked so it stays blurred.
      DataStore.Shortcuts.UpdateParentShortcutIDAndParentWindowID(note.ID, null, two.ID);
      DataStore.Shortcuts.UpdateNameBlur(note.ID, NameBlurs.Blurred);
      SyncResult result = new SyncResult();
      result.ChangedPanels.Add(one.ID);
      result.ChangedPanels.Add(two.ID);
      app.ApplySync(result, w => { }, w => { });
      Assert.Empty(one.RootShortcuts);
      Assert.Equal((true, NameBlurs.Blurred), State(two.RootShortcuts.Single()));
      Assert.True(one.IsNameBlurred);
    }
  }
}
