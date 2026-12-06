using System;
using System.Linq;
using System.Windows.Controls;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// What reads a note's text copes with images: the button tooltip and the Text history menu show "[image]", deleting
  /// one image is no big removal, and a selection with an image can't be a saved highlight.
  /// </summary>
  public class NoteImageReadersTests {
    private static readonly string Token = NoteImageText.Token(NoteImageText.HashOf(new byte[] { 1, 2 }));
    private static readonly DateTime Now = new DateTime(2026, 12, 4, 10, 0, 0);

    [Fact]
    public void The_tooltip_shows_an_image_as_image() {
      using (new TempDb()) {
        AppViewModel app = new AppViewModel();
        PanelViewModel win = app.AddPanel("TEST", 0, 0);
        ShortcutViewModel note = ViewModelFactory.NewNoteShortcut(app, null, win);
        win.RootShortcuts.Add(note);
        note.SaveNoteText("Look:" + Token + "\r\n" + Token);
        Assert.Equal(new[] { "Look:[image]", "[image]" }, note.ToolTipLines.Select(l => l.Text));
        Assert.Equal("Look:[image]" + Environment.NewLine + "[image]", note.ToolTipText);
      }
    }

    [Fact]
    public void The_history_menu_shows_an_image_as_image() {
      Assert.Equal("[image] then text", TextHistory.FirstLine(Token + " then text"));
      Assert.Equal("[image]", TextHistory.FirstLine(Token));
      Assert.EndsWith("·  [image]", TextHistory.MenuLine(TextHistory.Stamp(Now), Token, Now));
      // A line is cut after 40 shown characters, an image counting as its word.
      string longLine = Token + new string('a', 50);
      Assert.Equal("[image]" + new string('a', 33) + "…", TextHistory.FirstLine(longLine));
    }

    [Fact]
    public void Deleting_one_image_counts_as_one_character_for_a_big_removal() {
      string before = "a" + Token + "bcdefghij";
      string after = "abcdefghij";
      Assert.False(TextHistory.IsBigRemoval(before, after, NoteImageText.TokenLength));
      // Half the text, images counted as one, still is.
      string many = Token + Token + Token + "ab";
      Assert.True(TextHistory.IsBigRemoval(many, "ab", 3 * NoteImageText.TokenLength));
      // Plain text is counted as before.
      Assert.Equal(TextHistory.IsBigRemoval(50, 100), TextHistory.IsBigRemoval(new string('x', 100), new string('x', 50), 50));
    }

    [Fact]
    public void A_selection_with_an_image_cannot_be_highlighted() {
      Assert.False(TextMatches.IsSearchable("ab" + Token));
      Assert.Empty(NoteHighlights.Parse(NoteHighlights.With("", "ab" + Token, HighlightColors.All.First())));
      NoteImageEditorTests.InNote(() => "ab" + NoteImageEditorTests.Image(10, 10) + "cd", (window, editor) => {
        editor.Select(0, 2 + NoteImageText.TokenLength);
        ContextMenu menu = window.BuildTextMenu();
        StackPanel row = (StackPanel)menu.Items.OfType<MenuItem>().Single(i => (string)i.Tag == "HighlightRow").Header;
        Assert.All(row.Children.OfType<Button>().Where(b => (string)b.Tag != "RemoveHighlight"), b => Assert.False(b.IsEnabled));
        editor.Select(0, 2);
        row = (StackPanel)window.BuildTextMenu().Items.OfType<MenuItem>().Single(i => (string)i.Tag == "HighlightRow").Header;
        Assert.All(row.Children.OfType<Button>().Where(b => (string)b.Tag != "RemoveHighlight"), b => Assert.True(b.IsEnabled));
      });
    }
  }
}
