using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MDSHO.Common;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>Hotkey buttons on screen (off screen here): the panel and group menus, the button's menu and K icon, and the Edit hotkey window.</summary>
  public class HotkeyButtonViewTests {

    private sealed class Fixture {
      public AppViewModel App;
      public PanelViewModel Win;
      public ShortcutViewModel Group;
      public ShortcutViewModel Button;
    }

    private static readonly IReadOnlyList<RunningApp> Running = new[] { new RunningApp(@"C:\Tools\scrcpy\scrcpy.exe", 1) };

    private static void WithHotkey(Action<Fixture> body) {
      WpfAppHost.Run(() => {
        Action<ShortcutViewModel, bool> oldEditor = ShortcutViewModel.OpenHotkeyEditor;
        ShortcutViewModel.OpenHotkeyEditor = (s, n) => { };
        try {
          using (TempDb db = new TempDb()) {
            Fixture f = new Fixture();
            f.App = new AppViewModel();
            f.Win = f.App.AddPanel("TEST", 0, 0);
            f.Group = ViewModelFactory.NewGroupShortcut(f.App, null, f.Win);
            f.Win.RootShortcuts.Add(f.Group);
            f.Group.NewHotkeyShortcutCommand.Execute(null);
            f.Button = f.Group.Children.Single();
            f.Button.Name = "Phone screen off";
            f.Button.SaveHotkey(new HotkeyButton("Alt+O", "scrcpy.exe", "", HotkeyWhenClosed.TellMe, @"C:\Tools\scrcpy\scrcpy.exe"));
            body(f);
          }
        } finally {
          ShortcutViewModel.OpenHotkeyEditor = oldEditor;
        }
      });
    }

    private static void WithView(Fixture f, Action<PanelView> body) {
      PanelView view = new PanelView(f.Win) { ShowActivated = false, Left = -10000, Top = -10000 };
      try {
        view.Show();
        WpfAppHost.Pump();
        f.Group.IsGroupExpanded = true;
        WpfAppHost.Pump();
        body(view);
      } finally {
        view.Close();
        WpfAppHost.Pump();
      }
    }

    private static string Describe(object item) {
      return item is Separator ? "-" : item is MenuItem m ? m.Header as string ?? "(item)" : item.ToString();
    }

    private static List<object> Visible(ContextMenu menu) {
      return menu.Items.Cast<object>().Where(i => !(i is FrameworkElement e) || e.Visibility != Visibility.Collapsed).ToList();
    }

    private static Button ButtonOf(PanelView view, ShortcutViewModel shortcut) {
      TreeView tree = (TreeView)view.FindName("TreeViewShortcuts");
      TreeViewItem item = WpfAppHost.VisualDescendants<TreeViewItem>(tree).Single(i => i.DataContext == shortcut);
      return WpfAppHost.VisualDescendants<Button>(item).First(b => b.DataContext == shortcut);
    }

    private static ContextMenu MenuOf(PanelView view, ShortcutViewModel shortcut) {
      TreeView tree = (TreeView)view.FindName("TreeViewShortcuts");
      TreeViewItem item = WpfAppHost.VisualDescendants<TreeViewItem>(tree).Single(i => i.DataContext == shortcut);
      ContextMenu menu = WpfAppHost.VisualDescendants<Button>(item).First(b => b.DataContext == shortcut).ContextMenu;
      menu.DataContext = shortcut;
      WpfAppHost.Pump();
      return menu;
    }

    // A menu item's icon binds only once its menu is open, as on screen.
    private static string IconText(ContextMenu menu, UIElement target, MenuItem item) {
      menu.PlacementTarget = target;
      menu.IsOpen = true;
      WpfAppHost.Pump();
      try {
        return ((TextBlock)item.Icon).Text;
      } finally {
        menu.IsOpen = false;
        WpfAppHost.Pump();
      }
    }

    [Fact]
    public void The_panel_menu_has_new_hotkey_after_new_snippet_with_the_K() {
      WithHotkey(f => WithView(f, view => {
        ContextMenu menu = ((TreeView)view.FindName("TreeViewShortcuts")).ContextMenu;
        menu.DataContext = f.Win;
        WpfAppHost.Pump();
        List<object> visible = Visible(menu);
        List<string> names = visible.Select(Describe).ToList();
        MenuItem item = Assert.IsType<MenuItem>(visible[names.IndexOf("New snippet") + 1]);
        Assert.Equal("New hotkey", item.Header);
        Assert.Same(f.Win.NewHotkeyShortcutCommand, item.Command);
        Assert.Equal("K", IconText(menu, (TreeView)view.FindName("TreeViewShortcuts"), item));
      }));
    }

    [Fact]
    public void A_groups_menu_has_new_hotkey_and_a_buttons_menu_does_not() {
      WithHotkey(f => WithView(f, view => {
        List<object> visible = Visible(MenuOf(view, f.Group));
        List<string> names = visible.Select(Describe).ToList();
        Assert.Equal("New hotkey", names[names.IndexOf("New snippet") + 1]);
        Assert.Same(f.Group.NewHotkeyShortcutCommand, ((MenuItem)visible[names.IndexOf("New hotkey")]).Command);
        Assert.DoesNotContain("New hotkey", Visible(MenuOf(view, f.Button)).Select(Describe));
        Assert.DoesNotContain("Edit hotkey...", names);
      }));
    }

    [Fact]
    public void A_hotkeys_menu_has_edit_hotkey_comment_rename_mark_and_the_usual_items() {
      WithHotkey(f => WithView(f, view => {
        ContextMenu menu = MenuOf(view, f.Button);
        List<object> visible = Visible(menu);
        List<string> names = visible.Select(Describe).ToList();
        Assert.Equal(new[] { "Edit hotkey...", "Comment...", "-", "Rename", "Blur", "-", "Mark", "(item)", "-", "Cut", "Copy", "Paste", "Duplicate", "-", "Delete" }, names.ToArray());
        MenuItem edit = (MenuItem)visible[0];
        Assert.Same(f.Button.EditHotkeyCommand, edit.Command);
        Assert.Equal("K", IconText(menu, ButtonOf(view, f.Button), edit));
      }));
    }

    [Fact]
    public void The_button_shows_a_K_as_its_icon_and_only_its_name() {
      WithHotkey(f => WithView(f, view => {
        TreeView tree = (TreeView)view.FindName("TreeViewShortcuts");
        TreeViewItem item = WpfAppHost.VisualDescendants<TreeViewItem>(tree).Single(i => i.DataContext == f.Button);
        Button button = WpfAppHost.VisualDescendants<Button>(item).First(b => b.DataContext == f.Button);
        List<TextBlock> shown = WpfAppHost.VisualDescendants<TextBlock>(button).Where(t => t.IsVisible && !string.IsNullOrEmpty(t.Text)).ToList();
        TextBlock icon = Assert.Single(shown, t => t.Text == "K");
        Assert.Equal(IconGlyphs.HotkeyFont, icon.FontFamily.Source);
        Assert.DoesNotContain(shown, t => t.Text.Contains("Alt"));
        Assert.DoesNotContain(shown, t => t.Text == f.Win.Appearance.Icons.Shortcut);
      }));
    }

    // ---- The Edit hotkey window ----

    private static void Shown(Window window, Action check) {
      window.WindowStartupLocation = WindowStartupLocation.Manual;
      window.Left = -10000;
      window.Top = -10000;
      window.ShowActivated = false;
      window.ShowInTaskbar = false;
      window.Show();
      try {
        WpfAppHost.Pump();
        check();
      } finally {
        window.Close();
        WpfAppHost.Pump();
      }
    }

    private static T Named<T>(Window window, string name) where T : class {
      return Assert.IsAssignableFrom<T>(window.FindName(name));
    }

    private static void Click(ButtonBase button) {
      button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
      WpfAppHost.Pump();
    }

    [Fact]
    public void The_edit_window_shows_the_name_the_keys_the_app_and_the_choices() {
      WithHotkey(f => {
        HotkeyWindow window = HotkeyWindow.Create(f.Button, false, null, Running);
        Shown(window, () => {
          Assert.StartsWith("Phone screen off", window.Title);
          Assert.Equal("K", Named<TextBlock>(window, "TextTitleIcon").Text);
          Assert.Equal("Alt + O", Named<TextBlock>(window, "TextKeys").Text);
          Assert.Equal("Other keys", Named<Button>(window, "ButtonOtherKeys").Content as string);
          ComboBox apps = Named<ComboBox>(window, "ComboApp");
          Assert.Equal("scrcpy", apps.Text);
          Assert.True(Named<RadioButton>(window, "RadioTellMe").IsChecked);
          Assert.False(Named<RadioButton>(window, "RadioStartIt").IsChecked);
          Assert.Equal("", Named<TextBox>(window, "TextWindowTitle").Text);
          Assert.True(Named<Button>(window, "ButtonSave").IsEnabled);
          Button test = Named<Button>(window, "ButtonTest");
          Assert.Equal("\u25B6 Test", test.Content as string);
          Assert.DoesNotContain("3", test.ToolTip as string);
          Assert.Equal("Cancel", Named<Button>(window, "ButtonCancel").Content as string);
        });
      });
    }

    [Fact]
    public void The_keys_box_is_as_high_as_the_other_keys_button_and_lines_up_with_it() {
      WithHotkey(f => {
        HotkeyWindow window = HotkeyWindow.Create(f.Button, false, null, Running);
        Shown(window, () => {
          FrameworkElement box = Named<FrameworkElement>(window, "KeysBox");
          Button other = Named<Button>(window, "ButtonOtherKeys");
          Assert.Equal(26.0, other.ActualHeight, 1);
          Assert.Equal(other.ActualHeight, box.ActualHeight, 1);
          Assert.Equal(other.TranslatePoint(new Point(0, 0), window).Y, box.TranslatePoint(new Point(0, 0), window).Y, 1);
        });
      });
    }

    [Fact]
    public void Save_is_off_for_a_new_hotkey_until_it_has_keys_and_an_app() {
      WithHotkey(f => {
        f.Win.NewHotkeyShortcutCommand.Execute(null);
        ShortcutViewModel fresh = f.Win.RootShortcuts.Last();
        HotkeyWindow window = HotkeyWindow.Create(fresh, true, null, Running);
        Shown(window, () => {
          Button save = Named<Button>(window, "ButtonSave");
          Assert.False(save.IsEnabled);
          window.ViewModel.UseOtherKey(0x7C);
          window.ViewModel.ChooseApp(Running[0]);
          WpfAppHost.Pump();
          Assert.True(save.IsEnabled);
          Click(save);
          Assert.True(window.Saved);
          Assert.Equal("F13", fresh.Hotkey.Keys);
        });
      });
    }

    [Fact]
    public void The_other_keys_menu_lists_win_and_the_keys_windows_grabs_first() {
      WithHotkey(f => {
        HotkeyWindow window = HotkeyWindow.Create(f.Button, false, null, Running);
        Shown(window, () => {
          ContextMenu menu = Named<Button>(window, "ButtonOtherKeys").ContextMenu;
          List<string> headers = menu.Items.OfType<MenuItem>().Select(m => m.Header as string).ToList();
          Assert.Equal("Win", headers[0]);
          Assert.Contains("Print Screen", headers);
          Assert.Contains("Play/Pause", headers);
          MenuItem fKeys = menu.Items.OfType<MenuItem>().Single(m => (m.Header as string) == "F13 … F24");
          Assert.Equal(12, fKeys.Items.Count);
        });
      });
    }

    [Fact]
    public void Ctrl_alt_delete_shows_the_refusal_in_the_keys_note() {
      WithHotkey(f => {
        HotkeyWindow window = HotkeyWindow.Create(f.Button, false, null, Running);
        Shown(window, () => {
          window.ViewModel.StartRecording();
          window.ViewModel.KeyPressed(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x2E);
          WpfAppHost.Pump();
          Assert.Equal("Windows doesn't let apps send Ctrl + Alt + Delete.", Named<TextBlock>(window, "TextKeysNote").Text);
          Assert.False(Named<Button>(window, "ButtonSave").IsEnabled);
        });
      });
    }

    [Fact]
    public void The_app_opens_edit_hotkey_in_this_window() {
      Assert.Equal(nameof(HotkeyWindow.ShowFor), typeof(HotkeyWindow).GetMethod(nameof(HotkeyWindow.ShowFor)).Name);
      string app = System.IO.File.ReadAllText(System.IO.Path.Combine(DocsTests.RepoRoot(), "src", "MDSHO.App", "App.xaml.cs"));
      Assert.Contains("ShortcutViewModel.OpenHotkeyEditor = HotkeyWindow.ShowFor;", app);
    }
  }
}
