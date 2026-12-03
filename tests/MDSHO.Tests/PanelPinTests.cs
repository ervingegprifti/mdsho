using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MDSHO.Common;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.Infrastructure;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>The pin (Keep on top) in the title bar of panels and clones, and how a pinned panel behaves.</summary>
  public class PanelPinTests {

    private static T Named<T>(FrameworkElement root, string name) where T : class {
      return Assert.IsAssignableFrom<T>(root.FindName(name));
    }

    private static Button Pin(PanelView view) { return Named<Button>(view, "ButtonHeaderPin"); }

    private static void Click(ButtonBase button) {
      button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
      WpfAppHost.Pump();
    }

    private static IntPtr Handle(Window w) { return new WindowInteropHelper(w).Handle; }

    private static bool ReallyTopmost(Window w) { return WindowZOrder.IsTopmost(Handle(w)); }

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtrW(IntPtr window, int index);
    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtrW(IntPtr window, int index, IntPtr value);

    // When a window of another program closes, Windows may make a test window the active one without giving it the
    // foreground, and then it ignores that window's Keep on top. A user who pins a window is always in the foreground, so
    // the test windows are kept from being activated that way (WS_EX_NOACTIVATE).
    private static void NeverActivate(Window window) {
      new WindowInteropHelper(window).EnsureHandle();
      SetWindowLongPtrW(Handle(window), -20, (IntPtr)(GetWindowLongPtrW(Handle(window), -20).ToInt64() | 0x08000000));
    }

    private static Rect In(FrameworkElement e, FrameworkElement root) {
      return e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));
    }

    // Opens windows for the panels of a test database, far off screen, and closes them afterwards.
    private static void WithApp(Action<AppViewModel, Func<PanelViewModel, PanelView>> body) {
      using (TempDb db = new TempDb())
      using (FakeAppServices services = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          List<PanelView> views = new List<PanelView>();
          try {
            body(new AppViewModel(), vm => {
              PanelView view = new PanelView(vm) { ShowActivated = false, ShowInTaskbar = false };
              views.Add(view);
              NeverActivate(view);
              view.Show();
              view.Left = -10000;
              view.Top = -10000;
              WpfAppHost.Pump();
              return view;
            });
          } finally {
            foreach (PanelView v in views) { v.Close(); }
            WpfAppHost.Pump();
          }
        });
      }
    }

    private static PanelViewModel Clone(PanelViewModel panel) {
      panel.ClonePanel("S2", -9000, -9000);
      return panel.Clones.Last();
    }

    // ---- The button ----

    [Fact]
    public void The_pin_is_directly_left_of_Dock_left_on_panels_and_clones() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        foreach (PanelView view in new[] { open(panel), open(Clone(panel)) }) {
          Button dock = Named<Button>(view, "ButtonHeaderDockLeft");
          FrameworkElement header = Named<FrameworkElement>(view, "GridHeader");
          Assert.True(Pin(view).IsVisible);
          Assert.Equal(In(dock, header).Left, In(Pin(view), header).Right, 1);
          Assert.Equal(dock.RenderSize, Pin(view).RenderSize);
          Assert.True(In(Named<Button>(view, "ButtonHeaderMore"), header).Right <= header.ActualWidth + 0.5);
        }
      });
    }

    [Fact]
    public void Clicking_pins_and_unpins_with_the_notes_glyphs_shade_and_tooltips() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        Button pin = Pin(view);
        void AssertPinned(bool pinned) {
          string tip = pinned ? "Stop keeping on top" : "Keep on top";
          Assert.Equal(pinned, view.Topmost);
          Assert.Equal(pinned, ReallyTopmost(view));
          Assert.Equal(pinned, panel.IsTopmost);
          Assert.Equal(pinned, DataStore.Panels.Get(panel.ID).IsTopmost);
          Assert.Equal(pinned ? panel.Appearance.Icons.PinOn : panel.Appearance.Icons.PinOff, pin.Content);
          Assert.Equal(tip, pin.ToolTip);
          Assert.Equal(tip, AutomationProperties.GetName(pin));
          if (pinned) {
            Assert.Equal(PinnedShade(panel), ((SolidColorBrush)pin.Background).Color);
          } else {
            Assert.Null(pin.Background);
          }
        }
        AssertPinned(false);
        Click(pin);
        AssertPinned(true);
        // The icon set (solid or outlined) changes the glyph live.
        panel.Appearance.SolidIcons = !panel.Appearance.SolidIcons;
        WpfAppHost.Pump();
        AssertPinned(true);
        Click(pin);
        AssertPinned(false);
      });
    }

    // The title text colour at 30 %, like a pressed title bar button.
    private static Color PinnedShade(PanelViewModel panel) {
      Color text = (Color)ColorConverter.ConvertFromString(panel.Appearance.TitleTextColor);
      return Color.FromArgb(0x4C, text.R, text.G, text.B);
    }

    [Theory]
    [InlineData("#FF000000", "#FFFFFFFF")]
    [InlineData("#FFFFFFFF", "#FF202020")]
    [InlineData("#FF008080", "#FFFFFF00")]
    public void The_pinned_shade_is_a_tint_of_the_title_text_so_it_shows_on_every_title_colour(string background, string text) {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        Click(Pin(view));
        panel.Appearance.TitleBackgroundColor = background;
        panel.Appearance.TitleTextColor = text;
        WpfAppHost.Pump();
        Assert.Equal(PinnedShade(panel), ((SolidColorBrush)Pin(view).Background).Color);
      });
    }

    private static MenuItem MenuPin(PanelView view) {
      Named<FrameworkElement>(view, "GridHeader").ContextMenu.DataContext = view.DataContext; // what opening it does
      WpfAppHost.Pump();
      view.UpdateHeaderMenuItems();
      return Named<MenuItem>(view, "MenuItemHeaderKeepOnTop");
    }

    [Fact]
    public void The_title_menu_pins_and_unpins_with_a_tick_also_on_clones_and_with_the_pin_button_hidden() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        foreach (PanelViewModel vm in new[] { panel, Clone(panel) }) {
          PanelView view = open(vm);
          vm.Width = 150;
          WpfAppHost.Pump();
          Assert.False(Pin(view).IsVisible);
          MenuItem item = MenuPin(view);
          Assert.Equal("Keep on top", item.Header);
          Assert.False(item.IsChecked);
          Assert.Equal(panel.Appearance.Icons.PinOff, Assert.IsType<TextBlock>(item.Icon).Text);
          foreach (bool pinned in new[] { true, false }) {
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
            WpfAppHost.Pump();
            Assert.Equal((pinned, pinned, pinned), (view.Topmost, vm.IsTopmost, ReallyTopmost(view)));
            Assert.Equal(pinned, vm.IsClone ? DataStore.Clones.Get(vm.ID).IsTopmost : DataStore.Panels.Get(vm.ID).IsTopmost);
            item = MenuPin(view);
            Assert.Equal(pinned, item.IsChecked); // the tick, in the icon's place
            Assert.Equal(pinned, item.Icon == null);
          }
          // The button and the menu show the same pin.
          Click(Pin(view));
          Assert.True(MenuPin(view).IsChecked);
        }
      });
    }

    [Fact]
    public void A_panel_and_its_clones_have_their_own_pins() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelViewModel clone = Clone(panel);
        PanelView panelView = open(panel), cloneView = open(clone);
        Click(Pin(cloneView));
        Assert.Equal((false, true), (ReallyTopmost(panelView), ReallyTopmost(cloneView)));
        Assert.Equal((false, true), (DataStore.Panels.Get(panel.ID).IsTopmost, DataStore.Clones.Get(clone.ID).IsTopmost));
        Click(Pin(panelView));
        Click(Pin(cloneView));
        Assert.Equal((true, false), (ReallyTopmost(panelView), ReallyTopmost(cloneView)));
        Assert.False(Clone(panel).IsTopmost);
      });
    }

    [Fact]
    public void The_pins_come_back_after_a_restart() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelViewModel clone = Clone(panel);
        PanelViewModel other = app.AddPanel("TEST", 0, 0);
        Click(Pin(open(panel)));
        Click(Pin(open(clone)));
        AppViewModel restarted = ViewModelFactory.CreateAppViewModel();
        PanelViewModel panel2 = restarted.Panels.Single(p => p.ID == panel.ID);
        Assert.True(panel2.IsTopmost);
        Assert.True(panel2.Clones.Single().IsTopmost);
        Assert.False(restarted.Panels.Single(p => p.ID == other.ID).IsTopmost);
        PanelView view = open(panel2);
        Assert.True(ReallyTopmost(view));
        Assert.Equal(panel2.Appearance.Icons.PinOn, Pin(view).Content);
        Assert.True(ReallyTopmost(open(panel2.Clones.Single())));
      });
    }

    [Fact]
    public void A_fast_double_click_on_the_pin_does_not_centre_the_panel() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        panel.Width = AppConstants.InitialPanelWidth + 37;
        object inside = WpfAppHost.VisualDescendants<TextBlock>(Pin(view)).First();
        Named<ContentControl>(view, "ContentControlHeader").RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) {
          RoutedEvent = Control.MouseDoubleClickEvent, Source = inside
        });
        WpfAppHost.Pump();
        Assert.Equal((long)(AppConstants.InitialPanelWidth + 37), panel.Width);
      });
    }

    [Fact]
    public void A_panel_too_narrow_for_the_pin_hides_it_and_keeps_the_other_buttons_whole() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        foreach ((PanelViewModel vm, long tooNarrow, string last) in new[] { (panel, 150L, "ButtonHeaderMore"), (Clone(panel), 180L, "ButtonHeaderCloseClone") }) {
          PanelView view = open(vm);
          FrameworkElement header = Named<FrameworkElement>(view, "BorderHeaderRoundedCorners");
          vm.Width = tooNarrow;
          WpfAppHost.Pump();
          Assert.False(Pin(view).IsVisible);
          Rect r = In(Named<Button>(view, last), header);
          Assert.True(r.Width > 31 && r.Right <= header.ActualWidth + 0.5, r + " in " + header.ActualWidth);
          vm.Width = 220;
          WpfAppHost.Pump();
          Assert.True(Pin(view).IsVisible);
          Assert.True(In(Named<Button>(view, last), header).Right <= header.ActualWidth + 0.5);
        }
      });
    }

    [Fact]
    public void The_sync_dot_stays_right_of_the_title_and_a_long_title_ends_before_the_pin() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        FrameworkElement header = Named<FrameworkElement>(view, "GridHeader");
        Control title = Named<Control>(view, "EditableTextBlockHeaderTitle");
        FrameworkElement dot = Named<FrameworkElement>(view, "BorderSyncDot");
        TextBlock text = Assert.IsType<TextBlock>(title.Template.FindName("PART_Display", title));
        panel.Appearance.Title = "T";
        WpfAppHost.Pump();
        Assert.Equal(text.DesiredSize.Width, dot.Margin.Left, 1);
        Assert.True(In(dot, header).Right < In(Pin(view), header).Left);
        panel.Appearance.Title = new string('W', 80);
        WpfAppHost.Pump();
        Assert.True(In(title, header).Right <= In(Pin(view), header).Left + 0.5);
      });
    }

    // ---- Interactions ----

    [Fact]
    public void Docking_and_moving_keep_the_pin() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        Click(Pin(view));
        Click(Named<Button>(view, "ButtonHeaderDockLeft"));
        Click(Named<Button>(view, "ButtonHeaderDockRight"));
        app.BringPanels(AppServices.Current.Screens.PrimaryScreen());
        view.Left = -10000;
        WpfAppHost.Pump();
        Assert.True(ReallyTopmost(view));
        Assert.True(DataStore.Panels.Get(panel.ID).IsTopmost);
      });
    }

    [Fact]
    public void A_screen_setup_move_keeps_the_pin() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        Click(Pin(view));
        IList<ScreenInfo> screens = AppServices.Current.Screens.AllScreens();
        IPlacedItem item = App.PlacedItems(app).Single(i => i.ID == panel.ID);
        item.MoveTo(ScreenSetupPlacement.Describe(new ScreenRect(40, 50, 300, 400), screens[0].DeviceName, screens), screens);
        view.Left = -10000;
        WpfAppHost.Pump();
        Assert.True(ReallyTopmost(view));
        Assert.True(DataStore.Panels.Get(panel.ID).IsTopmost);
      });
    }

    [Fact]
    public void Raising_the_panels_keeps_a_pinned_panel_pinned_and_the_others_unpinned() {
      WithApp((app, open) => {
        PanelView pinned = open(app.AddPanel("TEST", 0, 0));
        PanelView plain = open(app.AddPanel("TEST", 0, 0));
        Click(Pin(pinned));
        new WpfPanelWindows().Raise(new List<IntPtr> { Handle(pinned), Handle(plain) });
        WpfAppHost.Pump();
        Assert.Equal((true, false), (pinned.Topmost, plain.Topmost));
        Assert.Equal((true, false), (ReallyTopmost(pinned), ReallyTopmost(plain)));
        Assert.True(((PanelViewModel)pinned.DataContext).IsTopmost);
      });
    }

    [Fact]
    public void A_pinned_panel_removed_by_sync_closes() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        Click(Pin(view));
        Assert.True(ReallyTopmost(view));
        bool closed = false;
        view.Closed += (s, e) => closed = true;
        DataStore.Panels.Delete(panel.ID);
        SyncResult result = new SyncResult();
        result.RemovedPanels.Add(panel.ID);
        app.ApplySync(result, w => { }, w => w.CloseThisWindow(null));
        WpfAppHost.Pump();
        Assert.True(closed);
        Assert.DoesNotContain(panel, app.Panels);
      });
    }

    // ---- Dialogs and notes ----

    private static void AssertAbove(Window top, Window below) {
      Assert.Equal(new[] { Handle(top), Handle(below) }, WindowZOrder.TopFirst(new[] { Handle(below), Handle(top) }));
    }

    [Fact]
    public void Settings_and_Colours_of_a_pinned_panel_open_above_it() {
      WithApp((app, open) => {
        PanelView view = open(app.AddPanel("TEST", 0, 0));
        Click(Pin(view));
        Func<Window, bool?> old = PanelView.ShowSettingsDialog;
        int shown = 0;
        PanelView.ShowSettingsDialog = w => {
          w.ShowActivated = false;
          w.Show();
          w.Left = w.Top = -10000;
          WpfAppHost.Pump();
          AssertAbove(w, view);
          shown++;
          w.Close();
          return false;
        };
        try {
          view.ShowSettingsWindow();
          MenuItem colours = Named<MenuItem>(view, "MenuItemHeaderChangeColours");
          colours.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, colours));
        } finally {
          PanelView.ShowSettingsDialog = old;
        }
        Assert.Equal(2, shown);
      });
    }

    [Fact]
    public void A_prompt_and_a_window_owned_by_a_pinned_panel_are_above_it() {
      WithApp((app, open) => {
        PanelView view = open(app.AddPanel("TEST", 0, 0));
        Click(Pin(view));
        MessageWindow prompt = new MessageWindow("Title", "Heading", "Text", MessageIcon.Warning, MessageButtons.YesNo, MessageResult.No);
        // Like the Restore window: not on top by itself.
        Window owned = new Window { Owner = view, Width = 100, Height = 100, ShowInTaskbar = false };
        foreach (Window w in new Window[] { prompt, owned }) {
          w.ShowActivated = false;
          w.Show();
          try {
            w.Left = w.Top = -10000;
            WpfAppHost.Pump();
            AssertAbove(w, view);
          } finally {
            w.Close();
          }
        }
      });
    }

    private static void PlaceOffScreen(TextEditWindow w, Window owner) {
      w.Owner = owner;
      w.ShowActivated = false;
      w.WindowStartupLocation = WindowStartupLocation.Manual;
      w.Left = w.Top = -10000;
      NeverActivate(w);
    }

    // Notes open off screen; they can't really become active there, so the test says whether they count as active.
    private static void WithNotes(Action body, bool active = true) {
      Action<TextEditWindow> oldPlace = TextEditWindow.PlaceNoteWindow;
      Func<IList<ScreenRect>> oldAreas = TextEditWindow.WorkAreas;
      Action<ShortcutViewModel> oldEditor = ShortcutViewModel.OpenNoteEditor;
      Func<Window, bool> oldActive = PinnedPanels.IsActiveWindow;
      ShortcutViewModel.OpenNoteEditor = s => { };
      TextEditWindow.PlaceNoteWindow = w => PlaceOffScreen(w, null);
      TextEditWindow.WorkAreas = () => new List<ScreenRect> { new ScreenRect(-20000, -20000, 15000, 15000) };
      PinnedPanels.IsActiveWindow = w => active;
      try {
        body();
      } finally {
        foreach (TextEditWindow w in TextEditWindow.OpenNoteWindows.ToList()) { w.Close(); }
        WpfAppHost.Pump();
        PinnedPanels.IsActiveWindow = oldActive;
        ShortcutViewModel.OpenNoteEditor = oldEditor;
        TextEditWindow.PlaceNoteWindow = oldPlace;
        TextEditWindow.WorkAreas = oldAreas;
      }
    }

    private static TextEditWindow OpenNote(PanelViewModel panel) {
      panel.NewNoteShortcutCommand.Execute(null);
      ShortcutViewModel note = panel.RootShortcuts.Last();
      TextEditWindow.ShowNoteFor(note);
      WpfAppHost.Pump();
      return TextEditWindow.OpenNoteWindows.Single(w => w.Shortcut == note);
    }

    [Fact]
    public void A_note_opened_over_a_pinned_panel_shows_above_it_until_it_is_left_and_stays_unpinned() {
      WithApp((app, open) => WithNotes(() => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        Click(Pin(view));
        TextEditWindow note = OpenNote(panel);
        AssertAbove(note, view);
        // Only for now: the note itself is not pinned.
        Assert.False(note.Topmost);
        Assert.False(DataStore.NoteWindows.Get(note.Shortcut.ID).IsTopmost);
        PinnedPanels.Left(note);
        Assert.False(ReallyTopmost(note));
        AssertAbove(view, note);
        // Opening it again from its button brings it up again.
        TextEditWindow.ShowNoteFor(note.Shortcut);
        AssertAbove(note, view);
        // Pinned by the user while above: leaving it keeps it on top.
        Click(Named<Button>(note, "ButtonPin"));
        PinnedPanels.Left(note);
        Assert.True(ReallyTopmost(note));
      }));
    }

    [Fact]
    public void A_note_stays_a_normal_window_with_no_pinned_panel_or_when_it_does_not_open_active() {
      WithApp((app, open) => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        WithNotes(() => Assert.False(ReallyTopmost(OpenNote(panel))));
        Click(Pin(view));
        Assert.True(ReallyTopmost(view));
        // At the start MDSHO opens the notes itself: those don't come in front.
        WithNotes(() => Assert.False(ReallyTopmost(OpenNote(panel))), active: false);
      });
    }

    [Fact]
    public void Pinning_a_panel_leaves_its_open_notes_as_they_are() {
      WithApp((app, open) => WithNotes(() => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        // A new note opens with its panel as the owner, so Windows moves it with the panel.
        TextEditWindow.PlaceNoteWindow = w => PlaceOffScreen(w, view);
        TextEditWindow plain = OpenNote(panel);
        TextEditWindow pinnedNote = OpenNote(panel);
        Click(Named<Button>(pinnedNote, "ButtonPin"));
        Click(Pin(view));
        Assert.True(ReallyTopmost(view));
        Assert.Equal((false, true), (ReallyTopmost(plain), ReallyTopmost(pinnedNote)));
        AssertAbove(view, plain);
        Click(Pin(view));
        Assert.False(ReallyTopmost(view));
        Assert.Equal((false, true), (ReallyTopmost(plain), ReallyTopmost(pinnedNote)));
        Assert.True(pinnedNote.Topmost);
      }));
    }

    [Fact]
    public void After_unpinning_a_released_note_is_a_normal_window_and_nothing_the_panel_owns_is_left_on_top() {
      WithApp((app, open) => WithNotes(() => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        TextEditWindow.PlaceNoteWindow = w => PlaceOffScreen(w, view);
        TextEditWindow note = OpenNote(panel);
        Window owned = new Window { Owner = view, Width = 100, Height = 100, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        owned.Show();
        Click(Pin(view));
        Assert.Null(note.Owner);
        Assert.Equal((false, true), (ReallyTopmost(note), ReallyTopmost(owned)));
        Click(Pin(view));
        WpfAppHost.Pump();
        Assert.Equal((false, false, false), (ReallyTopmost(view), ReallyTopmost(note), ReallyTopmost(owned)));
        // Either can come in front of the other.
        WindowZOrder.PlaceBehind(Handle(note), IntPtr.Zero);
        AssertAbove(note, view);
        WindowZOrder.PlaceBehind(Handle(view), IntPtr.Zero);
        AssertAbove(view, note);
        Assert.Equal((false, false), (ReallyTopmost(view), ReallyTopmost(note)));
        // Opened again from its button it stays a normal window, and it outlives its panel's window like every placed note.
        TextEditWindow.ShowNoteFor(note.Shortcut);
        Assert.False(ReallyTopmost(note));
        owned.Close();
        view.Close();
        WpfAppHost.Pump();
        Assert.Contains(note, TextEditWindow.OpenNoteWindows);
      }));
    }

    [Fact]
    public void A_note_left_while_its_panel_is_unpinned_is_not_left_on_top() {
      WithApp((app, open) => WithNotes(() => {
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        PanelView view = open(panel);
        Click(Pin(view));
        TextEditWindow note = OpenNote(panel);
        Assert.True(ReallyTopmost(note));
        Click(Pin(view));
        PinnedPanels.Left(note); // the note lost the focus to the panel
        Assert.Equal((false, false), (ReallyTopmost(view), ReallyTopmost(note)));
      }));
    }

    [Fact]
    public void A_new_note_of_a_pinned_panel_has_no_owner_so_it_does_not_go_on_top_with_it() {
      WithApp((app, open) => {
        Action<TextEditWindow> place = TextEditWindow.PlaceNoteWindow;
        WithNotes(() => {
          PanelViewModel panel = app.AddPanel("TEST", 0, 0);
          PanelView view = open(panel);
          panel.NewNoteShortcutCommand.Execute(null);
          TextEditWindow note = TextEditWindow.ForNote(panel.RootShortcuts.Last());
          place(note);
          Assert.Same(view, note.Owner);
          Click(Pin(view));
          note.Owner = null;
          place(note);
          Assert.Null(note.Owner);
        });
      });
    }
  }
}
