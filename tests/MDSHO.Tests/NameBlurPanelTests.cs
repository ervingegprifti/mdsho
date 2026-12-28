using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MDSHO.Common;
using MDSHO.Controls;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Blurred names as a panel shows them: made-up letters like the name in the panel's text colour, never the real name,
  /// not in the control, its tooltip or what a screen reader gets; Blur and Unblur in both menus; no rename by slow clicks.
  /// </summary>
  public class NameBlurPanelTests {
    // No part of the interface holds this word, so any trace of it is a leak.
    private const string Secret = "Zanzibar";

    private sealed class Fixture {
      public AppViewModel App = new AppViewModel();
      public PanelViewModel One;
      public PanelViewModel Two;
      public ShortcutViewModel Group;
      public ShortcutViewModel Note;
      public ShortcutViewModel Command;
      public ShortcutViewModel Link;
      public ShortcutViewModel Snippet;
      public ShortcutViewModel Hotkey;
      public PanelView View;
      public Action<PanelView> LaidOut;
      public T Named<T>(string name) where T : class => Assert.IsAssignableFrom<T>(View.FindName(name));
      public Button Button(ShortcutViewModel s) => WpfAppHost.VisualDescendants<Button>(Named<TreeView>("TreeViewShortcuts")).Single(b => b.DataContext == s);
      public EditableTextBlock Name(ShortcutViewModel s) => WpfAppHost.VisualDescendants<EditableTextBlock>(Button(s)).Single();
      public EditableTextBlock Title => Named<EditableTextBlock>("EditableTextBlockHeaderTitle");
    }

    // Two panels; the first has a group with a note and a command, and a link, a snippet and a hotkey. Every name and text has the secret.
    private static void With(Action<Fixture> before, Action<Fixture> check) {
      WpfAppHost.Run(() => {
        using (TempDb db = new TempDb())
        using (LogCapture log = new LogCapture()) {
          Fixture f = new Fixture();
          f.One = f.App.AddPanel("TEST", 0, 0);
          f.Two = f.App.AddPanel("TEST", 0, 0);
          f.One.Appearance.Title = Secret + " panel";
          f.Group = Add(f.One.RootShortcuts, ViewModelFactory.NewGroupShortcut(f.App, null, f.One), "{" + Secret + "-SRV}");
          f.Note = Add(f.Group.Children, ViewModelFactory.NewNoteShortcut(f.App, f.Group, null), Secret + " note");
          f.Note.SaveNoteText(Secret + " text");
          f.Command = Add(f.Group.Children, ViewModelFactory.NewProcessCommandShortcut(f.App, f.Group, null), Secret + " command");
          f.Command.ProcessFileName = "cmd.exe";
          f.Command.ProcessArguments = "/K ping {=1}";
          f.Link = Add(f.One.RootShortcuts, ViewModelFactory.NewShortcut(f.App, null, f.One, "x", @"C:\" + Secret, "", Guid.NewGuid().ToString()), Secret + " link");
          f.Link.SaveComment(Secret + " comment");
          f.Snippet = Add(f.One.RootShortcuts, ViewModelFactory.NewSnippetShortcut(f.App, null, f.One), Secret + " snippet, with a much longer name than the others");
          f.Snippet.SaveSnippetText(Secret);
          f.Hotkey = Add(f.One.RootShortcuts, ViewModelFactory.NewHotkeyShortcut(f.App, null, f.One), "Z");
          before?.Invoke(f);
          f.View = new PanelView(f.One) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000, Width = 400, Height = 500 };
          f.View.LayoutUpdated += (s, e) => f.LaidOut?.Invoke(f.View);
          try {
            f.View.Show();
            WpfAppHost.Pump();
            check(f);
            Assert.DoesNotContain(Secret, log.AllText);
          } finally {
            f.View.Close();
            WpfAppHost.Pump();
          }
        }
      });
    }

    private static ShortcutViewModel Add(ICollection<ShortcutViewModel> list, ShortcutViewModel item, string name) {
      item.Name = name;
      list.Add(item);
      return item;
    }

    // Every text a part of the window holds: shown or hidden texts, the controls' own values, tooltips and spoken names.
    private static List<string> Texts(DependencyObject root) {
      List<string> texts = new List<string>();
      foreach (FrameworkElement e in WpfAppHost.VisualDescendants<FrameworkElement>(root)) {
        texts.Add(AutomationProperties.GetName(e));
        texts.Add(e.ToolTip as string);
        if (e is TextBlock t) { texts.Add(new TextRange(t.ContentStart, t.ContentEnd).Text); }
        if (e is TextBox b) { texts.Add(b.Text); }
        if (e is EditableTextBlock n) { texts.Add(n.Text); texts.Add(n.EditText); }
      }
      AddSpoken(UIElementAutomationPeer.CreatePeerForElement((UIElement)root), texts);
      return texts.Where(s => !string.IsNullOrEmpty(s)).ToList();
    }

    private static void AddSpoken(AutomationPeer peer, List<string> texts) {
      if (peer == null) { return; }
      peer.InvalidatePeer();
      texts.Add(peer.GetName());
      texts.Add(peer.GetHelpText());
      texts.Add(peer.GetItemStatus());
      foreach (AutomationPeer child in peer.GetChildren() ?? new List<AutomationPeer>()) {
        AddSpoken(child, texts);
      }
    }

    private static void AssertNoSecret(DependencyObject root) => Assert.DoesNotContain(Texts(root), t => t.Contains(Secret, StringComparison.OrdinalIgnoreCase));

    private static BlurredName Blur(EditableTextBlock name) => WpfAppHost.VisualDescendants<BlurredName>(name).SingleOrDefault(b => b.IsVisible);

    // ---- The real name ----

    [Fact]
    public void A_shown_panel_has_its_names_so_the_search_for_leaks_works() {
      With(null, f => {
        Assert.Contains(Texts(f.View), t => t.Contains(Secret + " panel", StringComparison.Ordinal));
        Assert.Contains(Texts(f.View), t => t.Contains(Secret + " note", StringComparison.Ordinal));
        Assert.Null(Blur(f.Name(f.Note)));
        Assert.Null(Blur(f.Title));
      });
    }

    [Fact]
    public void A_blurred_panel_never_holds_a_real_name_not_even_before_it_first_draws() {
      List<string> seen = new List<string>();
      With(f => {
        f.One.SetNameBlurred(true);
        // As a restart reads it.
        f.App = ViewModelFactory.CreateAppViewModel(System.IO.Path.GetTempPath());
        f.One = f.App.Panels.Single(p => p.ID == f.One.ID);
        // Each layout comes before the drawing that shows it.
        f.LaidOut = view => seen.AddRange(WpfAppHost.VisualDescendants<EditableTextBlock>(view).Select(n => n.Text + n.EditText + "|" + (n.BlurStandIn == null ? "" : "blurred")));
      }, f => {
        Assert.True(f.One.IsNameBlurred);
        AssertNoSecret(f.View);
      });
      Assert.True(seen.Count >= 5, "names seen: " + seen.Count);
      // No text and no edit text, ever; a stand-in as soon as the row has its button.
      Assert.All(seen, t => Assert.StartsWith("|", t, StringComparison.Ordinal));
      Assert.All(seen.TakeLast(5), t => Assert.Equal("|blurred", t));
    }

    [Fact]
    public void Blurring_an_open_panel_takes_every_name_away_and_unblurring_brings_them_back() {
      With(null, f => {
        f.One.SetNameBlurred(true);
        WpfAppHost.Pump();
        AssertNoSecret(f.View);
        foreach (ShortcutViewModel s in new[] { f.Group, f.Note, f.Command, f.Link, f.Snippet, f.Hotkey }) {
          Assert.NotNull(Blur(f.Name(s)));
        }
        Assert.NotNull(Blur(f.Title));
        f.One.SetNameBlurred(false);
        WpfAppHost.Pump();
        Assert.Contains(Texts(f.View), t => t == Secret + " note");
        Assert.Null(Blur(f.Name(f.Note)));
      });
    }

    [Fact]
    public void After_a_rename_a_move_and_a_sync_reload_the_names_are_still_not_there() {
      With(f => f.One.SetNameBlurred(true), f => {
        f.Note.RenameCommand.Execute(null);
        Assert.Equal(Secret + " note", f.Note.EditText);
        f.Note.EditText = Secret + " renamed";
        f.Note.CommitEditCommand.Execute(null);
        f.One.BeginEditTitle();
        f.One.TitleEditText = Secret + " title";
        f.One.CommitEditTitle();
        f.Link.RenameCommand.Execute(null);
        f.Link.CancelEditCommand.Execute(null);
        WpfAppHost.Pump();
        Assert.Equal((Secret + " renamed", Secret + " title"), (f.Note.Name, f.One.Appearance.Title));
        AssertNoSecret(f.View);
        // To the other panel, which shows its names.
        PanelView other = new PanelView(f.Two) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
        try {
          other.Show();
          f.Group.CutShortcutCommand.Execute(null);
          f.Two.PasteShortcutCommand.Execute(null);
          WpfAppHost.Pump();
          Assert.Single(f.Two.RootShortcuts);
          AssertNoSecret(other);
          SyncResult result = new SyncResult();
          result.ChangedPanels.Add(f.One.ID);
          result.ChangedPanels.Add(f.Two.ID);
          f.App.ApplySync(result, w => { }, w => { });
          WpfAppHost.Pump();
          AssertNoSecret(other);
          AssertNoSecret(f.View);
        } finally {
          other.Close();
        }
      });
    }

    [Fact]
    public void A_name_that_was_edited_and_then_blurred_is_not_left_in_the_hidden_edit_box() {
      With(null, f => {
        f.Note.RenameCommand.Execute(null);
        f.Note.CommitEditCommand.Execute(null);
        f.One.BeginEditTitle();
        f.One.CancelEditTitle();
        f.One.SetNameBlurred(true);
        WpfAppHost.Pump();
        AssertNoSecret(f.View);
      });
    }

    // ---- The blur ----

    [Fact]
    public void Every_blur_is_about_as_long_as_its_name_and_the_row_keeps_its_height() {
      With(null, f => {
        ShortcutViewModel[] buttons = { f.Group, f.Note, f.Link, f.Snippet, f.Hotkey };
        double[] names = buttons.Select(s => f.Name(s).DisplayWidth).ToArray();
        double height = f.Button(f.Link).ActualHeight;
        double title = f.Title.ActualHeight;
        f.One.SetNameBlurred(true);
        WpfAppHost.Pump();
        double[] blurs = buttons.Select(s => f.Name(s).DisplayWidth).ToArray();
        for (int i = 0; i < names.Length; i++) {
          Assert.True(Math.Abs(blurs[i] - names[i]) < 5 + names[i] * 0.2, buttons[i].Name + ": " + names[i] + " became " + blurs[i]);
        }
        Assert.InRange(Blur(f.Name(f.Hotkey)).ActualWidth, 4, 12);
        Assert.Equal(height, f.Button(f.Link).ActualHeight);
        Assert.Equal(title, f.Title.ActualHeight);
      });
    }

    [Fact]
    public void The_blur_of_a_button_and_a_title_follow_a_rename() {
      With(f => f.One.SetNameBlurred(true), f => {
        double before = Blur(f.Name(f.Link)).ActualWidth, title = Blur(f.Title).ActualWidth;
        f.Link.Name = "Quite another and longer name";
        f.One.Appearance.Title = "Quite another and longer title";
        WpfAppHost.Pump();
        Assert.Equal(NameBlurs.StandIn("Quite another and longer name", f.Link.ID), Blur(f.Name(f.Link)).StandIn);
        Assert.True(Blur(f.Name(f.Link)).ActualWidth > before * 1.5);
        Assert.True(Blur(f.Title).ActualWidth > title * 1.3);
        Assert.Equal(f.Title.DisplayWidth, f.Named<Border>("BorderSyncDot").Margin.Left, 1);
      });
    }

    [Fact]
    public void The_blur_takes_the_colours_of_the_panel_and_follows_a_change() {
      With(f => f.One.SetNameBlurred(true), f => {
        f.One.Appearance.TextColor = "#FF00FF00";
        f.One.Appearance.TitleTextColor = "#FFFF0000";
        WpfAppHost.Pump();
        Assert.Equal(Colors.Lime, StrongestColor(f.Name(f.Note)));
        Assert.Equal(Colors.Red, StrongestColor(f.Title));
      });
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void The_blurs_are_soft_differ_and_are_made_for_the_scale(double scale) {
      WpfAppHost.Run(() => {
        List<string> pictures = new List<string>();
        // Every letter there can be is in one of them.
        string[] standIns = Enumerable.Range(1, 6).Select(id => NameBlurs.StandIn("Some Name, 12 LONG 34 {it is}", id)).ToArray();
        foreach (string standIn in standIns) {
          BitmapSource picture = BlurredName.Picture(standIn, Colors.Black, 12, scale);
          Assert.True(picture.IsFrozen);
          Assert.Same(picture, BlurredName.Picture(standIn, Colors.Black, 12, scale));
          Assert.Equal(96 * scale, picture.DpiX, 3);
          byte[] alpha = Alpha(picture);
          Assert.True(alpha.Max() > 90, "too faint: " + alpha.Max());
          // Soft: no neighbours far apart, as the edge of a sharp letter has.
          for (int y = 0; y < picture.PixelHeight; y++) {
            for (int x = 1; x < picture.PixelWidth; x++) {
              Assert.InRange(Math.Abs(alpha[y * picture.PixelWidth + x] - alpha[y * picture.PixelWidth + x - 1]), 0, 60);
            }
          }
          // It fades out before its edges, so nothing is cut off.
          Assert.True(alpha.Take(picture.PixelWidth).Max() <= 8 && alpha.Skip(alpha.Length - picture.PixelWidth).Max() <= 8);
          pictures.Add(Convert.ToBase64String(alpha));
        }
        Assert.Equal(standIns.Length, pictures.Distinct().Count());
      });
    }

    [Fact]
    public void Many_colours_do_not_pile_up_pictures() {
      WpfAppHost.Run(() => {
        for (int i = 0; i < 2000; i++) {
          BlurredName.Picture("nea", Color.FromRgb((byte)i, (byte)(i / 256), 7), 12, 1);
        }
        Assert.InRange(BlurredName.PictureCount, 1, 256);
      });
    }

    [Fact]
    public void No_name_has_a_blur_effect_of_its_own() {
      With(f => f.One.SetNameBlurred(true), f => {
        Assert.DoesNotContain(WpfAppHost.VisualDescendants<UIElement>(f.View), e => e.Effect is System.Windows.Media.Effects.BlurEffect || e.OpacityMask != null);
        Assert.NotNull(Blur(f.Name(f.Note)));
      });
    }

    [Fact]
    public void Icons_colour_mark_and_comment_sign_stay_and_the_sync_dot_stands_right_of_the_blurred_title() {
      With(f => f.Link.MarkShortcutCommand.Execute("#FFFFFF00"), f => {
        List<string> Glyphs() => WpfAppHost.VisualDescendants<TextBlock>(f.Button(f.Link)).Where(t => t.FontSize == 16 && t.IsVisible).Select(t => t.Text).ToList();
        List<string> shown = Glyphs();
        Assert.Equal(3, shown.Count);
        f.One.SetNameBlurred(true);
        WpfAppHost.Pump();
        Assert.Equal(shown, Glyphs());
        Assert.Equal(Blur(f.Title).ActualWidth, f.Named<Border>("BorderSyncDot").Margin.Left, 1);
      });
    }

    private static byte[] Alpha(BitmapSource picture) {
      byte[] pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
      picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
      return pixels.Where((b, i) => i % 4 == 3).ToArray();
    }

    [Fact]
    public void A_move_to_a_screen_with_another_scale_draws_the_picture_for_that_scale() {
      WpfAppHost.Run(() => {
        BlurredName blur = new BlurredName { StandIn = "Nea tks", Foreground = Brushes.Black, FontSize = 12 };
        void Layout() {
          blur.Measure(new Size(500, 100));
          blur.Arrange(new Rect(blur.DesiredSize));
          blur.UpdateLayout();
        }
        double width = BlurredName.WidthOf("Nea tks", 12);
        foreach (double scale in new[] { 1.0, 1.25, 1.5, 1.0 }) {
          VisualTreeHelper.SetRootDpi(blur, new DpiScale(scale, scale));
          Layout();
          Assert.Equal(96 * scale, Drawn(blur).DpiX, 3);
          Assert.Equal(width, blur.ActualWidth, 3);
        }
      });
    }

    private static BitmapSource Drawn(BlurredName blur) =>
      Assert.IsAssignableFrom<BitmapSource>(Assert.IsType<ImageDrawing>(Assert.Single(VisualTreeHelper.GetDrawing(blur).Children)).ImageSource);

    // The colour of the most solid pixel the name draws.
    private static Color StrongestColor(EditableTextBlock name) {
      BlurredName blur = Blur(name);
      BitmapSource picture = Drawn(blur);
      byte[] p = new byte[picture.PixelWidth * picture.PixelHeight * 4];
      picture.CopyPixels(p, picture.PixelWidth * 4, 0);
      int best = Enumerable.Range(0, p.Length / 4).OrderByDescending(i => p[i * 4 + 3]).First() * 4;
      byte a = p[best + 3];
      return Color.FromRgb((byte)Math.Round(p[best + 2] * 255.0 / a), (byte)Math.Round(p[best + 1] * 255.0 / a), (byte)Math.Round(p[best] * 255.0 / a));
    }

    // ---- Tooltip ----

    [Fact]
    public void The_tooltip_of_a_blurred_button_says_only_how_to_show_it() {
      With(f => {
        f.Command.ProcessArguments = "{=" + Secret + "}";
        f.One.SetNameBlurred(true);
      }, f => {
        foreach (ShortcutViewModel s in new[] { f.Group, f.Note, f.Command, f.Link, f.Snippet, f.Hotkey }) {
          Assert.Equal(new[] { "Blurred. To show it, right-click and choose Unblur." }, TipTexts(f, s));
        }
      });
    }

    [Fact]
    public void A_shown_command_in_a_blurred_group_does_not_tell_its_command_line() {
      With(f => {
        f.Group.SetNameBlurred(true);
        f.Command.SetNameBlurred(false);
        f.Command.SaveComment("Pings a server");
      }, f => {
        Assert.Contains(Secret, f.Command.CommandLineText);
        Assert.Equal(new[] { "Comment: Pings a server" }, TipTexts(f, f.Command));
        Assert.True(f.Command.HasToolTip);
        Assert.False(f.Command.ShowCommentDivider);
        f.Group.SetNameBlurred(false);
        Assert.Contains(TipTexts(f, f.Command), t => t.Contains(Secret + "-SRV", StringComparison.Ordinal));
      });
    }

    private static List<string> TipTexts(Fixture f, ShortcutViewModel s) {
      Button button = f.Button(s);
      Assert.True(ToolTipService.GetIsEnabled(button));
      ToolTip tip = Assert.IsType<ToolTip>(button.ToolTip);
      tip.PlacementTarget = button;
      tip.DataContext = s;
      tip.IsOpen = true;
      try {
        WpfAppHost.Pump();
        List<string> all = WpfAppHost.VisualDescendants<TextBlock>(tip).Select(t => new TextRange(t.ContentStart, t.ContentEnd).Text.Trim()).ToList();
        if (s.IsNameBlurred) {
          Assert.DoesNotContain(all, t => t.Contains(Secret, StringComparison.Ordinal));
        }
        return WpfAppHost.VisualDescendants<TextBlock>(tip).Where(t => t.IsVisible && t.ActualHeight > 0)
          .Select(t => new TextRange(t.ContentStart, t.ContentEnd).Text.Trim()).Where(t => t.Length > 0).ToList();
      } finally {
        tip.IsOpen = false;
      }
    }

    // ---- Screen readers ----

    [Fact]
    public void Screen_readers_hear_the_kind_of_a_blurred_button() {
      With(f => f.One.SetNameBlurred(true), f => {
        string Spoken(ShortcutViewModel s) => UIElementAutomationPeer.CreatePeerForElement(f.Button(s)).GetName();
        Assert.Equal(new[] { "Blurred group", "Blurred note", "Blurred command", "Blurred button", "Blurred snippet", "Blurred hotkey" },
          new[] { f.Group, f.Note, f.Command, f.Link, f.Snippet, f.Hotkey }.Select(Spoken));
        Assert.Contains("Blurred panel title", Texts(f.View));
        f.One.SetNameBlurred(false);
        Assert.Equal(Secret + " note", Spoken(f.Note));
      });
    }

    // ---- Menus ----

    private static MenuItem Item(ContextMenu menu, string header) => menu.Items.OfType<MenuItem>().Single(i => i.Header as string == header);

    [Fact]
    public void Blur_in_a_buttons_menu_blurs_it_and_then_says_Unblur() {
      With(null, f => {
        foreach (ShortcutViewModel s in new[] { f.Link, f.Group }) {
          ContextMenu menu = f.Button(s).ContextMenu;
          menu.DataContext = s;
          WpfAppHost.Pump();
          MenuItem item = Item(menu, "Blur");
          Assert.Null(item.Icon);
          item.Command.Execute(null);
          WpfAppHost.Pump();
          Assert.True(s.IsNameBlurred);
          Assert.Equal("Unblur", item.Header);
          item.Command.Execute(null);
          Assert.False(s.IsNameBlurred);
          Assert.Equal("Blur", item.Header);
        }
      });
    }

    [Fact]
    public void The_title_menu_blurs_this_panel_and_all_panels() {
      With(null, f => {
        ContextMenu menu = f.Named<FrameworkElement>("GridHeader").ContextMenu;
        menu.DataContext = f.One;
        MenuItem mine = f.Named<MenuItem>("MenuItemHeaderBlurPanel");
        MenuItem all = f.Named<MenuItem>("MenuItemHeaderBlurAllPanels");
        void Click(MenuItem item) {
          item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
          f.View.UpdateHeaderMenuItems();
        }
        f.View.UpdateHeaderMenuItems();
        Assert.Equal(("Blur", "Blur"), (mine.Header, all.Header));
        Click(mine);
        Assert.True(f.One.IsNameBlurred && !f.Two.IsNameBlurred);
        Assert.Equal(("Unblur", "Blur"), (mine.Header, all.Header));
        Click(all);
        Assert.True(f.One.IsNameBlurred && f.Two.IsNameBlurred);
        Assert.Equal(("Unblur", "Unblur"), (mine.Header, all.Header));
        Click(all);
        Assert.False(f.One.IsNameBlurred || f.Two.IsNameBlurred);
        Assert.Null(mine.Icon);
        Assert.Null(all.Icon);
      });
    }

    [Fact]
    public void A_clone_blurs_and_shows_with_its_panel() {
      With(f => f.One.ClonePanel("S2", 0, 0), f => {
        PanelView clone = new PanelView(f.One.Clones.Single()) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
        try {
          clone.Show();
          f.One.SetNameBlurred(true);
          WpfAppHost.Pump();
          AssertNoSecret(clone);
          f.One.SetNameBlurred(false);
          WpfAppHost.Pump();
          Assert.Contains(Texts(clone), t => t == Secret + " link");
        } finally {
          clone.Close();
        }
      });
    }

    // ---- Rename ----

    [Fact]
    public void Slow_clicks_rename_a_shown_name_but_never_a_blurred_one() {
      With(null, f => {
        MethodInfo may = typeof(PanelView).GetMethod("MayRenameByClicks", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(may);
        bool May(object target) => (bool)may.Invoke(null, new[] { target });
        f.Link.IsSelected = true;
        Assert.True(May(f.Link));
        Assert.True(May(f.One));
        f.One.SetNameBlurred(true);
        Assert.False(May(f.Link));
        Assert.False(May(f.One));
        f.Link.SetNameBlurred(false);
        Assert.True(May(f.Link));
        Assert.False(May(f.One));
      });
    }

    [Fact]
    public void F2_opens_the_edit_box_of_a_blurred_name_with_the_real_name() {
      With(f => f.One.SetNameBlurred(true), f => {
        Func<IntPtr> old = EditableTextBlock.ActiveWindow;
        EditableTextBlock.ActiveWindow = () => new System.Windows.Interop.WindowInteropHelper(f.View).Handle;
        try {
          Assert.True(f.One.HandleKey(ShortcutKey.F2, ShortcutModifiers.None, f.Link, false));
          WpfAppHost.Pump();
          TextBox box = WpfAppHost.VisualDescendants<TextBox>(f.Name(f.Link)).Single();
          Assert.True(box.IsVisible);
          Assert.Equal(Secret + " link", box.Text);
          Assert.Null(Blur(f.Name(f.Link)));
          // Only the one being renamed.
          Assert.NotNull(Blur(f.Name(f.Snippet)));
          f.Link.EditText = "New name";
          f.Link.CommitEditCommand.Execute(null);
          WpfAppHost.Pump();
          Assert.Equal("New name", f.Link.Name);
          Assert.NotNull(Blur(f.Name(f.Link)));
          Assert.Equal("", box.Text);
        } finally {
          EditableTextBlock.ActiveWindow = old;
        }
      });
    }

    // ---- Many names ----

    [Fact]
    public void Blurring_many_names_again_makes_no_new_pictures() {
      With(f => {
        using (ITransactionScope tx = DataStore.BeginTransaction()) {
          for (int i = 0; i < 100; i++) {
            Add(f.One.RootShortcuts, ViewModelFactory.NewNoteShortcut(f.App, null, f.One), Secret + i);
          }
          tx.Commit();
        }
        f.One.SetNameBlurred(true);
      }, f => {
        int before = BlurredName.PictureCount;
        f.One.SetNameBlurred(false);
        f.One.SetNameBlurred(true);
        WpfAppHost.Pump();
        Assert.Equal(before, BlurredName.PictureCount);
        AssertNoSecret(f.View);
      });
    }
  }
}
