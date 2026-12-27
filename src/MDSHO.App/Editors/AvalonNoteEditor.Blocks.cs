using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using MDSHO.Core;

namespace MDSHO.Editors {

  /// <summary>
  /// The block (vertical) selection of a note, as in Notepad++: Alt+drag or Alt+Shift+arrow keys, only while the text
  /// doesn't wrap. See <see cref="BlockSelection"/>.
  /// </summary>
  public sealed partial class AvalonNoteEditor {
    private static readonly char[] LineEnds = { '\r', '\n' };

    // Goes up when the same text gets other places: the sides a block remembers then no longer fit.
    private int layoutNumber;

    private BlockSelection Block => this.area.Selection as BlockSelection;

    public int BlockRows => Block?.Rows.Count ?? 0;

    public void EndBlock() {
      if (this.blockDrag != null) {
        this.blockDrag = null;
        this.box.ReleaseMouseCapture();
      }
      if (Block != null) {
        this.typingRun = false;
        this.box.Select(MovingOffset(Block), 0);
        this.area.Caret.DesiredXPos = double.NaN;
      }
    }

    // The place in the text nearest to the corner that moves.
    private int MovingOffset(BlockSelection block) => this.box.Document.GetLineByNumber(block.MovingRow.Line).Offset + block.Moving.Column;

    // ---- Places ----

    // How far a place is from the left of the text.
    private double SideOf(int line, BlockPlace place) {
      VisualLine visual = Layout(this.box.Document.GetLineByNumber(line));
      return visual.GetTextLineVisualXPosition(visual.TextLines[0], visual.GetVisualColumn(place.Column))
        + (place.Spaces > 0 ? place.Spaces * SpaceWidth() : 0);
    }

    // The place of a line nearest to a distance from the left. A picture and a bar are one step, so never cut.
    private BlockPlace PlaceAt(int line, double side, double space) {
      DocumentLine found = this.box.Document.GetLineByNumber(line);
      VisualLine visual = Layout(found);
      TextLine row = visual.TextLines[0];
      double end = visual.GetTextLineVisualXPosition(row, visual.VisualLength);
      if (side >= end) {
        return new BlockPlace(found.Length, space > 0 ? (int)Math.Round((side - end) / space) : 0);
      }
      int column = Math.Min(visual.GetVisualColumn(row, Math.Max(0, side), false), visual.VisualLength);
      return new BlockPlace(Math.Min(visual.GetRelativeOffset(column), found.Length), 0);
    }

    // The line and the distance from the left at a point of the editor, on the text shown now.
    private (int Line, double Side) CornerAt(Point at) {
      Rect shown = TextAreaIn(this.box);
      Point p = this.box.TranslatePoint(new Point(
        Math.Max(shown.Left, Math.Min(shown.Right, at.X)),
        Math.Max(shown.Top + 1, Math.Min(shown.Bottom - 1, at.Y))), this.view);
      p.Offset(this.view.ScrollOffset.X, this.view.ScrollOffset.Y);
      DocumentLine line = this.view.GetDocumentLineByVisualTop(Math.Max(0, p.Y));
      return (line.LineNumber, Math.Max(0, p.X));
    }

    private bool InBlock(Point at) {
      (int line, double side) = CornerAt(at);
      return Block?.RowOf(line) is BlockRow row && side >= SideOf(line, row.From) && side < SideOf(line, row.To);
    }

    // The corner the selection there is now started at.
    private (int Line, double Side) SelectionAnchor() {
      BlockSelection block = Block;
      if (block != null) {
        return (block.AnchorRow.Line, Sides(block).Anchor);
      }
      int caret = MovingEnd();
      int start = this.box.SelectionStart, end = start + this.box.SelectionLength;
      int anchor = start == end ? caret : caret == start ? end : start;
      return CornerOf(anchor);
    }

    private (int Line, double Side) CornerOf(int index) {
      DocumentLine line = this.box.Document.GetLineByOffset(index);
      return (line.LineNumber, SideOf(line.LineNumber, new BlockPlace(index - line.Offset, 0)));
    }

    private (double Anchor, double Moving) Sides(BlockSelection block) {
      return block.Sides is (double anchor, double moving, int layout) && layout == this.layoutNumber
        ? (anchor, moving) : (SideOf(block.AnchorRow.Line, block.Anchor), SideOf(block.MovingRow.Line, block.Moving));
    }

    // ---- Selecting ----

