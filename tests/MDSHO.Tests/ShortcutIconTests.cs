using System;
using System.Collections.Generic;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// What a shortcut points at (folder, file, web link, missing target, command, group), told without looking at it
  /// (learning it is in TargetLearnTests), and the icon glyph each kind shows. Colours are not involved: every shortcut
  /// icon uses the window text colour (see ShortcutIconColorViewTests).
  /// </summary>
  public class ShortcutIconTests : IDisposable {
    private readonly Func<string, bool> oldExists = ShortcutViewModel.DirectoryExists;
    private readonly Func<string, bool> oldFileExists = ShortcutViewModel.FileExists;
    private readonly Action<Action> oldRunner = ShortcutViewModel.BackgroundRunner;
    private readonly Func<string, bool> oldSlow = ShortcutViewModel.IsSlowPath;
    private readonly List<string> checkedPaths = new List<string>();
    private readonly HashSet<string> folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly List<Action> queued = new List<Action>();

    public ShortcutIconTests() {
      ShortcutViewModel.IsSlowPath = p => p.StartsWith(@"\\") || p.StartsWith("Z:") || p.StartsWith("R:");
      ShortcutViewModel.DirectoryExists = p => { checkedPaths.Add(p); return folders.Contains(p); };
      ShortcutViewModel.FileExists = p => { checkedPaths.Add(p); return files.Contains(p); };
      ShortcutViewModel.BackgroundRunner = a => queued.Add(a);
    }
    public void Dispose() {
      ShortcutViewModel.DirectoryExists = oldExists;
      ShortcutViewModel.FileExists = oldFileExists;
      ShortcutViewModel.BackgroundRunner = oldRunner;
      ShortcutViewModel.IsSlowPath = oldSlow;
    }

    private static ShortcutViewModel Make(string target, string ext = ".lnk", bool group = false, bool command = false) {
      return new ShortcutViewModel(null, null, 1, null, "n", target, ext, "g", group, false, null, false, null, command, "cmd.exe", "/c");
    }

    // ---- Target kind ----

    [Fact]
    public void Command_shortcut_is_command_kind_without_check() {
      ShortcutViewModel s = Make("whatever", command: true);
      Assert.Equal(ShortcutTargetKind.Command, s.TargetKind);
      Assert.Empty(checkedPaths);
    }

    [Fact]
    public void Group_is_group_kind() {
      ShortcutViewModel s = Make(null, group: true);
      Assert.Equal(ShortcutTargetKind.Group, s.TargetKind);
      Assert.Empty(checkedPaths);
    }

    [Fact]
    public void Url_shortcut_is_web_link_without_check() {
      ShortcutViewModel s = Make("http://x.com", ".url");
      Assert.Equal(ShortcutTargetKind.WebLink, s.TargetKind);
      Assert.Empty(checkedPaths);
    }

    [Theory]
    [InlineData("https://example.com/page")]
    [InlineData("http://intranet/start")]
    [InlineData("ftp://files.example.com/")]
    public void Lnk_with_a_web_address_target_is_web_link_without_check(string url) {
      Assert.Equal(ShortcutTargetKind.WebLink, Make(url).TargetKind);
      Assert.Empty(checkedPaths);
    }

    [Fact]
    public void Target_change_updates_kind_and_raises_PropertyChanged() {
      ShortcutViewModel s = Make(@"C:\file.txt");
      var raised = new List<string>();
      s.PropertyChanged += (o, e) => raised.Add(e.PropertyName);
      s.Target = @"C:\Work";
      Assert.Equal(ShortcutTargetKind.Folder, s.TargetKind);
      Assert.Contains(nameof(ShortcutViewModel.TargetKind), raised);
    }

    // ---- Slow paths (network, removable, optical) ----

    [Fact]
    public void Default_IsSlowPath_flags_unc_and_treats_errors_as_slow() {
      Func<string, bool> real = oldSlow;
      Assert.True(real(@"\\srv\share\x"));
      Assert.True(real("|:\\bad"));
    }

    // ---- Glyph per kind (MDSHOFont v1.14) ----

    [Theory]
    [InlineData(ShortcutTargetKind.Folder, true, 0xE944)]
    [InlineData(ShortcutTargetKind.Folder, false, 0xE945)]
    [InlineData(ShortcutTargetKind.WebLink, true, 0xE946)]
    [InlineData(ShortcutTargetKind.WebLink, false, 0xE947)]
    [InlineData(ShortcutTargetKind.Missing, true, 0xE92C)]   // warning_s
    [InlineData(ShortcutTargetKind.Missing, false, 0xE92D)]  // warning_o
    [InlineData(ShortcutTargetKind.File, true, 0xE916)]      // shortcut_s, as before
    [InlineData(ShortcutTargetKind.File, false, 0xE917)]
    [InlineData(ShortcutTargetKind.Command, true, 0xE948)]   // run_s
    [InlineData(ShortcutTargetKind.Command, false, 0xE949)]  // run_o
    [InlineData(ShortcutTargetKind.Group, true, 0xE914)]     // shortcuts_s, as before
    [InlineData(ShortcutTargetKind.Group, false, 0xE915)]
    [InlineData(ShortcutTargetKind.Snippet, true, 0xE95A)]   // snippet_s (font v1.20)
    [InlineData(ShortcutTargetKind.Snippet, false, 0xE95B)]  // snippet_o
    public void Each_kind_has_its_glyph_in_the_solid_and_outline_set(ShortcutTargetKind kind, bool solid, int code) {
      Assert.Equal(((char)code).ToString(), new IconGlyphs(solid).ForKind(kind));
    }

    [Fact]
    public void New_glyph_properties_follow_the_solid_icons_setting() {
      IconGlyphs icons = new IconGlyphs(true);
      Assert.Equal("", icons.Folder);
      Assert.Equal("", icons.Globe);
      Assert.Equal("", icons.Warning);
      Assert.Equal("", icons.Run);
      Assert.Equal("", icons.Wizard);
      var raised = new List<string>();
      icons.PropertyChanged += (o, e) => raised.Add(e.PropertyName);
      icons.SolidIcons = false;
      Assert.Equal("", icons.Folder);
      Assert.Equal("", icons.Globe);
      Assert.Equal("", icons.Warning);
      Assert.Equal("", icons.Run);
      Assert.Equal("", icons.Wizard);
      Assert.Contains(nameof(IconGlyphs.Folder), raised);
      Assert.Contains(nameof(IconGlyphs.Globe), raised);
      Assert.Contains(nameof(IconGlyphs.Warning), raised);
      Assert.Contains(nameof(IconGlyphs.Run), raised);
      Assert.Contains(nameof(IconGlyphs.Wizard), raised);
    }

    /// <summary>Font v1.14 dropped the unknown glyph; U+E948/U+E949 are now the run icon, so the property must be gone.</summary>
    [Fact]
    public void Unknown_glyph_is_gone_because_font_v1_14_reuses_its_codes_for_run() {
      Assert.Null(typeof(IconGlyphs).GetProperty("Unknown"));
    }
  }
}
