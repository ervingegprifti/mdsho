using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The panel menus as the owner approved them (2.2.2): most-used items first, related items under grey titles, settings
  /// near the end, Delete and Exit last, and "panel" for MDSHO's own windows. One test per kind of button checks the
  /// visible items of its menu in order.
  /// </summary>
  public class PanelMenuLayoutTests {

    // ---- Helpers ----

    // A separator shows as "-", the mark colour row as "(row)", any other item as its text.
    private static string Describe(object item) {
      if (item is Separator) { return "-"; }
      MenuItem m = (MenuItem)item;
      return m.Header as string ?? "(row)";
    }

    private static List<string> Visible(ItemsControl menu) {
      return menu.Items.Cast<object>().Where(i => !(i is FrameworkElement e) || e.Visibility != Visibility.Collapsed).Select(Describe).ToList();
    }

    /// <summary>A real panel off screen over a temp database, with the window menu bound as opening it does.</summary>
    private static void WithTitleMenu(bool clone, bool twoPanels, Action<ContextMenu, PanelView> check) {
      using (TempDb db = new TempDb()) {
        WpfAppHost.Run(() => {
          AppViewModel app = new AppViewModel();
          PanelViewModel w = app.AddPanel("TEST", 100, 100);
          if (twoPanels) { app.AddPanel("SECOND", 200, 200); }
          if (clone) {
            w.ClonePanel("TEST", 0, 0);
            w = w.Clones[0];
          }
          PanelView view = new PanelView(w) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
          view.Show();
          try {
            WpfAppHost.Pump();
            ContextMenu menu = ((FrameworkElement)view.FindName("GridHeader")).ContextMenu;
            menu.DataContext = view.DataContext; // what opening the menu does: its items bind to the panel
            WpfAppHost.Pump();
            view.UpdateHeaderMenuItems();
            check(menu, view);
          } finally {
            view.Close();
          }
        });
      }
    }

    // ---- Panel title menu ----

    [Fact]
    public void The_title_menu_of_a_main_panel_has_this_panel_then_all_panels_then_settings_and_delete_and_exit_last() {
      WithTitleMenu(false, true, (menu, view) => {
        Assert.Equal(new[] {
          "This panel", "Rename panel", "Blur", "Change colours...", "Dock left", "Dock right", "Keep on top", "Clone to all screens", "-",
          "All panels", "New panel", "Blur", "Bring panels to this screen", "Bring other windows to this screen", "-",
          "Settings...", "MDSHO", "-",
          "Delete panel...", "Restart MDSHO", "Exit MDSHO"
        }, Visible(menu));
      });
    }

    [Fact]
    public void The_last_panel_has_no_delete_and_no_doubled_separator() {
      WithTitleMenu(false, false, (menu, view) => {
        List<string> items = Visible(menu);
        Assert.Equal(new[] { "Settings...", "MDSHO", "-", "Restart MDSHO", "Exit MDSHO" }, items.Skip(items.IndexOf("Settings...")).ToArray());
      });
    }

    [Fact]
    public void A_clone_has_close_this_clone_where_delete_is_and_no_clone_to_all_screens() {
      WithTitleMenu(true, true, (menu, view) => {
        Assert.Equal(new[] {
          "This panel", "Rename panel", "Blur", "Change colours...", "Dock left", "Dock right", "Keep on top", "-",
          "All panels", "New panel", "Blur", "Bring panels to this screen", "Bring other windows to this screen", "-",
          "Settings...", "MDSHO", "-",
          "Close this clone", "Restart MDSHO", "Exit MDSHO"
        }, Visible(menu));
      });
    }

    [Fact]
    public void Restart_has_no_icon_in_the_title_menu() {
      WithTitleMenu(false, true, (menu, view) => {
        MenuItem restart = menu.Items.OfType<MenuItem>().Single(i => i.Name == "MenuItemHeaderRestartMdsho");
        Assert.Null(restart.Icon);
      });
    }

    [Fact]
    public void Restart_in_the_title_menu_calls_the_restart_action() {
      WithTitleMenu(false, true, (menu, view) => {
        int calls = 0;
        view.RestartMdsho = () => calls++;
        MenuItem restart = menu.Items.OfType<MenuItem>().Single(i => i.Name == "MenuItemHeaderRestartMdsho");
        restart.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, restart));
        Assert.Equal(1, calls);
      });
    }

    [Fact]
    public void The_MDSHO_submenu_has_rate_share_support_then_browse_whats_new_and_about() {
      WithTitleMenu(false, false, (menu, view) => {
        MenuItem mdsho = (MenuItem)view.FindName("MenuItemHeaderMdsho");
        Assert.Same(menu, mdsho.Parent);
        Assert.Equal(new[] { "Rate...", "Share...", "Support MDSHO...", "-", "Browse app data", "What's new", "About" }, Visible(mdsho));
        foreach (string name in new[] { "MenuItemHeaderRate", "MenuItemHeaderShare", "MenuItemHeaderSupport", "MenuItemHeaderBrowseAppData", "MenuItemHeaderWhatsNew", "MenuItemHeaderAbout" }) {
          Assert.Same(mdsho, ((MenuItem)view.FindName(name)).Parent);
        }
      });
    }

    [Theory]
    [InlineData("ThisPanelTitle", "This panel")]
    [InlineData("AllPanelsTitle", "All panels")]
    public void The_group_titles_are_grey_and_cannot_be_chosen(string tag, string text) {
      WithTitleMenu(false, false, (menu, view) => {
        MenuItem title = menu.Items.OfType<MenuItem>().Single(i => i.Tag as string == tag);
        Assert.Equal(text, title.Header);
        Assert.False(title.IsEnabled);
        Assert.False(title.Focusable);
        Assert.Equal(FontWeights.SemiBold, title.FontWeight);
        Assert.Null(title.Icon);
      });
    }

    // ---- Button menus ----

    private static readonly string[] Tail = { "Blur", "-", "Mark", "(row)", "-", "Cut", "Copy", "Paste", "Duplicate", "-", "Delete" };

    /// <summary>A panel with one button of the kind <paramref name="make"/> makes; gives that button's menu, bound to it.</summary>
    private static void WithButtonMenu(Func<AppViewModel, PanelViewModel, ShortcutViewModel> make, Action<ShortcutViewModel, ContextMenu> check) {
      WpfAppHost.Run(() => {
        using (TempDb db = new TempDb()) {
          AppViewModel app = new AppViewModel();
          PanelViewModel win = app.AddPanel("TEST", 0, 0);
          ShortcutViewModel shortcut = make(app, win);
          win.RootShortcuts.Add(shortcut);
          PanelView view = new PanelView(win) { ShowActivated = false, Left = -10000, Top = -10000 };
          try {
            view.Show();
            WpfAppHost.Pump();
            TreeView tree = (TreeView)view.FindName("TreeViewShortcuts");
            ContextMenu menu = WpfAppHost.VisualDescendants<Button>(tree).First(b => b.DataContext == shortcut).ContextMenu;
            menu.DataContext = shortcut;
            WpfAppHost.Pump();
            check(shortcut, menu);
          } finally {
            view.Close();
            WpfAppHost.Pump();
          }
        }
      });
    }

    private static void AssertMenu(Func<AppViewModel, PanelViewModel, ShortcutViewModel> make, params string[] head) {
      WithButtonMenu(make, (shortcut, menu) => Assert.Equal(head.Concat(Tail).ToArray(), Visible(menu).ToArray()));
    }

    [Fact]
    public void A_group_menu_has_new_items_first() {
      AssertMenu((app, win) => ViewModelFactory.NewGroupShortcut(app, null, win),
        "New group", "New command", "New note", "New snippet", "New hotkey", "-", "Comment...", "-", "Rename");
    }

    [Fact]
    public void A_run_command_menu_has_edit_comment_and_copy_first() {
      AssertMenu((app, win) => ViewModelFactory.NewProcessCommandShortcut(app, null, win),
        "Edit run command...", "Comment...", "Copy command text", "-", "Rename", "Set name the same as value");
    }

    [Fact]
    public void A_snippet_menu_has_edit_comment_and_copy_first() {
      AssertMenu((app, win) => ViewModelFactory.NewSnippetShortcut(app, null, win),
        "Edit snippet...", "Comment...", "Copy snippet text", "-", "Rename", "Set name the same as value");
    }

    [Fact]
    public void A_link_menu_has_comment_and_copy_target_first() {
      AssertMenu((app, win) => ViewModelFactory.NewShortcut(app, null, win, "notepad", @"C:\Windows\notepad.exe", ".exe", ""),
        "Comment...", "Copy target", "-", "Rename", "Set name the same as target");
    }

    [Fact]
    public void A_note_menu_has_edit_note_first_then_comment() {
      AssertMenu((app, win) => ViewModelFactory.NewNoteShortcut(app, null, win),
        "Edit note...", "Comment...", "-", "Rename");
    }

    [Fact]
    public void The_run_command_items_use_their_commands() {
      WithButtonMenu((app, win) => ViewModelFactory.NewProcessCommandShortcut(app, null, win), (shortcut, menu) => {
        MenuItem copy = menu.Items.OfType<MenuItem>().Single(i => i.Header as string == "Copy command text");
        Assert.Same(shortcut.CopyCommandTextCommand, copy.Command);
        MenuItem setName = menu.Items.OfType<MenuItem>().Single(i => i.Header as string == "Set name the same as value");
        Assert.Same(shortcut.SetNameTheSameAsValueCommand, setName.Command);
      });
    }
  }
}
