using System;
using System.Linq;
using System.Security.Cryptography;
using MDSHO.Core;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// How an image sits in a note's text: U+FFFC and then its PNG's SHA-256, one private-use character (U+E000 to
  /// U+E0FF) per byte. Anything else is plain text.
  /// </summary>
  public class NoteImageTextTests {
    private static readonly string HashA = Convert.ToHexStringLower(SHA256.HashData(new byte[] { 1, 2, 3 }));
    private static readonly string HashB = Convert.ToHexStringLower(SHA256.HashData(new byte[] { 4, 5, 6 }));

    [Fact]
    public void A_token_is_the_marker_and_one_character_per_hash_byte() {
      string token = NoteImageText.Token(HashA);
      Assert.Equal(NoteImageText.TokenLength, token.Length);
      Assert.Equal(33, token.Length);
      Assert.Equal('￼', token[0]);
      Assert.All(token.Skip(1), c => Assert.InRange(c, '', ''));
      Assert.Equal(HashA, NoteImageText.HashAt(token, 0));
    }

    [Fact]
    public void The_hash_of_png_bytes_is_their_lowercase_sha256() {
      Assert.Equal(HashA, NoteImageText.HashOf(new byte[] { 1, 2, 3 }));
    }

    [Fact]
    public void Images_are_found_in_order_with_their_places() {
      string text = "ab" + NoteImageText.Token(HashA) + "c\r\n" + NoteImageText.Token(HashB) + NoteImageText.Token(HashA);
      var found = NoteImageText.Find(text).ToList();
      Assert.Equal(new[] { 2, 38, 71 }, found.Select(f => f.Index));
      Assert.Equal(new[] { HashA, HashB, HashA }, found.Select(f => f.Hash));
      Assert.Equal(new[] { HashA, HashB }, NoteImageText.Hashes(text));
      Assert.True(NoteImageText.HasImage(text));
      Assert.False(NoteImageText.HasImage("plain"));
    }

    [Fact]
    public void Strip_takes_the_images_out_and_words_shows_them_as_image() {
      string text = "Look:" + NoteImageText.Token(HashA) + " here";
      Assert.Equal("Look: here", NoteImageText.Strip(text));
      Assert.Equal("Look:[image] here", NoteImageText.AsWords(text));
      Assert.Equal("[image]", NoteImageText.ImageWord);
    }

    [Theory]
    [InlineData("￼")]
    [InlineData("a￼b")]
    [InlineData("")]
    [InlineData("￼")]
    public void A_lone_marker_or_lone_private_use_characters_stay_text(string text) {
      Assert.Empty(NoteImageText.Find(text));
      Assert.Equal(text, NoteImageText.Strip(text));
      Assert.Equal(text, NoteImageText.AsWords(text));
      Assert.False(NoteImageText.IsTokenAt(text, 0));
    }

    [Fact]
    public void A_token_cut_short_or_with_a_wrong_character_stays_text() {
      string token = NoteImageText.Token(HashA);
      string shortOne = token.Substring(0, 32) + "x";
      string wrong = token.Substring(0, 10) + "" + token.Substring(11);
      Assert.Empty(NoteImageText.Find(shortOne));
      Assert.Empty(NoteImageText.Find(wrong));
      Assert.Empty(NoteImageText.Find(token.Substring(0, 32)));
    }

    [Fact]
    public void Clean_takes_images_and_lone_markers_out_of_text_from_other_apps() {
      string text = "a￼b" + NoteImageText.Token(HashA) + "c";
      Assert.Equal("abc", NoteImageText.Clean(text));
      Assert.Equal("", NoteImageText.Clean(null));
    }

    [Fact]
    public void Null_text_has_no_images() {
      Assert.Empty(NoteImageText.Find(null));
      Assert.Equal("", NoteImageText.Strip(null));
      Assert.Equal("", NoteImageText.AsWords(null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("zz00000000000000000000000000000000000000000000000000000000000000")]
    public void A_bad_hash_makes_no_token(string hash) {
      Assert.Throws<ArgumentException>(() => NoteImageText.Token(hash));
    }
  }
}
