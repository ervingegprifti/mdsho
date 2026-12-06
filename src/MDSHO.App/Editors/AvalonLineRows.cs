using System.Runtime.CompilerServices;
using ICSharpCode.AvalonEdit.Rendering;

namespace MDSHO.Editors {

  /// <summary>
  /// Where the rows of a laid out line start. AvalonEdit adds up all rows before one each time it is asked, which in a
  /// paragraph of hundreds of rows makes every question slow; here that is done once. A change of the text, the font,
  /// the width or wrapping lays the line out anew, as another <see cref="VisualLine"/>, so nothing goes stale.
  /// </summary>
  internal sealed class AvalonLineRows {
    private static readonly ConditionalWeakTable<VisualLine, AvalonLineRows> Known = new ConditionalWeakTable<VisualLine, AvalonLineRows>();

    private readonly VisualLine line;
    // For every row its first visual column and its top, counted from the top of the line.
    private readonly int[] columns;
    private readonly double[] tops;

    private AvalonLineRows(VisualLine line) {
      this.line = line;
      this.columns = new int[line.TextLines.Count];
      this.tops = new double[line.TextLines.Count];
      int column = 0;
      double top = 0;
      for (int row = 0; row < this.columns.Length; row++) {
        this.columns[row] = column;
        this.tops[row] = top;
        column += line.TextLines[row].Length;
        top += line.TextLines[row].Height;
      }
    }

    public static AvalonLineRows Of(VisualLine line) => Known.GetValue(line, l => new AvalonLineRows(l));

    public int Count => this.columns.Length;

    public int RowOfColumn(int column) => LastNotAfter(this.columns.Length, row => this.columns[row] <= column);

    /// <summary>The row at a height counted from the top of the whole text; the last one below the line.</summary>
    public int RowAt(double y) => LastNotAfter(this.tops.Length, row => this.line.VisualTop + this.tops[row] <= y + 0.0001);

    public int FirstColumn(int row) => this.columns[row];

    /// <summary>The first character of a row, counted from the start of the line.</summary>
    public int FirstOffset(int row) => row == 0 ? 0 : this.line.GetRelativeOffset(this.columns[row]);

    public double Top(int row) => this.line.VisualTop + this.tops[row];

    public double Bottom(int row) => Top(row) + this.line.TextLines[row].Height;

    // The last row for which the test holds, when it holds for all rows up to one; the first row when for none.
    private static int LastNotAfter(int count, System.Func<int, bool> holds) {
      int low = 0, high = count - 1;
      while (low < high) {
        int middle = (low + high + 1) / 2;
        if (holds(middle)) {
          low = middle;
        } else {
          high = middle - 1;
        }
      }
      return low;
    }
  }
}
