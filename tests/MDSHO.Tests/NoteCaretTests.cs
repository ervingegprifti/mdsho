using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.Editing;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// After a click in a note the caret shows at the click at once and stays on for a whole blink. AvalonEdit's blink
  /// timer could fire a tick that was already due when the click came: the new caret then went out for a whole blink.
  /// </summary>
  public class NoteCaretTests {

    private const string Text = "Restart the server now\r\nThen check the dashboard\r\nCall Sam about the trip";

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetCaretBlinkTime();

    private static object Layer(TextArea area) {
      return typeof(Caret).GetField("caretAdorner", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(area.Caret);
    }

    private static T Field<T>(object owner, string name) {
      return (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
    }

    // The caret as drawn: on (not hidden, not in the off half of a blink), and its top in the editor's coordinates.
    private static (bool On, double Top) Drawn(TextArea area, FrameworkElement editor) {
      object layer = Layer(area);
      Rect rect = Field<Rect>(layer, "caretRectangle");
      Point top = area.TextView.TranslatePoint(new Point(rect.X, rect.Y) - area.TextView.ScrollOffset, editor);
      return (Field<bool>(layer, "isVisible") && Field<bool>(layer, "blink"), top.Y);
    }

    [Fact]
    public void A_click_as_the_caret_is_due_to_blink_shows_the_caret_at_once_and_keeps_it_on() {
      int blink = (int)GetCaretBlinkTime();
      if (blink <= 0 || blink > 5000) {
        // Blinking is off: nothing to check.
        return;
      }
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = 100;
        window.Top = 100;
        window.Show();
        window.Activate();
        try {
          WpfAppHost.Pump();
          INoteEditor editor = window.Editor;
          editor.Text = Text;
          editor.Select(0, 0);
          editor.Focus();
          WpfAppHost.Pump();
          Assert.True(editor.IsKeyboardFocused, "The note needs the keyboard for its caret to show.");
          TextArea area = WpfAppHost.VisualDescendants<TextArea>(editor.Element).First();
          DispatcherTimer timer = Field<DispatcherTimer>(Layer(area), "caretBlinkTimer");
          Rect target = editor.GetRectFromCharacterIndex(editor.GetCharacterIndexFromLineIndex(2) + 5);
          Point at = new Point(target.X + 1, target.Y + target.Height / 2);

          // The busy moment before the click: the blink tick comes due meanwhile.
          int due = (int)typeof(DispatcherTimer).GetField("_dueTimeInTicks", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(timer);
          Assert.True(timer.IsEnabled);
          while (Environment.TickCount - due <= 5) {
            Thread.Sleep(1);
          }

          Stopwatch watch = Stopwatch.StartNew();
          double shown = -1, lost = -1;
          DispatcherFrame frame = new DispatcherFrame();
          EventHandler onFrame = (s, e) => {
            double now = watch.Elapsed.TotalMilliseconds;
            (bool on, double top) = Drawn(area, editor.Element);
            bool atClick = on && Math.Abs(top - target.Y) < 1;
            if (atClick && shown < 0) {
              shown = now;
            } else if (!atClick && shown >= 0 && lost < 0) {
              lost = now;
            }
            if (now > blink - 100) {
              frame.Continue = false;
            }
          };
          CompositionTarget.Rendering += onFrame;
          try {
            RawMouse.Clicks(editor.Element, at, 1, 0);
            Dispatcher.PushFrame(frame);
          } finally {
            CompositionTarget.Rendering -= onFrame;
          }

          Assert.Equal(editor.GetCharacterIndexFromLineIndex(2) + 5, editor.CaretIndex);
          Assert.True(shown >= 0 && shown < 100, $"The caret showed at the click after {shown:0} ms.");
          Assert.True(lost < 0, $"The caret showed at {shown:0} ms and went out at {lost:0} ms, before a whole blink of {blink} ms.");
        } finally {
          window.Close();
          WpfAppHost.Pump();
        }
      });
    }
  }
}
