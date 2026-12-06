using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// "Bring panels to this screen" also brings every open note, comment and snippet window: fully inside the screen's work
  /// area, cascaded, back to normal, and a note window's new place is saved so it reopens there.
  /// </summary>
  public class BringTextWindowsTests {
    private static readonly ScreenRect Work = new ScreenRect(0, 0, 1920, 1040);
    private static readonly ScreenInfo Target = new ScreenInfo("TARGET", new ScreenRect(0, 0, 1920, 1080), Work, 1.0, true);

    private sealed class Fixture {
      public AppViewModel App;
      public PanelViewModel Win;
      public ShortcutViewModel NewNote(string name) {
        Win.NewNoteShortcutCommand.Execute(null);
        ShortcutViewModel note = Win.RootShortcuts.Last();
        note.Name = name;
        return note;
      }
    }

    /// <summary>
    /// A panel with note buttons, on a fake desktop at scale 1: a window's physical rect is its Left, Top and size, and
    /// moving it in physical pixels sets its Left and Top. Note windows open far off the target screen.
    /// </summary>
    private static void WithNotes(Action<Fixture> body) {
      WpfAppHost.Run(() => {
        Action<ShortcutViewModel> oldNoteEditor = ShortcutViewModel.OpenNoteEditor;
        Action<TextEditWindow> oldPlace = TextEditWindow.PlaceNoteWindow;
        Func<IList<ScreenRect>> oldAreas = TextEditWindow.WorkAreas;
        Func<Window, Rect> oldBounds = DialogPlacement.PhysicalBoundsOf;
        Action<Window, Point> oldMove = DialogPlacement.MoveToPhysical;
        ShortcutViewModel.OpenNoteEditor = s => { };
        TextEditWindow.PlaceNoteWindow = w => {
          w.WindowStartupLocation = WindowStartupLocation.Manual;
          w.Left = -10000;
          w.Top = -10000;
        };
        TextEditWindow.WorkAreas = () => new List<ScreenRect> { new ScreenRect(-20000, -20000, 15000, 15000) };
        DialogPlacement.PhysicalBoundsOf = w => new Rect(w.Left, w.Top, double.IsNaN(w.Width) ? w.ActualWidth : w.Width, double.IsNaN(w.Height) ? w.ActualHeight : w.Height);
        DialogPlacement.MoveToPhysical = (w, p) => { w.Left = p.X; w.Top = p.Y; };
        try {
          using (TempDb db = new TempDb()) {
            Fixture f = new Fixture();
            f.App = new AppViewModel();
            f.Win = f.App.AddPanel("TEST", 0, 0);
            body(f);
          }
        } finally {
          foreach (TextEditWindow w in TextEditWindow.AllOpen().ToList()) {
            w.Close();
          }
          WpfAppHost.Pump();
          ShortcutViewModel.OpenNoteEditor = oldNoteEditor;
          TextEditWindow.PlaceNoteWindow = oldPlace;
          TextEditWindow.WorkAreas = oldAreas;
          DialogPlacement.PhysicalBoundsOf = oldBounds;
          DialogPlacement.MoveToPhysical = oldMove;
        }
      });
    }

    private static TextEditWindow Open(ShortcutViewModel note) {
      TextEditWindow.ShowNoteFor(note);
      WpfAppHost.Pump();
      return TextEditWindow.OpenNoteWindows.Single(w => w.Shortcut == note);
    }

    private static Rect PhysicalRect(Window w) => DialogPlacement.PhysicalBoundsOf(w);

    private static void AssertInside(Rect r) {
      Assert.True(Work.Contains(new ScreenRect(r.X, r.Y, r.Width, r.Height)), r + " is not inside the target work area");
    }

    [Fact]
    public void A_note_window_far_away_is_brought_fully_inside_the_screen() {
      WithNotes(f => {
        TextEditWindow window = Open(f.NewNote("Far"));
        Size before = PhysicalRect(window).Size;
        App.BringPanelsToThisScreen(f.App, Target);
        WpfAppHost.Pump();
        AssertInside(PhysicalRect(window));
        Assert.Equal(before, PhysicalRect(window).Size);
      });
    }

    [Fact]
    public void The_new_place_of_a_note_window_is_saved_so_it_reopens_there() {
      WithNotes(f => {
        ShortcutViewModel note = f.NewNote("Saved");
        TextEditWindow window = Open(note);
        App.BringPanelsToThisScreen(f.App, Target);
        NoteWindowPlace place = DataStore.NoteWindows.Get(note.ID);
        Assert.True(place.IsOpen);
        Assert.Equal(((long)window.Left, (long)window.Top), (place.Left, place.Top));
        AssertInside(new Rect(place.Left, place.Top, place.Width, place.Height));
      });
    }

    [Fact]
    public void Several_text_windows_cascade_so_none_hides_another() {
      WithNotes(f => {
        TextEditWindow first = Open(f.NewNote("One"));
        TextEditWindow second = Open(f.NewNote("Two"));
        App.BringPanelsToThisScreen(f.App, Target);
        Rect a = PhysicalRect(first);
        Rect b = PhysicalRect(second);
        AssertInside(a);
        AssertInside(b);
        Assert.NotEqual(a.TopLeft, b.TopLeft);
      });
    }

    [Fact]
    public void A_text_window_bigger_than_the_screen_is_made_to_fit() {
      WithNotes(f => {
        TextEditWindow window = Open(f.NewNote("Big"));
        window.Width = 3000;
        window.Height = 2000;
        WpfAppHost.Pump();
        App.BringPanelsToThisScreen(f.App, Target);
        WpfAppHost.Pump();
        AssertInside(PhysicalRect(window));
      });
    }

    [Theory]
    [InlineData(WindowState.Minimized)]
    [InlineData(WindowState.Maximized)]
    public void A_minimized_or_maximized_text_window_goes_back_to_normal(WindowState state) {
      WithNotes(f => {
        TextEditWindow window = Open(f.NewNote("State"));
        window.WindowState = state;
        WpfAppHost.Pump();
        App.BringPanelsToThisScreen(f.App, Target);
        WpfAppHost.Pump();
        Assert.Equal(WindowState.Normal, window.WindowState);
        AssertInside(PhysicalRect(window));
      });
    }

    [Fact]
    public void Comment_and_snippet_windows_are_brought_too() {
      WithNotes(f => {
        ShortcutViewModel button = f.NewNote("Button");
        TextEditWindow comment = TextEditWindow.ForComment(button);
        TextEditWindow snippet = TextEditWindow.ForSnippet(button);
        foreach (TextEditWindow w in new[] { comment, snippet }) {
          w.WindowStartupLocation = WindowStartupLocation.Manual;
          w.Left = -12000;
          w.Top = -12000;
          w.Show();
        }
        WpfAppHost.Pump();
        App.BringPanelsToThisScreen(f.App, Target);
        WpfAppHost.Pump();
        AssertInside(PhysicalRect(comment));
        AssertInside(PhysicalRect(snippet));
      });
    }

    [Fact]
    public void Text_windows_are_brought_even_without_panels() {
      WithNotes(f => {
        TextEditWindow window = Open(f.NewNote("Alone"));
        App.BringPanelsToThisScreen(null, Target);
        WpfAppHost.Pump();
        AssertInside(PhysicalRect(window));
      });
    }
  }
}
