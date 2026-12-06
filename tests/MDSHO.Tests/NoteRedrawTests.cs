using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A note doesn't lay out its lines and pictures again for nothing: not on each step of a resize, and not when the
  /// window gets or loses the keyboard. Laying them out again made clicks and resizing lag in notes with images.
  /// </summary>
  public class NoteRedrawTests {

    private static string Note() {
      string image = NoteImageEditorTests.Image(800, 450);
      return string.Join("\r\n", Enumerable.Range(1, 40).Select(i => i == 3 ? image : "Line number " + i + " with a few words"));
    }

    private static Image TheImage(INoteEditor editor) => Assert.Single(NoteImageEditorTests.Images(editor));

    private static void InShownNote(Action<TextEditWindow, INoteEditor> check) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText(Note());
        window = TextEditWindow.ForNote(window.Shortcut);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = 100;
        window.Top = 100;
        window.Width = 600;
        window.Height = 500;
        window.Show();
        window.Activate();
        try {
          WpfAppHost.Pump();
          INoteEditor editor = window.Editor;
          editor.WrapText = true;
          editor.Select(0, 0);
          editor.Focus();
          WpfAppHost.Pump();
          check(window, editor);
        } finally {
          window.Close();
          WpfAppHost.Pump();
        }
      });
    }

    [Fact]
    public void Resizing_the_window_up_and_down_keeps_the_picture_laid_out() {
      InShownNote((window, editor) => {
        Assert.Equal(Visibility.Visible, NoteImageEditorTests.All<System.Windows.Controls.Primitives.ScrollBar>(editor.Element).Single(b => b.Orientation == System.Windows.Controls.Orientation.Vertical).Visibility);
        Image before = TheImage(editor);
        for (int i = 0; i < 4; i++) {
          window.Height += i < 2 ? 10 : -10;
          window.UpdateLayout();
          WpfAppHost.Pump();
          Assert.Same(before, TheImage(editor));
        }
      });
    }

    [Fact]
    public void Losing_and_getting_the_keyboard_keeps_the_picture_laid_out() {
      InShownNote((window, editor) => {
        Assert.True(editor.IsKeyboardFocused);
        Image before = TheImage(editor);
        Window other = new Window { Width = 100, Height = 100, Left = 800, Top = 100, WindowStartupLocation = WindowStartupLocation.Manual };
        other.Show();
        other.Activate();
        WpfAppHost.Pump();
        Assert.False(editor.IsKeyboardFocused);
        Assert.Same(before, TheImage(editor));
        other.Close();
        window.Activate();
        editor.Focus();
        WpfAppHost.Pump();
        Assert.True(editor.IsKeyboardFocused);
        Assert.Same(before, TheImage(editor));
      });
    }
  }
}
