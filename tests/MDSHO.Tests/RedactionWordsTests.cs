using System;
using System.Collections.Generic;
using System.Linq;
using MDSHO.Core;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>The redacted words of a note (Shortcuts.NoteRedactions): how they are stored, and which text they cover.</summary>
  public class RedactionWordsTests {

    private static string Stored(params string[] words) => words.Aggregate("", NoteRedactions.With);

    private static string[] Covered(string text, params string[] words) =>
      NoteRedactions.Find(text, words).Select(r => text.Substring(r.Start, r.Length)).ToArray();

    [Fact]
    public void Words_are_kept_in_order_once_in_any_case() {
      string stored = Stored("Falcon", "Anna Keller", "FALCON");
      Assert.Equal(new[] { "Falcon", "Anna Keller" }, NoteRedactions.Parse(stored));
      Assert.Equal(new[] { "Anna Keller" }, NoteRedactions.Parse(NoteRedactions.Without(stored, "falcon")));
      Assert.Equal("[]", NoteRedactions.Without(Stored("Falcon"), "Falcon"));
      Assert.Equal("", NoteRedactions.Without("", "Falcon"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"a\":1}")]
    [InlineData("[1,null,\"a\",\"  \"]")]
    public void Nothing_or_a_broken_value_is_no_words(string stored) {
      Assert.Empty(NoteRedactions.Parse(stored));
      Assert.Equal(new[] { "Falcon" }, NoteRedactions.Parse(NoteRedactions.With(stored, "Falcon")));
    }

    [Fact]
    public void Several_lines_become_one_word_per_line_trimmed_and_an_image_splits_too() {
      string image = NoteImageText.Token(new string('a', 64));
      Assert.Equal(new[] { "Anna Keller", "555 0142", "Falcon", "48,500" },
        NoteRedactions.Parse(NoteRedactions.With("", " Anna Keller \r\n\r\n555 0142\nx\rFalcon" + image + "48,500")));
      Assert.True(NoteRedactions.CanRedact("x\r\nab"));
      Assert.False(NoteRedactions.CanRedact("a\r\nb"));
      Assert.False(NoteRedactions.CanRedact(image));
      Assert.False(NoteRedactions.CanRedact(""));
    }

    [Fact]
    public void Every_place_is_covered_in_any_case_and_inside_words() {
      Assert.Equal(new[] { "Falcon", "FALCON", "falcon" }, Covered("Falcon, FALCON and subfalcons", "Falcon"));
      Assert.Equal(3, NoteRedactions.Places("Falcon, FALCON and subfalcons", "falcon"));
    }

    [Fact]
    public void There_is_no_limit() {
      string text = string.Concat(Enumerable.Repeat("ab ", 25000));
      Assert.Equal(25000, NoteRedactions.Find(text, new[] { "ab" }).Count);
      Assert.Equal(25000, NoteRedactions.Places(text, "ab"));
    }

    [Fact]
    public void Words_that_overlap_share_one_bar() {
      Assert.Equal(new[] { "Anna Keller", "Anna" }, Covered("Anna Keller and Anna", "Anna", "Anna Keller"));
      Assert.Equal(new[] { "Anna Keller Street" }, Covered("Anna Keller Street", "Anna Keller", "Keller Street"));
      // A word that overlaps itself leaves nothing over.
      Assert.Equal(new[] { "ababa" }, Covered("ababa", "aba"));
      Assert.Equal(new[] { "aaa" }, Covered("aaa", "aa"));
      // Side by side they stay two.
      Assert.Equal(new[] { "Anna", "Anna" }, Covered("AnnaAnna", "Anna"));
    }

    [Fact]
    public void The_id_of_an_image_is_never_covered_but_the_words_beside_it_are() {
      string image = NoteImageText.Token(new string('e', 64));
      string text = "Anna" + image + "Anna";
      Assert.Equal(new[] { (0, 4), (4 + image.Length, 4) }, NoteRedactions.Find(text, new[] { "Anna", image.Substring(3, 5) }));
    }

    [Fact]
    public void The_word_of_a_bar_is_the_longest_one_there() {
      string[] words = { "Anna", "Anna Keller", "Keller" };
      string text = "Anna Keller, Anna";
      Assert.Equal("Anna Keller", NoteRedactions.WordAt(text, words, 0));
      Assert.Equal("Anna Keller", NoteRedactions.WordAt(text, words, 10));
      Assert.Null(NoteRedactions.WordAt(text, words, 11));
      Assert.Equal("Anna", NoteRedactions.WordAt(text, words, 13));
      Assert.Null(NoteRedactions.WordAt(text, words, 17));
    }

    [Fact]
    public void Merging_two_lists_keeps_the_words_of_both() {
      string merged = NoteRedactions.Merge(Stored("Falcon", "Anna"), Stored("anna", "48,500"));
      Assert.Equal(new[] { "Falcon", "Anna", "48,500" }, NoteRedactions.Parse(merged));
      Assert.Equal("", NoteRedactions.Merge("", null));
      Assert.Equal("[]", NoteRedactions.Merge("[]", ""));
    }

    [Fact]
    public void Covering_a_text_leaves_one_mark_per_bar() {
      string bar = NoteRedactions.Bar.ToString();
      Assert.Equal("Call " + bar + ", " + bar + "s", NoteRedactions.Cover("Call Anna Keller, falcons", new[] { "Falcon", "Anna", "Anna Keller" }));
      Assert.Equal("Nothing", NoteRedactions.Cover("Nothing", Array.Empty<string>()));
      Assert.Equal("", NoteRedactions.Cover(null, new[] { "Falcon" }));
    }
  }
}