    // Selects from one corner to the other one, which has the caret.
    private void SelectBlock((int Line, double Side) anchor, (int Line, double Side) moving) {
      double left = Math.Min(anchor.Side, moving.Side), right = Math.Max(anchor.Side, moving.Side);
      int first = Math.Min(anchor.Line, moving.Line), last = Math.Max(anchor.Line, moving.Line);
      // A line that was in the block already, with the same side, needs no new look: a block can be long.
      BlockSelection before = Block?.Sides is (_, _, int layout) && layout == this.layoutNumber ? Block : null;
      double beforeLeft = before == null ? double.NaN : Math.Min(before.Sides.Value.Anchor, before.Sides.Value.Moving);
      double beforeRight = before == null ? double.NaN : Math.Max(before.Sides.Value.Anchor, before.Sides.Value.Moving);
      double space = SpaceWidth();
      List<BlockRow> rows = new List<BlockRow>(last - first + 1);
      for (int line = first; line <= last; line++) {
        BlockRow? known = before?.RowOf(line);
        rows.Add(new BlockRow(line, known != null && beforeLeft == left ? known.Value.From : PlaceAt(line, left, space),
          known != null && beforeRight == right ? known.Value.To : PlaceAt(line, right, space)));
      }
      ShowBlock(rows, moving.Line < anchor.Line, moving.Side < anchor.Side, (anchor.Side, moving.Side, this.layoutNumber));
    }

    // In one line, not past its end, it is a normal selection.
    private void ShowBlock(IReadOnlyList<BlockRow> rows, bool upward, bool leftward, (double, double, int)? sides) {
      BlockSelection block = new BlockSelection(this.area, rows, upward, leftward, text => Insert(text)) { Sides = sides };
      int caret = MovingOffset(block);
      if (rows.Count == 1 && rows[0].From.Spaces == 0 && rows[0].To.Spaces == 0) {
        int start = block.SurroundingSegment.Offset, end = block.SurroundingSegment.EndOffset;
        this.area.Selection = Selection.Create(this.area, caret == start ? end : start, caret);
      } else {
        this.area.Selection = block;
      }
      this.area.Caret.Offset = caret;
      this.area.Caret.DesiredXPos = double.NaN;
    }

    private void ShowMovingCorner() {
      if (!(Block is BlockSelection block)) {
        ScrollIntoView(MovingEnd());
        return;
      }
      int line = block.MovingRow.Line;
      BlockPlace place = block.Moving;
      ScrollIntoView(MovingOffset(block), () => {
        Rect at = InDocument(MovingOffset(block), false);
        return new Rect(SideOf(line, place), at.Y, 0, at.Height);
      });
    }

    // A change of the redacted words, or an undo, can leave a side of the block inside a bar.
    private void LeaveBarsWithBlock() {
      BlockSelection block = Block;
      bool moved = false;
      List<BlockRow> rows = new List<BlockRow>(block.Rows.Count);
      foreach (BlockRow row in block.Rows) {
        int start = this.box.Document.GetLineByNumber(row.Line).Offset;
        int from = start + row.From.Column, to = start + row.To.Column;
        int newTo = this.bars.PastBar(to), newFrom = from == to ? newTo : this.bars.BeforeBar(from);
        moved |= newFrom != from || newTo != to;
        rows.Add(new BlockRow(row.Line, new BlockPlace(newFrom - start, row.From.Spaces), new BlockPlace(newTo - start, row.To.Spaces)));
      }
      if (moved) {
        ShowBlock(rows, block.Upward, block.Leftward, null);
      }
    }

    // ---- Mouse ----

    // Where the drag that selects a block started; null while there is none.
    private (int Line, double Side)? blockDrag;
    private (int Line, double Side) dragged;

    private static bool AltHeld() => (Keyboard.Modifiers & ~ModifierKeys.Shift) == ModifierKeys.Alt;

    private void UseBlockMouse() {
      this.box.PreviewMouseLeftButtonDown += (s, e) => {
        if (OnScrollBar(e.OriginalSource as DependencyObject)) {
          return;
        }
        if (this.box.WordWrap || !AltHeld() || !Ready()) {
          EndBlock();
          return;
        }
        e.Handled = true;
        this.typingRun = false;
        this.altUsed = true;
        this.area.Focus();
        (int line, double side) at = CornerAt(e.GetPosition(this.box));
        // The side is that of a letter, so the block starts between two of them.
        at.side = SideOf(at.line, PlaceAt(at.line, at.side, SpaceWidth()));
        this.blockDrag = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? SelectionAnchor() : at;
        this.dragged = at;
        SelectBlock(this.blockDrag.Value, at);
        this.box.CaptureMouse();
      };
      this.box.PreviewMouseMove += (s, e) => {
        if (this.blockDrag != null) {
          DragBlock(e.GetPosition(this.box), true);
          e.Handled = true;
        }
      };
      this.box.PreviewMouseLeftButtonUp += (s, e) => {
        if (this.blockDrag == null) {
          return;
        }
        DragBlock(e.GetPosition(this.box), false);
        this.blockDrag = null;
        this.box.ReleaseMouseCapture();
        // Just a click: a normal caret.
        if (Block is BlockSelection block && block.Rows.Count == 1 && block.HasNoWidth) {
          EndBlock();
        }
        e.Handled = true;
      };
      this.box.LostMouseCapture += (s, e) => {
        if (e.OriginalSource == this.box) {
          this.blockDrag = null;
        }
      };
    }

