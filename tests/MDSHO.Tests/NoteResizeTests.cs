using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.Rendering;
using MDSHO.Editors;
using Xunit;
using Xunit.Abstractions;

namespace MDSHO.Tests {

  /// <summary>
  /// Dragging a note with a picture taller and back settles at each step. The picture fit the view's width, which the
  /// vertical scroll bar takes from: the bar coming made the picture shorter, so the bar went, so the picture grew back,
  /// and the note laid itself out again and again.
  /// </summary>
  public class NoteResizeTests {
    private readonly ITestOutputHelper output;

    public NoteResizeTests(ITestOutputHelper output) {
      this.output = output;
    }

    // Like the note it was seen in: lines of these lengths, a 1308x916 picture in the 9th, Courier New 12, 640x780.
    private static string Note() {
      int[] lengths = { 146, 0, 8, 0, 123, 129, 123, 33, 192, 0, 99 };
      string image = NoteImageEditorTests.Image(1308, 916);
      return string.Join("\r\n", lengths.Select((n, i) => {
        string words = string.Concat(Enumerable.Repeat("word ", 50));
        return i == 8 ? words.Substring(0, 8) + image + words.Substring(0, n - 8 - image.Length) : words.Substring(0, n);
      }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dragging_a_note_with_a_picture_taller_and_back_settles_at_each_step(bool wrap) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText(Note());
        window = TextEditWindow.ForNote(window.Shortcut);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = 0;
        window.Top = 0;
        window.Width = 640;
        window.Height = 780;
        window.Show();
        try {
          WpfAppHost.Pump();
          INoteEditor editor = window.Editor;
          editor.FontFamily = new FontFamily("Courier New");
          editor.FontSize = 12 * 96 / 72.0;
          editor.WrapText = wrap;
          WpfAppHost.Pump();
          TextView view = WpfAppHost.VisualDescendants<TextView>(editor.Element).First();
          int rebuildsOfLines = 0;
          EventHandler counter = (s, e) => rebuildsOfLines++;
          view.VisualLinesChanged += counter;
          int worstLines = 0, pictureRebuilds = 0;
          double worstStep = 0;
          string worstAt = "";
          try {
            Image picture = NoteImageEditorTests.Images(editor).SingleOrDefault();
            foreach (int height in Heights()) {
              rebuildsOfLines = 0;
              Stopwatch watch = Stopwatch.StartNew();
              window.Height = height;
              window.UpdateLayout();
              double step = watch.Elapsed.TotalMilliseconds;
              // Gives a loop time to show: runs what the step queued, and up to 60 ms more while work keeps coming.
              Settle(60);
              if (rebuildsOfLines > worstLines) {
                worstLines = rebuildsOfLines;
                worstAt = "height " + height;
              }
              worstStep = Math.Max(worstStep, step);
              if (step > 100 || rebuildsOfLines > 4) {
                this.output.WriteLine($"  height {height}: {step:0} ms, lines laid out {rebuildsOfLines} times");
              }
              // With Wrap on the picture can be scrolled out of sight at small heights.
              Image now = NoteImageEditorTests.Images(editor).SingleOrDefault();
              if (now != null && picture != null && !ReferenceEquals(now, picture)) {
                pictureRebuilds++;
              }
              picture = now ?? picture;
            }
          } finally {
            view.VisualLinesChanged -= counter;
          }
          this.output.WriteLine($"wrap {wrap}: lines laid out at most {worstLines} times in a step ({worstAt}), longest step {worstStep:0} ms, picture rebuilt {pictureRebuilds} times");
          Assert.True(worstLines <= 4, $"The note kept laying itself out: {worstLines} times in one step, at {worstAt}.");
          Assert.True(worstStep < 500, $"A step took {worstStep:0} ms.");
          Assert.True(wrap || pictureRebuilds == 0, $"Only the height changed, yet the picture was rebuilt {pictureRebuilds} times.");
        } finally {
          window.Close();
          WpfAppHost.Pump();
        }
      });
    }

    // Down to small, up past the screen, and back.
    private static int[] Heights() {
      return Enumerable.Range(0, 120).Select(i => 780 - 4 * i)
        .Concat(Enumerable.Range(0, 240).Select(i => 300 + 4 * i))
        .Concat(Enumerable.Range(0, 240).Select(i => 1260 - 4 * i)).ToArray();
    }

    // Runs the dispatcher until nothing is queued (layout and rendering done), or for at most this long when work keeps
    // coming, as it does while the note lays itself out again and again.
    private static void Settle(int ms) {
      DispatcherFrame frame = new DispatcherFrame();
      DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(ms) };
      timer.Tick += (s, e) => {
        timer.Stop();
        frame.Continue = false;
      };
      timer.Start();
      Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => {
        timer.Stop();
        frame.Continue = false;
      }));
      Dispatcher.PushFrame(frame);
    }
  }
}
