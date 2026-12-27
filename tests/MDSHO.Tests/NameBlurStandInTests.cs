using System;
using System.Linq;
using MDSHO.Core;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.9.1: the made-up letters of a blurred name are as many as the name has, with its capitals, digits and spaces, and
  /// tell nothing else about it.
  /// </summary>
  public class NameBlurStandInTests {

    // A = capital, a = small letter, 0 = digit, - = sign, space.
    private static string Kinds(string text) => string.Concat(text.Select(c =>
      c == ' ' ? ' ' : char.IsUpper(c) ? 'A' : char.IsLetter(c) ? 'a' : char.IsDigit(c) ? '0' : '-'));

    [Theory]
    [InlineData("Mail", "Aaaa")]
    [InlineData("VPN", "AAA")]
    [InlineData("a", "a")]
    [InlineData("My Notes 2026", "Aa Aaaaa 0000")]
    [InlineData("{SRV-01}", "-AAA-00-")]
    [InlineData("\u00C7a va \u00EB", "Aa aa a")] // letters with marks
    [InlineData("e\u0301t", "aa")] // a mark of its own has no width
    [InlineData("a\tb", "a a")]
    [InlineData("\u65E5\u672C", "aaaa")] // wide letters
    [InlineData("\U0001F600!", "---")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void It_has_the_length_capitals_digits_and_spaces_of_the_name(string name, string kinds) {
      Assert.Equal(kinds, Kinds(NameBlurs.StandIn(name, 7)));
    }

    [Fact]
    public void Names_that_look_alike_get_the_same_letters_so_it_tells_nothing_more() {
      Assert.Equal(NameBlurs.StandIn("Bank 12", 7), NameBlurs.StandIn("Shop 90", 7));
      // Equal letters in the name are not equal in the stand-in either.
      Assert.True(NameBlurs.StandIn("aaaaaaaaaaaa", 7).Distinct().Count() > 2);
    }

    [Fact]
    public void Two_buttons_with_the_same_name_look_different_and_one_button_always_the_same() {
      Assert.Equal(NameBlurs.StandIn("Passwords", 7), NameBlurs.StandIn("Passwords", 7));
      Assert.True(Enumerable.Range(1, 20).Select(id => NameBlurs.StandIn("Passwords", id)).Distinct().Count() > 15);
    }

    [Fact]
    public void A_very_long_name_is_cut() {
      Assert.Equal(NameBlurs.LongestStandIn, NameBlurs.StandIn(new string('x', 5000), 7).Length);
    }
  }
}
