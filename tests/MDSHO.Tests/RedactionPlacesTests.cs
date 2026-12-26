using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Automation.Text;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Shapes;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The other places that show a note's text cover its redacted words too: the panel tooltip, Text history and screen
  /// readers; and an open note takes a list that another PC changed.
  /// </summary>
  public class RedactionPlacesTests {
    private const string Text = "Project Falcon - call notes\r\nContact: Anna Keller, 555 0142";
    private const string Bar = "\uFDD0";

    // ---- The tooltip ----

    [Fact]
    public void The_tooltip_has_a_bar_in_place_of_each_word() {
      RedactionBarTests.InNote(Text, "falcon\nAnna", (window, editor) => {
        ShortcutViewModel note = window.Shortcut;
        Assert.Equal(new[] { "Project " + Bar + " - call notes", "Contact: " + Bar + " Keller, 555 0142" }, note.ToolTipLines.Select(l => l.Text));
        Assert.DoesNotContain("Falcon", note.ToolTipText);
        Assert.DoesNotContain(Bar, note.ToolTipText);
        // Also while the words show in the note, and at once when the list changes.
        window.ToggleShowRedacted();
        Assert.DoesNotContain("Falcon", note.ToolTipText);
        List<string> raised = new List<string>();
        note.PropertyChanged += (s, e) => raised.Add(e.PropertyName);
        note.RemoveRedaction("Anna");
        Assert.Contains(nameof(ShortcutViewModel.ToolTipLines), raised);
        Assert.Equal("Contact: Anna Keller, 555 0142", note.ToolTipLines[1].Text);
      });
    }

    [Fact]
    public void A_word_across_the_cut_of_a_long_first_line_does_not_show_its_start() {
      string text = new string('a', 36) + " Falcon Falcon";
      Assert.Equal(new string('a', 36) + " " + Bar + " " + Bar, TextHistory.FirstLine(NoteRedactions.Cover(text, new[] { "Falcon" })));
    }

    [Fact]
    public void Bars_in_a_line_of_text_are_drawn_in_its_colour_and_read_as_redacted() {
      WpfAppHost.Run(() => {
        TextBlock line = new TextBlock();
        BarText.SetText(line, "Project " + Bar + " - call " + Bar);
        Rectangle[] bars = line.Inlines.OfType<InlineUIContainer>().Select(i => i.Child).OfType<Rectangle>().ToArray();
        Assert.Equal(2, bars.Length);
        Assert.All(bars, b => Assert.Equal((54.0, 12.0), (b.Width, b.Height)));
        line.Foreground = System.Windows.Media.Brushes.Red;
        line.Measure(new Size(1000, 100));
        Assert.All(bars, b => Assert.Same(System.Windows.Media.Brushes.Red, b.Fill));
        Assert.Equal("Project redacted - call redacted", AutomationProperties.GetName(line));
        BarText.SetText(line, "plain");
        Assert.Equal("plain", line.Text);
        Assert.Equal("", AutomationProperties.GetName(line));
      });
    }

    [Fact]
    public void The_button_in_the_panel_covers_a_word_redacted_in_a_note_opened_before_a_sync() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText(Text);
        // Sync builds the buttons of a panel again; the open note keeps the old one.
        Shortcut row = DataStore.Shortcuts.Get(window.Shortcut.ID);
        ShortcutViewModel fresh = ViewModelFactory.ShortcutToViewModel(f.App, f.Group, row);
        f.Group.Children.Clear();
        f.Group.Children.Add(fresh);
        LiveHighlightTests.Shown(window, () => {
          Assert.True(window.AddRedactions("Falcon"));
          Assert.Equal(new[] { "Falcon" }, fresh.RedactedWords);
          Assert.DoesNotContain("Falcon", fresh.ToolTipText);
        });
      });
    }

    // ---- Text history ----

    [Fact]
    public void Text_history_has_bars_for_the_words_redacted_now() {
      RedactionBarTests.InNote(Text, "Falcon", (window, editor) => {
        DataStore.History.Add(new HistoryEntry { ShortcutID = window.Shortcut.ID, Field = HistoryFields.Text, Text = "Falcon plan", KeptAt = TextHistory.Stamp(DateTime.Now) });
        ContextMenu menu = window.BuildHistoryMenu();
        MenuItem now = menu.Items.OfType<MenuItem>().Single(i => (i.Tag as string) == "Now");
        MenuItem kept = menu.Items.OfType<MenuItem>().Single(i => i.Tag is HistoryEntry);
        foreach (MenuItem item in new[] { now, kept }) {
          TextBlock header = Assert.IsType<TextBlock>(item.Header);
          Assert.Single(header.Inlines.OfType<InlineUIContainer>());
          Assert.DoesNotContain("Falcon", new TextRange(header.ContentStart, header.ContentEnd).Text);
          Assert.DoesNotContain("Falcon", UIElementAutomationPeer.CreatePeerForElement(item).GetName());
          Assert.Contains("redacted", UIElementAutomationPeer.CreatePeerForElement(item).GetName());
        }
        // A pick gives the real text back, covered.
        window.PickHistory((HistoryEntry)kept.Tag);
        WpfAppHost.Pump();
        Assert.Equal("Falcon plan", editor.Text);
        Assert.Equal("▬ plan\n", RedactionBarTests.Drawn(editor));
      });
    }

    // ---- Screen readers ----

    [Fact]
    public void A_screen_reader_gets_redacted_in_place_of_a_covered_word() {
      RedactionBarTests.InNote(Text, "Falcon", (window, editor) => {
        const string covered = "Project redacted - call notes\r\nContact: Anna Keller, 555 0142";
        foreach (UIElement part in new[] { editor.InputElement, editor.Element }) {
          AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(part);
          IValueProvider value = Assert.IsAssignableFrom<IValueProvider>(peer.GetPattern(PatternInterface.Value));
          Assert.Equal(covered, value.Value);
        }
        AutomationPeer area = UIElementAutomationPeer.CreatePeerForElement(editor.InputElement);
        Assert.Contains(area.GetAutomationControlType(), new[] { AutomationControlType.Edit, AutomationControlType.Document });
        ITextProvider text = Assert.IsAssignableFrom<ITextProvider>(area.GetPattern(PatternInterface.Text));
        ITextRangeProvider all = text.DocumentRange;
        Assert.Equal(covered, all.GetText(-1));
        Assert.Equal("Project red", all.GetText(11));
        Assert.Equal(covered, all.Clone().GetText(-1));
        Assert.Null(all.FindText("falcon", false, true));
        Assert.Null(all.FindText("alco", false, true));
        Assert.Equal("Anna", all.FindText("anna", false, true).GetText(-1));
        // A letter, a word and the selection.
        ITextRangeProvider part2 = all.Clone();
        part2.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, 10);
        Assert.StartsWith("redacted - call", part2.GetText(-1));
        part2.ExpandToEnclosingUnit(TextUnit.Character);
        Assert.Equal("redacted", part2.GetText(-1));
        editor.Select(8, 6);
        Assert.Equal("redacted", text.GetSelection().Single().GetText(-1));
        Assert.Equal(0, all.CompareEndpoints(TextPatternRangeEndpoint.Start, all.Clone(), TextPatternRangeEndpoint.Start));
        // The real words while they show.
        window.ToggleShowRedacted();
        Assert.Equal(Text, text.DocumentRange.GetText(-1));
      });
    }

    // ---- A list from another PC ----

    [Fact]
    public void An_open_note_takes_the_words_bar_length_and_colours_that_another_PC_changed() {
      RedactionBarTests.InNote(Text, "Falcon", (window, editor) => {
        long id = window.Shortcut.ID;
        DataStore.Shortcuts.UpdateNoteText(id, Text + "\r\nMilk");
        DataStore.Shortcuts.UpdateNoteRedactions(id, NoteRedactions.With(NoteRedactions.With("", "Milk"), "Anna Keller"));
        DataStore.Shortcuts.UpdateNoteSameLengthBars(id, false);
        DataStore.Shortcuts.UpdateNoteHighlights(id, "[{\"term\":\"call\",\"color\":\"Yellow\"}]");
        long changed = DataStore.Shortcuts.Get(id).ChangedAt;
        bool seen = false;
        RedactionBarTests.View(editor).VisualLinesChanged += (s, e) => seen |= RedactionBarTests.Drawn(editor).Contains("Milk");
        TextEditWindow.ShowSyncedTexts();
        WpfAppHost.Pump();
        Assert.Equal("Project Falcon - call notes\nContact: ▬, 555 0142\n▬\n", RedactionBarTests.Drawn(editor));
        Assert.False(seen);
        Assert.False(editor.SameLengthBars);
        Assert.Contains("call", window.Shortcut.NoteHighlights);
        Assert.Equal(changed, DataStore.Shortcuts.Get(id).ChangedAt);
      });
    }
  }
}