    private void DragBlock(Point at, bool scroll) {
      if (scroll) {
        // Out of the text area: scroll toward the mouse, as a normal drag does.
        ScrollToward(at);
      }
      if (!Ready()) {
        return;
      }
      (int line, double side) = CornerAt(at);
      (int, double) to = (line, SideOf(line, PlaceAt(line, side, SpaceWidth())));
      // WPF tells of a move, too, when what is under the still mouse is laid out anew, as a selected picture is:
      // selecting again would go on without end.
      if (to != this.dragged) {
        this.dragged = to;
        SelectBlock(this.blockDrag.Value, to);
      }
    }

    // ---- Keys ----

    // True once Alt was used for a block: letting go of it then opens no menu.
    private bool altUsed;

    private void UseBlockKeys() {
      this.area.PreviewKeyDown += (s, e) => {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.LeftAlt || key == Key.RightAlt) {
          // Held down, the key repeats.
          this.altUsed &= e.IsRepeat;
          return;
        }
        if (!MovesCaret(key)) {
          return;
        }
        if (!this.box.WordWrap && Keyboard.Modifiers == (ModifierKeys.Alt | ModifierKeys.Shift) && Ready()) {
          this.typingRun = false;
          this.altUsed = true;
          MoveCorner(key);
          e.Handled = true;
        } else if (Block != null) {
          EndBlock();
          // As with a normal selection, these only end it.
          e.Handled = Keyboard.Modifiers == ModifierKeys.None && (key == Key.Left || key == Key.Right);
        }
      };
      this.box.PreviewKeyUp += (s, e) => {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (this.altUsed && (key == Key.LeftAlt || key == Key.RightAlt)) {
          this.altUsed = false;
          e.Handled = true;
        }
      };
    }

    private static bool MovesCaret(Key key) {
      return key == Key.Left || key == Key.Right || key == Key.Up || key == Key.Down || key == Key.Home || key == Key.End
        || key == Key.PageUp || key == Key.PageDown;
    }

    private void MoveCorner(Key key) {
      (int Line, double Side) anchor = SelectionAnchor();
      BlockSelection block = Block;
      (int line, double side) = block != null ? (block.MovingRow.Line, Sides(block).Moving) : CornerOf(MovingEnd());
      int start = this.box.Document.GetLineByNumber(line).Offset;
      BlockPlace place = block?.Moving ?? new BlockPlace(MovingEnd() - start, 0);
      int length = this.box.Document.GetLineByNumber(line).Length;
      int page = Math.Max(1, (int)(this.view.ActualHeight / this.view.DefaultLineHeight) - 1);
      switch (key) {
        case Key.Left:
          place = place.Spaces > 0 ? place with { Spaces = place.Spaces - 1 } : new BlockPlace(StepBack(start, start + place.Column) - start, 0);
          break;
        case Key.Right:
          place = place.Column >= length ? place with { Spaces = place.Spaces + 1 }
            : new BlockPlace(StepOn(start + length, start + place.Column) - start, 0);
          break;
        case Key.Home:
          place = new BlockPlace(0, 0);
          break;
        case Key.End:
          place = new BlockPlace(length, 0);
          break;
        default:
          // The side stays, whatever the lines on the way are like.
          line += key == Key.Up ? -1 : key == Key.Down ? 1 : key == Key.PageUp ? -page : page;
          line = Math.Max(1, Math.Min(this.box.Document.LineCount, line));
          SelectBlock(anchor, (line, side));
          ShowMovingCorner();
          return;
      }
      SelectBlock(anchor, (line, SideOf(line, place)));
      ShowMovingCorner();
    }

    // The place one character on (a picture or a bar is one), not past the line's end.
    private int StepOn(int lineEnd, int index) => index >= lineEnd ? lineEnd : Math.Min(lineEnd, this.bars.PastBar(Whole(this.Text, index + 1)));

