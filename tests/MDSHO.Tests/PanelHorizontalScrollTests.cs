using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A long button name makes the panel scroll sideways. Clicking a button must leave that scroll where it is;
  /// a button out of sight above or below still scrolls into view.
  /// </summary>
  public class PanelHorizontalScrollTests {

    private const string LongName = "A very long button name that is much wider than this narrow panel, so it scrolls sideways";

    private static void WithPanel(int count, Action<PanelView, TreeView, ScrollViewer, ShortcutViewModel[]> check) {
      WpfAppHost.Run(() => {
        using (TempDb db = new TempDb()) {
          AppViewModel app = new AppViewModel();
          PanelViewModel win = app.AddPanel("TEST", 0, 0);
          win.Width = 220;
          win.Height = 220;
          ShortcutViewModel[] buttons = Enumerable.Range(0, count).Select(i => {
            ShortcutViewModel b = ViewModelFactory.NewGroupShortcut(app, null, win);
            b.Name = i == 1 ? LongName : "Button " + i;
            win.RootShortcuts.Add(b);
            return b;
          }).ToArray();
          PanelView view = new PanelView(win) { ShowActivated = false, Left = -10000, Top = -10000 };
          try {
            view.Show();
            WpfAppHost.Pump();
            view.Activate();
            WpfAppHost.Pump();
            TreeView tree = (TreeView)view.FindName("TreeViewShortcuts");
            ScrollViewer scroll = WpfAppHost.VisualDescendants<ScrollViewer>(tree).First();
            Assert.True(scroll.ScrollableWidth > 50, "the long name should make the panel scroll sideways");
            check(view, tree, scroll, buttons);
          } finally {
            view.Close();
            WpfAppHost.Pump();
          }
        }
      });
    }

    private static Button ButtonOf(TreeView tree, ShortcutViewModel shortcut) {
      return WpfAppHost.VisualDescendants<Button>(tree).First(b => b.Name == "ButtonShortcut" && b.DataContext == shortcut);
    }

    // What a mouse click does to a button: the press gives it focus, the release runs its Click.
    private static void Click(Button button) {
      button.Focus();
      WpfAppHost.Pump();
      ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
      WpfAppHost.Pump();
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(1.0)]
    public void Clicking_a_long_button_leaves_the_sideways_scroll_alone(double at) {
      WithPanel(3, (view, tree, scroll, buttons) => {
        // Another button is selected first, so the click changes the selection as well.
        Click(ButtonOf(tree, buttons[0]));
        scroll.ScrollToHorizontalOffset(Math.Round(scroll.ScrollableWidth * at));
        WpfAppHost.Pump();
        double before = scroll.HorizontalOffset;
        Click(ButtonOf(tree, buttons[1]));
        Assert.True(buttons[1].IsSelected);
        Assert.Equal(before, scroll.HorizontalOffset);
      });
    }

    [Fact]
    public void Clicking_a_short_button_leaves_the_sideways_scroll_alone() {
      WithPanel(3, (view, tree, scroll, buttons) => {
        scroll.ScrollToHorizontalOffset(scroll.ScrollableWidth);
        WpfAppHost.Pump();
        double before = scroll.HorizontalOffset;
        Click(ButtonOf(tree, buttons[2]));
        Assert.True(buttons[2].IsSelected);
        Assert.Equal(before, scroll.HorizontalOffset);
      });
    }

    [Fact]
    public void A_button_below_the_panel_still_scrolls_up_into_view() {
      WithPanel(30, (view, tree, scroll, buttons) => {
        scroll.ScrollToHorizontalOffset(0);
        scroll.ScrollToTop();
        WpfAppHost.Pump();
        TreeViewItem last = (TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(buttons[^1]);
        // Keyboard navigation moves focus to the item, which brings it into view.
        Assert.True(last.Focus());
        WpfAppHost.Pump();
        Assert.True(scroll.VerticalOffset > 0);
        Assert.Equal(scroll.ScrollableHeight, scroll.VerticalOffset);
        Assert.Equal(0, scroll.HorizontalOffset);
      });
    }
  }
}
