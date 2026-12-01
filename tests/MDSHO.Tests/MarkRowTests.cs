using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A button's menu shows the mark colours right in the menu, in one row under a grey "Mark" title, so one click marks
  /// the button. The first, empty box removes the mark; the box of the current mark is outlined.
  /// </summary>
  public class MarkRowTests {

    private static readonly string[] Names = {
      "No mark", "Yellow mark", "Orange mark", "Red mark", "Green yellow mark", "Green mark", "Galazio mark", "Blue mark",
      "Blue violet mark", "White mark", "Black mark"
    };

    private static void WithMenu(Action<ShortcutViewModel, ContextMenu> check) {
      WpfAppHost.Run(() => {
        using (TempDb db = new TempDb()) {
          AppViewModel app = new AppViewModel();
          PanelViewModel win = app.AddPanel("TEST", 0, 0);
          ShortcutViewModel group = ViewModelFactory.NewGroupShortcut(app, null, win);
          win.RootShortcuts.Add(group);
          PanelView view = new PanelView(win) { ShowActivated = false, Left = -10000, Top = -10000 };
          try {
            view.Show();
            WpfAppHost.Pump();
            TreeView tree = (TreeView)view.FindName("TreeViewShortcuts");
            Button button = WpfAppHost.VisualDescendants<Button>(tree).First(b => b.DataContext == group);
            ContextMenu menu = button.ContextMenu;
            menu.PlacementTarget = button;
            check(group, menu);
          } finally {
            view.Close();
            WpfAppHost.Pump();
          }
        }
      });
    }

    private static void Open(ContextMenu menu) {
      menu.IsOpen = true;
      WpfAppHost.Pump();
    }

    private static MenuItem Item(ContextMenu menu, string tag) {
      return menu.Items.OfType<MenuItem>().Single(i => i.Tag as string == tag);
    }

    private static Button[] Boxes(ContextMenu menu) {
      return WpfAppHost.VisualDescendants<Button>(Item(menu, "MarkRow")).ToArray();
    }

    private static Button Box(ContextMenu menu, string name) {
      return Boxes(menu).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == name);
    }

    [Fact]
    public void Mark_is_a_grey_title_with_the_colours_in_one_row_under_it() {
      WithMenu((group, menu) => {
        Open(menu);
        MenuItem title = Item(menu, "MarkTitle");
        Assert.Equal("Mark", title.Header);
        Assert.False(title.IsEnabled);
        Assert.False(title.Focusable);
        Assert.Empty(title.Items);
        // The row comes right after the title.
        int at = menu.Items.IndexOf(title);
        Assert.Same(Item(menu, "MarkRow"), menu.Items[at + 1]);
        Assert.Equal(Names, Boxes(menu).Select(b => System.Windows.Automation.AutomationProperties.GetName(b)).ToArray());
        // One row: every box at the same height, left to right.
        double[] tops = Boxes(menu).Select(b => b.TranslatePoint(new Point(0, 0), Item(menu, "MarkRow")).Y).ToArray();
        Assert.All(tops, t => Assert.Equal(tops[0], t, 1));
        double[] lefts = Boxes(menu).Select(b => b.TranslatePoint(new Point(0, 0), Item(menu, "MarkRow")).X).ToArray();
        Assert.Equal(lefts.OrderBy(x => x).ToArray(), lefts);
      });
    }

    [Fact]
    public void One_click_on_a_colour_marks_the_button_and_closes_the_menu() {
      WithMenu((group, menu) => {
        Open(menu);
        ((IInvokeProvider)new ButtonAutomationPeer(Box(menu, "Blue mark")).GetPattern(PatternInterface.Invoke)).Invoke();
        WpfAppHost.Pump();
        Assert.True(group.ShowMark);
        Assert.Equal("#FF0000FF", group.MarkColor, ignoreCase: true);
        Assert.False(menu.IsOpen);
        Open(menu);
        ((IInvokeProvider)new ButtonAutomationPeer(Box(menu, "No mark")).GetPattern(PatternInterface.Invoke)).Invoke();
        WpfAppHost.Pump();
        Assert.False(group.ShowMark);
        Assert.False(menu.IsOpen);
      });
    }

    [Fact]
    public void The_galazio_mark_is_the_galazio_colour() {
      WithMenu((group, menu) => {
        Open(menu);
        Assert.Equal("#FF4DD0E1", (string)Box(menu, "Galazio mark").Tag, ignoreCase: true);
        ((IInvokeProvider)new ButtonAutomationPeer(Box(menu, "Galazio mark")).GetPattern(PatternInterface.Invoke)).Invoke();
        WpfAppHost.Pump();
        Assert.True(group.ShowMark);
        Assert.Equal("#FF4DD0E1", group.MarkColor, ignoreCase: true);
        Assert.False(menu.IsOpen);
      });
    }

    [Fact]
    public void The_box_of_the_current_mark_is_outlined() {
      WithMenu((group, menu) => {
        Open(menu);
        Assert.True(ColorRow.GetIsCurrent(Box(menu, "No mark")));
        Assert.Single(Boxes(menu), b => ColorRow.GetIsCurrent(b));
        menu.IsOpen = false;
        group.MarkShortcutCommand.Execute("#FF0000FF");
        Open(menu);
        Assert.True(ColorRow.GetIsCurrent(Box(menu, "Blue mark")));
        Assert.Single(Boxes(menu), b => ColorRow.GetIsCurrent(b));
        Assert.NotEqual(Box(menu, "Red mark").BorderBrush.ToString(), Box(menu, "Blue mark").BorderBrush.ToString());
      });
    }
  }
}
