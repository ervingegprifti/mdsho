using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MDSHO.Common;
using MDSHO.Data;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>Reading CHANGELOG.md for What's new: versions, groups, items and bold text; which versions an update covers.</summary>
  public class ChangelogTests {
    private const string Sample = "# Changelog\r\n\r\nIntro text.\r\n- not a change\r\n\r\n## [2.10.0]\r\n\r\n### Added\r\n\r\n- **Pins** on\r\n  every panel.\r\n- Second.\r\n\r\n"
      + "### Fixed\r\n\r\n- A fix with `code` and [a link](https://example.com).\r\n\r\n## 2.9.0 - 2026-12-01\r\n\r\n### Changed\r\n\r\n- Nine.\r\n\r\n### Added\r\n\r\n- Nine new.\r\n\r\n"
      + "## [Unreleased]\r\n\r\n### Added\r\n\r\n- Hidden.\r\n\r\n## [1.30.0]\r\n\r\n### Fixed\r\n\r\n- Old.\r\n\r\n[2.10.0]: https://example.com/2.10.0\r\n";

    private static string[] Texts(IEnumerable<ChangeGroup> groups) {
      return groups.SelectMany(g => g.Items.Select(i => g.Kind + ": " + i.Text)).ToArray();
    }

    private static string RealFile() {
      return File.ReadAllText(Path.Combine(ThirdPartyNoticesTests.RepoRoot(), "CHANGELOG.md"));
    }

    [Fact]
    public void Reads_versions_groups_and_wrapped_items() {
      IReadOnlyList<ChangelogVersion> versions = Changelog.Parse(Sample);
      Assert.Equal(new[] { "2.10.0", "2.9.0", "1.30.0" }, versions.Select(v => v.Version.ToString()));
      Assert.Equal(new[] { "New: Pins on every panel.", "New: Second.", "Fixed: A fix with code and a link." }, Texts(versions[0].Groups));
      // New comes before Changed, whatever the order in the file.
      Assert.Equal(new[] { "New: Nine new.", "Changed: Nine." }, Texts(versions[1].Groups));
    }

    [Fact]
    public void Bold_text_is_kept_and_the_rest_is_plain() {
      ChangeItem item = Changelog.Parse("## [2.0.0]\n### Added\n- The **Keep on top** pin, *not bold*, **`x`** and [**b** c](u).").Single().Groups.Single().Items.Single();
      Assert.Equal(new[] { new ChangeSpan("The ", false), new ChangeSpan("Keep on top", true), new ChangeSpan(" pin, *not bold*, ", false),
        new ChangeSpan("x", true), new ChangeSpan(" and ", false), new ChangeSpan("b", true), new ChangeSpan(" c.", false) }, item.Spans);
    }

    [Fact]
    public void An_unknown_group_counts_as_changed_and_empty_text_gives_nothing() {
      Assert.Equal(new[] { "Changed: Gone." }, Texts(Changelog.Parse("## [2.0.0]\n### Removed\n- Gone.\n").Single().Groups));
      Assert.Empty(Changelog.Parse(""));
      Assert.Empty(Changelog.Parse(null));
    }

    [Theory]
    [InlineData("2.6.0", "2.6.0")]
    [InlineData("2.6.0.41", "2.6.0")]
    [InlineData("2.6", null)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_version_is_three_numbers(string text, string expected) {
      Assert.Equal(expected, Changelog.ParseVersion(text)?.ToString());
    }

    [Fact]
    public void Skipped_versions_are_merged_newest_first_by_kind() {
      IReadOnlyList<ChangelogVersion> versions = Changelog.Parse(
        "## [2.10.0]\n### Fixed\n- F10.\n### Added\n- A10.\n## [2.9.1]\n### Changed\n- C91.\n## [2.9.0]\n### Added\n- A90.\n### Fixed\n- F90.\n## [2.2.0]\n### Added\n- A22.\n");
      Assert.Equal(new[] { "New: A10.", "New: A90.", "Changed: C91.", "Fixed: F10.", "Fixed: F90." }, Texts(Changelog.Since(versions, new Version(2, 2, 0), new Version(2, 10, 0))));
      // 2.10 comes after 2.9.
      Assert.Equal(new[] { "New: A10.", "Fixed: F10." }, Texts(Changelog.Since(versions, new Version(2, 9, 1), new Version(2, 10, 0))));
      Assert.Equal(new[] { "Changed: C91." }, Texts(Changelog.Since(versions, new Version(2, 9, 0), new Version(2, 9, 1))));
      Assert.Empty(Changelog.Since(versions, new Version(2, 10, 0), new Version(2, 10, 0)));
      Assert.Empty(Changelog.Since(versions, new Version(2, 10, 0), new Version(2, 9, 0)));
    }

    [Fact]
    public void Versions_before_2_0_0_are_never_shown() {
      IReadOnlyList<ChangelogVersion> versions = Changelog.Parse("## [2.0.0]\n### Added\n- Sync.\n## [1.30.0]\n### Added\n- Old.\n");
      Assert.Equal(new[] { "New: Sync." }, Texts(Changelog.Since(versions, new Version(1, 0, 0), new Version(2, 0, 0))));
    }

    // ---- The real file ----

    [Fact]
    public void The_real_changelog_reads_and_its_top_version_is_the_app_version() {
      IReadOnlyList<ChangelogVersion> versions = Changelog.Parse(RealFile());
      Assert.Equal(DataExporter.AppVersion(), versions[0].Version.ToString());
      Assert.Equal(versions.Select(v => v.Version).OrderByDescending(v => v), versions.Select(v => v.Version));
      Assert.Equal(versions.Count, versions.Select(v => v.Version).Distinct().Count());
      Assert.All(versions.Where(v => v.Version >= Changelog.Oldest), v => Assert.NotEmpty(v.Groups));
      Assert.All(versions.SelectMany(v => v.Groups).SelectMany(g => g.Items), i => Assert.False(string.IsNullOrWhiteSpace(i.Text)));
      Assert.Contains(versions, v => v.Version == Changelog.Oldest);
    }

    [Fact]
    public void Every_change_line_of_the_shown_versions_is_read() {
      string shown = Regex.Split(RealFile().Replace("\r", ""), @"^## \[1\.", RegexOptions.Multiline)[0];
      int lines = Regex.Matches(shown.Substring(shown.IndexOf("\n## [")), @"^- ", RegexOptions.Multiline).Count;
      Assert.True(lines > 40, "Only " + lines + " changes");
      Assert.Equal(lines, Changelog.Parse(RealFile()).Where(v => v.Version >= Changelog.Oldest).SelectMany(v => v.Groups).Sum(g => g.Items.Count));
    }

    [Fact]
    public void The_shown_changes_have_no_markdown_left_and_no_jargon() {
      foreach (ChangelogVersion version in Changelog.Parse(RealFile()).Where(v => v.Version >= Changelog.Oldest)) {
        foreach (string text in version.Groups.SelectMany(g => g.Items).Select(i => i.Text)) {
          Assert.False(text.Contains("**") || text.Contains('`') || text.Contains("]("), version.Version + ": " + text);
          foreach (string word in new[] { "database version", "db version", "sync format", "caret", "modal", "inline", ".cs", ".xaml" }) {
            Assert.False(text.Contains(word, StringComparison.OrdinalIgnoreCase), version.Version + " says \"" + word + "\": " + text);
          }
        }
      }
    }
  }
}
