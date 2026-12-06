using System.Windows.Controls;
using System.Windows.Documents;
using MDSHO.Editors;
using MDSHO.Helpers;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Note, comment and snippet windows take tabs: Tab types a tab (Ctrl+Tab moves focus), and pasted tabs stay tabs
  /// (WPF turns them into spaces when a text box doesn't take tabs).
  /// </summary>
  public class TextTabTests {

    [Theory]
    [InlineData("note")]
    [InlineData("comment")]
    [InlineData("snippet")]
    public void Tab_types_a_tab(string kind) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, kind);
        LiveHighlightTests.Shown(window, () => {
          INoteEditor editor = window.Editor;
          Assert.True(editor.TabTypesTab);
          editor.Text = "ab";
          editor.CaretIndex = 1;
          // What the Tab key runs in a text box.
          Assert.True(EditingCommands.TabForward.CanExecute(null, editor.InputElement));
          EditingCommands.TabForward.Execute(null, editor.InputElement);
          WpfAppHost.Pump();
          Assert.Equal("a\tb", editor.Text);
        });
      });
    }
  }
}
