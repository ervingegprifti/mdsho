using System;
using System.Collections.Generic;
using System.Linq;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

namespace MDSHO.Editors {

  /// <summary>A place in a line: after so many of its characters and, past its end, so many spaces that are not there.</summary>
  internal readonly record struct BlockPlace(int Column, int Spaces);

  /// <summary>The part of one line (counted from 1) that is in a block.</summary>
  internal readonly record struct BlockRow(int Line, BlockPlace From, BlockPlace To) {
    public bool HasNoWidth => this.From == this.To;
  }

  /// <summary>
  /// The block (vertical) selection of a note: a part of each of some lines that follow each other. The parts are kept
  /// line by line, since in most fonts the letters of two lines don't stand below each other. AvalonEdit's own
  /// rectangular selection counts the room past a line's end in its tab width, which is another one here (see
  /// <see cref="NoteTextView"/>), and puts typed letters at one distance from the left on all lines.
  /// It fits the text it was made for: any change of the text but the block's own editing ends it.
  /// </summary>
  internal sealed class BlockSelection : Selection {
    private readonly TextArea area;
    private readonly List<SelectionSegment> segments = new List<SelectionSegment>();
    private readonly TextSegment around;
    private readonly Action<string> replace;

    /// <param name="area">Where the text is.</param>
    /// <param name="rows">The lines, from top to bottom.</param>
    /// <param name="upward">True when the block goes from its last line to its first one.</param>
    /// <param name="leftward">True when it goes from its right side to its left one.</param>
    /// <param name="replace">Puts a text in place of the block's.</param>
    public BlockSelection(TextArea area, IReadOnlyList<BlockRow> rows, bool upward, bool leftward, Action<string> replace) : base(area) {
      this.area = area;
      this.Rows = rows;
      this.Upward = upward;
      this.Leftward = leftward;
      this.replace = replace;
      foreach (BlockRow row in rows) {
        if (row.To.Column > row.From.Column) {
          int start = area.Document.GetLineByNumber(row.Line).Offset;
          this.segments.Add(new SelectionSegment(start + row.From.Column, start + row.To.Column));
        }
      }
      BlockRow last = rows[rows.Count - 1];
      this.around = new TextSegment {
        StartOffset = area.Document.GetLineByNumber(rows[0].Line).Offset + rows[0].From.Column,
        EndOffset = area.Document.GetLineByNumber(last.Line).Offset + last.To.Column
      };
    }

    public IReadOnlyList<BlockRow> Rows { get; }

    public bool Upward { get; }

    public bool Leftward { get; }

    /// <summary>
    /// How far from the left the two sides are, the one it started at and the one that moves, while the text is laid out
    /// as in <see cref="Layout"/>; null when only the rows know.
    /// </summary>
    public (double Anchor, double Moving, int Layout)? Sides { get; init; }

    public BlockRow AnchorRow => this.Upward ? this.Rows[this.Rows.Count - 1] : this.Rows[0];

    public BlockRow MovingRow => this.Upward ? this.Rows[0] : this.Rows[this.Rows.Count - 1];

    public BlockPlace Anchor => this.Leftward ? AnchorRow.To : AnchorRow.From;

    /// <summary>The corner that moves, where the caret is.</summary>
    public BlockPlace Moving => this.Leftward ? MovingRow.From : MovingRow.To;

    public bool HasNoWidth => this.Rows.All(r => r.HasNoWidth);

    /// <summary>The row of a line, or null.</summary>
    public BlockRow? RowOf(int line) {
      int index = line - this.Rows[0].Line;
      return index >= 0 && index < this.Rows.Count ? this.Rows[index] : null;
    }

    /// <summary>True while the block's own editing changes the text: it then stays until the new one is set.</summary>
    public bool IsEditing { get; set; }

    public override Selection UpdateOnDocumentChange(DocumentChangeEventArgs e) => this.IsEditing ? this : Create(this.area, 0, 0);

    /// <summary>The text in the block, a line for each row; "" when no row has any.</summary>
    public override string GetText() {
      return this.IsEmpty ? "" : string.Join("\r\n", this.Rows.Select(TextOf));
    }

    public string TextOf(BlockRow row) {
      return this.area.Document.GetText(this.area.Document.GetLineByNumber(row.Line).Offset + row.From.Column, row.To.Column - row.From.Column);
    }

    // AvalonEdit drops a selection the caret is not in. The caret's own row can have no text in it.
    public override bool Contains(int offset) {
      int line = this.area.Document.GetLineByOffset(offset).LineNumber;
      int column = offset - this.area.Document.GetLineByNumber(line).Offset;
      return RowOf(line) is BlockRow row && column >= row.From.Column && column <= row.To.Column;
    }

    // Only the rows with text.
    public override IEnumerable<SelectionSegment> Segments => this.segments;

    public override ISegment SurroundingSegment => this.around;

    public override bool IsEmpty => this.segments.Count == 0;

    public override bool IsMultiline => this.Rows.Count > 1;

    public override int Length => this.segments.Sum(s => s.Length);

    public override TextViewPosition StartPosition => new TextViewPosition(AnchorRow.Line, Anchor.Column + 1);

    public override TextViewPosition EndPosition => new TextViewPosition(MovingRow.Line, Moving.Column + 1);

    public override void ReplaceSelectionWithText(string newText) => this.replace(newText);

    // What AvalonEdit extends is a normal selection.
    public override Selection SetEndpoint(TextViewPosition endPosition) => StartSelectionOrSetEndpoint(this.StartPosition, endPosition);

    public override Selection StartSelectionOrSetEndpoint(TextViewPosition startPosition, TextViewPosition endPosition) {
      return Create(this.area, this.area.Document.GetOffset(startPosition.Location), this.area.Document.GetOffset(endPosition.Location));
    }

    // Two of them are never the same: the text in between can have changed.
    public override bool Equals(object obj) => ReferenceEquals(this, obj);

    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
  }
}