    // The same way back, not before the line's start.
    private int StepBack(int lineStart, int index) {
      if (index <= lineStart) {
        return lineStart;
      }
      string all = this.Text;
      int image = index - NoteImageText.TokenLength;
      if (image >= lineStart && NoteImageText.IsTokenAt(all, image)) {
        return image;
      }
      int back = index - 1;
      if (back > lineStart && char.IsLowSurrogate(all[back]) && char.IsHighSurrogate(all[back - 1])) {
        back--;
      }
      return this.bars.BeforeBar(back);
    }

    // Our own action for a command, while there is a block.
    private void InBlock(RoutedCommand command, Action action) {
      CommandManager.AddPreviewExecutedHandler(this.area, (s, e) => {
        if (e.Command == command && Block != null) {
          action();
          e.Handled = true;
        }
      });
    }

    // ---- Changing the text ----

    /// <summary>One change of a line: the characters taken out at a place of the whole text, and what goes in there.</summary>
    private readonly record struct Edit(int Offset, int Length, string Text);

    // Makes the edits, which are in order, as one change and gives where the new text of each ends then.
    private int[] Apply(IReadOnlyList<Edit> edits) {
      TextDocument document = this.box.Document;
      for (int i = edits.Count - 1; i >= 0; i--) {
        if (edits[i].Length > 0 || edits[i].Text.Length > 0) {
          document.Replace(edits[i].Offset, edits[i].Length, edits[i].Text);
        }
      }
      int[] ends = new int[edits.Count];
      int moved = 0;
      for (int i = 0; i < edits.Count; i++) {
        ends[i] = edits[i].Offset + moved + edits[i].Text.Length;
        moved += edits[i].Text.Length - edits[i].Length;
      }
      return ends;
    }

    // Makes the edits as one undo step (of the letters typed before with joins), and then selects what select says.
    private void EditBlock(IReadOnlyList<Edit> edits, Action<int[]> select, bool joins = false) {
      BlockSelection block = Block;
      UndoStack undo = this.box.Document.UndoStack;
      if (joins) {
        undo.StartContinuedUndoGroup();
      } else {
        undo.StartUndoGroup();
      }
      try {
        using (this.box.Document.RunUpdate()) {
          if (block != null) {
            block.IsEditing = true;
          }
          try {
            select(Apply(edits));
          } finally {
            if (block != null) {
              block.IsEditing = false;
            }
          }
        }
      } finally {
        undo.EndUndoGroup();
      }
      ShowMovingCorner();
    }

    // The spaces that bring a line to a place past its end, only for text that goes there.
    private static string Filled(BlockPlace place, string text) => text.Length == 0 ? "" : new string(' ', place.Spaces) + text;

    private Edit InPlaceOf(BlockRow row, string text) {
      return new Edit(this.box.Document.GetLineByNumber(row.Line).Offset + row.From.Column, row.To.Column - row.From.Column, Filled(row.From, text));
    }

    // Puts the same text on every line in place of the block's ("" takes it out) and leaves a block of no width after it.
    private void TypeInBlock(string text, bool letters) {
      BlockSelection block = Block;
      if (text.IndexOfAny(LineEnds) >= 0) {
        EnterLine();
        return;
      }
      if (text.Length == 0 && block.IsEmpty) {
        // Nothing to take out: just the width goes.
        this.typingRun = false;
        ShowBlock(block.Rows.Select(r => r with { To = r.From }).ToList(), block.Upward, false, null);
        return;
      }
      bool joins = letters && this.typingRun && block.HasNoWidth;
      this.typingRun = false;
      this.typing = letters;
      EditBlock(block.Rows.Select(r => InPlaceOf(r, text)).ToList(), ends => ShowBlock(block.Rows.Select((r, i) => {
        BlockPlace after = text.Length == 0 ? r.From : new BlockPlace(ends[i] - this.box.Document.GetLineByNumber(r.Line).Offset, 0);
        return new BlockRow(r.Line, after, after);
      }).ToList(), block.Upward, false, null), joins);
      this.typing = false;
      this.typingRun = letters;
    }

