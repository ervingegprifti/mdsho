using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MDSHO.Common {

  /// <summary>The groups What's new shows, in this order.</summary>
  public enum ChangeKind {
    /// <summary>"Added" in the changelog.</summary>
    New,
    /// <summary>"Changed" in the changelog (and any heading that is not Added or Fixed).</summary>
    Changed,
    /// <summary>"Fixed" in the changelog.</summary>
    Fixed
  }

  /// <summary>A piece of an item's text, bold or not.</summary>
  public sealed record ChangeSpan(string Text, bool Bold);

  /// <summary>One change.</summary>
  public sealed record ChangeItem(IReadOnlyList<ChangeSpan> Spans) {
    /// <summary>The plain text.</summary>
    public string Text => string.Concat(Spans.Select(s => s.Text));

    /// <summary>The version the change came with.</summary>
    public Version Version { get; init; }
  }

  /// <summary>The changes of one kind.</summary>
  public sealed record ChangeGroup(ChangeKind Kind, IReadOnlyList<ChangeItem> Items);

  /// <summary>One version of the changelog and its changes, grouped in the order of <see cref="ChangeKind"/>.</summary>
  public sealed record ChangelogVersion(Version Version, IReadOnlyList<ChangeGroup> Groups);

  /// <summary>The changes of all versions with one Major.Minor, such as 2.5.0 to 2.5.3; each item has its exact version.</summary>
  public sealed record ChangelogSection(int Major, int Minor, IReadOnlyList<ChangeGroup> Groups) {
    /// <summary>"2.5".</summary>
    public string Name => Major + "." + Minor;

    /// <summary>True when <paramref name="version"/> is one of this section's.</summary>
    public bool Has(Version version) => version != null && version.Major == Major && version.Minor == Minor;
  }

  /// <summary>
  /// Reads CHANGELOG.md for What's new: "## [2.6.0]" headings, "### Added/Changed/Fixed" groups and "- " items, which may
  /// wrap. **Bold** stays bold; of `code` and [links](url) only the text stays. Everything else is skipped.
  /// </summary>
  public static class Changelog {
    /// <summary>The oldest version What's new shows; older ones are on GitHub.</summary>
    public static readonly Version Oldest = new Version(2, 0, 0);

    private static readonly Regex VersionHeading = new Regex(@"^##\s+\[?(\d+\.\d+\.\d+)\b");
    private static readonly Regex Item = new Regex(@"^\s*[-*]\s+(.+)$");
    private static readonly Regex Markup = new Regex(@"\*\*(?<bold>.+?)\*\*|`(?<code>[^`]+)`|\[(?<link>[^\]]+)\]\([^)]*\)");

    /// <summary>The versions in <paramref name="markdown"/>, in the order of the file.</summary>
    public static IReadOnlyList<ChangelogVersion> Parse(string markdown) {
      List<ChangelogVersion> versions = new List<ChangelogVersion>();
      List<(ChangeKind Kind, string Text)> changes = null;
      ChangeKind? kind = null;
      bool inItem = false;
      foreach (string raw in (markdown ?? "").Split('\n')) {
        string line = raw.TrimEnd();
        if (line.StartsWith('#')) {
          inItem = false;
          if (line.StartsWith("### ", StringComparison.Ordinal)) {
            kind = KindOf(line.Substring(4).Trim());
          } else {
            FinishVersion(versions, changes);
            changes = null;
            kind = null;
            Match heading = VersionHeading.Match(line);
            if (heading.Success) {
              changes = new List<(ChangeKind, string)>();
              versions.Add(new ChangelogVersion(Version.Parse(heading.Groups[1].Value), Array.Empty<ChangeGroup>()));
            }
          }
        } else if (line.Length == 0) {
          inItem = false;
        } else if (changes != null && kind != null) {
          Match item = Item.Match(line);
          if (item.Success) {
            changes.Add((kind.Value, item.Groups[1].Value));
            inItem = true;
          } else if (inItem) {
            changes[changes.Count - 1] = (kind.Value, changes[changes.Count - 1].Text + " " + line.Trim());
          }
        }
      }
      FinishVersion(versions, changes);
      return versions;
    }

    /// <summary>
    /// The changes of every version after <paramref name="from"/> up to and including <paramref name="to"/>, never older
    /// than <see cref="Oldest"/>, merged into one list per kind.
    /// </summary>
    public static IReadOnlyList<ChangeGroup> Since(IReadOnlyList<ChangelogVersion> versions, Version from, Version to) {
      return Merge(versions.Where(v => v.Version > from && v.Version <= to && v.Version >= Oldest));
    }

    /// <summary>
    /// The versions as one section per Major.Minor, newest first. In each kind the newest version's changes come first, then
    /// the order of the file.
    /// </summary>
    public static IReadOnlyList<ChangelogSection> Sections(IReadOnlyList<ChangelogVersion> versions) {
      return versions.GroupBy(v => (v.Version.Major, v.Version.Minor)).OrderByDescending(g => g.Key)
        .Select(g => new ChangelogSection(g.Key.Major, g.Key.Minor, Merge(g))).ToList();
    }

    /// <summary>Reads "2.6.0" (a fourth part is dropped); null when it is not a version.</summary>
    public static Version ParseVersion(string text) {
      return Version.TryParse(text, out Version v) && v.Build >= 0 ? new Version(v.Major, v.Minor, v.Build) : null;
    }

    // Gives the last version its changes, now that they are all read.
    private static void FinishVersion(List<ChangelogVersion> versions, List<(ChangeKind Kind, string Text)> changes) {
      if (changes != null) {
        ChangelogVersion last = versions[versions.Count - 1];
        versions[versions.Count - 1] = last with { Groups = Group(changes.Select(c => (c.Kind, new ChangeItem(Spans(c.Text, false)) { Version = last.Version }))) };
      }
    }

    // One list per kind, the newest version's changes first.
    private static List<ChangeGroup> Merge(IEnumerable<ChangelogVersion> versions) {
      return Group(versions.OrderByDescending(v => v.Version).SelectMany(v => v.Groups).SelectMany(g => g.Items.Select(i => (g.Kind, i))));
    }

    private static List<ChangeGroup> Group(IEnumerable<(ChangeKind Kind, ChangeItem Item)> changes) {
      return changes.GroupBy(c => c.Kind).OrderBy(g => g.Key).Select(g => new ChangeGroup(g.Key, g.Select(c => c.Item).ToList())).ToList();
    }

    private static ChangeKind KindOf(string heading) {
      return heading == "Added" ? ChangeKind.New : heading == "Fixed" ? ChangeKind.Fixed : ChangeKind.Changed;
    }

    private static List<ChangeSpan> Spans(string text, bool bold) {
      List<ChangeSpan> spans = new List<ChangeSpan>();
      void Add(ChangeSpan span) {
        // Neighbours of one look are one piece.
        if (spans.Count > 0 && spans[spans.Count - 1].Bold == span.Bold) {
          spans[spans.Count - 1] = new ChangeSpan(spans[spans.Count - 1].Text + span.Text, span.Bold);
        } else if (span.Text.Length > 0) {
          spans.Add(span);
        }
      }
      int at = 0;
      foreach (Match m in Markup.Matches(text)) {
        Add(new ChangeSpan(text.Substring(at, m.Index - at), bold));
        if (m.Groups["code"].Success) {
          Add(new ChangeSpan(m.Groups["code"].Value, bold));
        } else {
          bool isBold = m.Groups["bold"].Success;
          Spans(m.Groups[isBold ? "bold" : "link"].Value, bold || isBold).ForEach(Add);
        }
        at = m.Index + m.Length;
      }
      Add(new ChangeSpan(text.Substring(at), bold));
      return spans;
    }
  }
}
