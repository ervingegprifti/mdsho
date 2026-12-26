using System;
using System.Globalization;
using MDSHO.Core;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The text history rules (1.22.0) that need no window: what a big removal is, how a copy is stamped, and how the menu
  /// labels it ("Today 14:05:09", "Yesterday 18:30:00", "19 Nov 16:44:00" and the first line, "(empty)" for an empty text).
  /// Nothing is time-based; the times are only labels.
  /// </summary>
  public class TextHistoryRuleTests {
    private static readonly DateTime T0 = new DateTime(2026, 11, 21, 9, 0, 0);

    [Fact]
    public void Nothing_is_time_based() {
      Assert.DoesNotContain(typeof(TextHistory).GetFields(), f => f.FieldType == typeof(TimeSpan));
    }

    [Theory]
    [InlineData(100, 50)]   // half the text
    [InlineData(100, 100)]  // cut all, select all and delete
    [InlineData(1000, 200)] // 200 characters
    [InlineData(1, 1)]
    public void A_single_edit_that_removes_a_lot_is_a_big_removal(int lengthBefore, int removed) {
      Assert.True(TextHistory.IsBigRemoval(removed, lengthBefore));
    }

    [Theory]
    [InlineData(100, 49)]
    [InlineData(1000, 199)]
    [InlineData(0, 0)]
    public void A_smaller_removal_is_not(int lengthBefore, int removed) {
      Assert.False(TextHistory.IsBigRemoval(removed, lengthBefore));
    }

    // 1.22.2: the time shows seconds.
    [Fact]
    public void The_time_says_today_yesterday_or_the_day_and_month_with_seconds() {
      DateTime now = new DateTime(2026, 11, 21, 15, 0, 0);
      Assert.Equal("Today 14:05:09", TextHistory.TimeLabel("2026-11-21T14:05:09", now));
      Assert.Equal("Yesterday 14:05:09", TextHistory.TimeLabel("2026-11-20T14:05:09", now));
      Assert.Equal("19 Nov 14:05:09", TextHistory.TimeLabel("2026-11-19T14:05:09", now));
      Assert.Equal("19 Nov 2025 14:05:09", TextHistory.TimeLabel("2025-11-19T14:05:09", now));
      Assert.Equal("3 Jan 2025 08:00:00", TextHistory.TimeLabel("2025-01-03T08:00:00", now));
      Assert.Equal("Yesterday 23:59:59", TextHistory.TimeLabel("2026-12-31T23:59:59", new DateTime(2027, 1, 1, 0, 5, 0)));
      Assert.Equal("", TextHistory.TimeLabel("", now));
      Assert.Equal("", TextHistory.TimeLabel("not a time", now));
    }

    [Fact]
    public void A_menu_line_is_only_the_time() {
      DateTime now = new DateTime(2026, 11, 21, 15, 0, 0);
      Assert.Equal("Today 14:05:00", TextHistory.MenuLine("2026-11-21T14:05:00", now, ""));
      Assert.Equal("Yesterday 18:30:00", TextHistory.MenuLine("2026-11-20T18:30:00", now, null));
      // A time that can't be read still gives the item a name.
      Assert.Equal("Unknown time", TextHistory.MenuLine("bad", now, ""));
      Assert.Equal("Unknown time  ·  from Work PC", TextHistory.MenuLine("", now, "Work PC"));
    }

    [Theory]
    [InlineData("abc", "abc", -1)]
    [InlineData("", "", -1)]
    [InlineData(null, "a", 0)]
    [InlineData("abc", "abX", 2)]
    [InlineData("abc", "ab", 2)]
    [InlineData("ab", "abc", 2)]
    [InlineData("abc", "", 0)]
    // Never between the two characters of a line end or of an emoji.
    [InlineData("a\r\nb", "a\rb", 2)]
    [InlineData("a\rb", "a\r\nb", 1)]
    [InlineData("a\uD83D\uDE00", "a\uD83D\uDE01", 1)]
    public void The_first_difference_is_a_place_in_the_earlier_text(string current, string earlier, int expected) {
      Assert.Equal(expected, TextHistory.FirstDifference(current, earlier));
    }

    [Fact]
    public void Another_picture_differs_from_its_start() {
      string one = NoteImageText.Token(new string('a', 64)), other = NoteImageText.Token(new string('a', 63) + "b");
      Assert.Equal(3, TextHistory.FirstDifference("abc" + one, "abc" + other));
    }

    [Fact]
    public void The_stamp_is_iso_local_time_to_the_second() {
      Assert.Equal("2026-11-21T09:00:00", TextHistory.Stamp(T0));
      Assert.Equal(T0, DateTime.ParseExact(TextHistory.Stamp(T0), "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture));
    }
  }
}