    // Takes the block's text out; from a block of no width a character or word of each line, never a line end.
    private void DeleteInBlock(bool back, bool word) {
      BlockSelection block = Block;
      this.typingRun = false;
      if (!block.HasNoWidth) {
        TypeInBlock("", letters: false);
        return;
      }
      string all = this.Text;
      List<BlockRow> rows = new List<BlockRow>(block.Rows.Count);
      foreach (BlockRow row in block.Rows) {
        DocumentLine line = this.box.Document.GetLineByNumber(row.Line);
        BlockPlace left = row.From, right = row.To;
        int at = line.Offset + left.Column;
        if (left.Spaces > 0) {
          // Past the line's end there is nothing to take, only the way back to it.
          left = right = back ? left with { Spaces = word ? 0 : left.Spaces - 1 } : left;
        } else if (back) {
          int stop = word ? Math.Max(line.Offset, OverBar(TextBoxWords.Previous(all, at), at)) : StepBack(line.Offset, at);
          left = new BlockPlace(stop - line.Offset, 0);
        } else {
          int stop = word ? Math.Min(line.EndOffset, OverBar(TextBoxWords.Next(all, at), at)) : StepOn(line.EndOffset, at);
          right = new BlockPlace(stop - line.Offset, 0);
        }
        rows.Add(new BlockRow(row.Line, left, right));
      }
      List<BlockRow> after = rows.Select(r => r with { To = r.From }).ToList();
      if (rows.All(r => r.From.Column == r.To.Column)) {
        ShowBlock(after, block.Upward, false, null);
        ShowMovingCorner();
        return;
      }
      EditBlock(rows.Select(r => InPlaceOf(r, "")).ToList(), ends => ShowBlock(after, block.Upward, false, null));
    }

    // Takes the block's text out and puts a text of any number of lines at its top left; gives where that ends.
    private int ReplaceBlockAtTop(string text) {
      int end = 0;
      this.typingRun = false;
      EditBlock(Block.Rows.Select((r, i) => InPlaceOf(r, i == 0 ? text : "")).ToList(), ends => {
        end = ends[0];
        this.box.Select(end, 0);
      });
      return end;
    }

    // Puts the rows of a copied block on lines that follow each other, at one distance from the left, in place of what
    // is selected. Lines that are too short get spaces, and the text gets new lines when it has too few.
    private void PasteBlock(IReadOnlyList<string> rows) {
      if (rows.Count == 1 || !Ready()) {
        Insert(rows.Count == 1 ? rows[0] : string.Join("\r\n", rows));
        return;
      }
      TextDocument document = this.box.Document;
      BlockSelection block = Block;
      List<Edit> edits = new List<Edit>();
      int start = this.box.SelectionStart, length = this.box.SelectionLength;
      int first = block != null ? block.Rows[0].Line : document.GetLineByOffset(start).LineNumber;
      // The lines of a normal selection become one.
      int skipped = block != null ? 0 : document.GetLineByOffset(start + length).LineNumber - first;
      double side = block != null ? SideOf(first, block.Rows[0].From) : CornerOf(start).Side;
      double space = SpaceWidth();
      for (int i = 0; i < Math.Max(rows.Count, block?.Rows.Count ?? 0); i++) {
        string text = i < rows.Count ? rows[i] : "";
        int line = first + i + (i > 0 ? skipped : 0);
        if (block?.RowOf(line) is BlockRow row) {
          // Each line has its own place, so a block cut and pasted at once is back as it was.
          edits.Add(InPlaceOf(row, text));
        } else if (i == 0) {
          edits.Add(new Edit(start, length, text));
        } else if (line <= document.LineCount) {
          BlockPlace place = PlaceAt(line, side, space);
          edits.Add(new Edit(document.GetLineByNumber(line).Offset + place.Column, 0, Filled(place, text)));
        } else {
          edits.Add(new Edit(document.TextLength, 0, "\r\n" + Filled(new BlockPlace(0, (int)Math.Round(side / space)), text)));
        }
      }
      this.typingRun = false;
      EditBlock(edits, ends => this.box.Select(ends[rows.Count - 1], 0));
    }

    public bool DuplicateBlock() {
      BlockSelection block = Block;
      if (block == null || block.IsEmpty) {
        return false;
      }
      this.typingRun = false;
      string[] texts = block.Rows.Select(block.TextOf).ToArray();
      EditBlock(block.Rows.Select((r, i) => InPlaceOf(new BlockRow(r.Line, r.To, r.To), texts[i])).ToList(), ends => ShowBlock(block.Rows.Select((r, i) => {
        if (texts[i].Length == 0) {
          return new BlockRow(r.Line, r.To, r.To);
        }
        int end = ends[i] - this.box.Document.GetLineByNumber(r.Line).Offset;
        return new BlockRow(r.Line, new BlockPlace(end - texts[i].Length, 0), new BlockPlace(end, 0));
      }).ToList(), block.Upward, false, null));
      return true;
    }
  }
}
