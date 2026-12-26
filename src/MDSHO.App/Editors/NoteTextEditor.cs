using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace MDSHO.Editors {

  /// <summary>
  /// AvalonEdit's editor with a text view of our own, which has a text box's tab stops. AvalonEdit sets them in whole
  /// spaces; a text box has one every 4 em, so that width goes in as the space width the tab stops are made from.
  /// </summary>
  internal sealed class NoteTextEditor : TextEditor {
    public NoteTextEditor() : this(new NoteTextView()) { }

    private NoteTextEditor(NoteTextView view) : base(new NoteTextArea(view)) {
      this.View = view;
    }

    public NoteTextView View { get; }

    /// <summary>The covered parts of the text in the lines from one place to another (see <see cref="INoteEditor.Covered"/>).</summary>
    public Func<int, int, System.Collections.Generic.IReadOnlyList<(int Start, int Length)>> Covered { get; set; }

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new NoteReaders.EditorPeer(this);

    private sealed class NoteTextArea : TextArea {
      public NoteTextArea(TextView view) : base(view) { }

      protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() {
        System.Windows.Automation.Peers.AutomationPeer own = base.OnCreateAutomationPeer();
        return GetService(typeof(TextEditor)) is NoteTextEditor box ? new NoteReaders.AreaPeer(box, own) : own;
      }
    }
  }

  internal sealed class NoteTextView : TextView {
    private static readonly FieldInfo SpaceWidthField = typeof(TextView).GetField("wideSpaceWidth", BindingFlags.Instance | BindingFlags.NonPublic);
    // AvalonEdit has no setting for the width it scrolls over.
    private static readonly MethodInfo SetScrollDataMethod = typeof(TextView).GetMethod("SetScrollData", BindingFlags.Instance | BindingFlags.NonPublic);
    private double roomAfterText;
    // The bar's room kept free at the last arrange (0 while the bar shows).
    private double gutter;

    /// <summary>The room kept free right of the text for the hidden vertical scroll bar; nothing is drawn there.</summary>
    public double GutterWidth => this.gutter;

    /// <summary>Extra width to scroll over past the longest line, while the text doesn't wrap.</summary>
    public double RoomAfterText {
      set {
        if (this.roomAfterText != value) {
          this.roomAfterText = value;
          InvalidateMeasure();
        }
      }
    }

    /// <summary>To be called before lines are laid out; AvalonEdit measures its own width anew after a font change.</summary>
    public void UseTextBoxTabs() {
      // Reading a metric first makes AvalonEdit measure its own, which would else replace ours later.
      _ = this.DefaultLineHeight;
      SpaceWidthField?.SetValue(this, 4 * (double)GetValue(System.Windows.Documents.TextElement.FontSizeProperty));
    }

    protected override Size MeasureOverride(Size availableSize) {
      UseTextBoxTabs();
      IScrollInfo scroll = this;
      Size size = base.MeasureOverride(new Size(Math.Max(0, availableSize.Width - Gutter()), availableSize.Height));
      if (this.roomAfterText <= 0 || !scroll.CanHorizontallyScroll) {
        return size;
      }
      Size viewport = new Size(scroll.ViewportWidth, scroll.ViewportHeight);
      Size extent = new Size(scroll.ExtentWidth + this.roomAfterText, scroll.ExtentHeight);
      SetScrollDataMethod?.Invoke(this, new object[] { viewport, extent, this.ScrollOffset });
      return new Size(Math.Min(availableSize.Width, size.Width + this.roomAfterText), size.Height);
    }

    protected override Size ArrangeOverride(Size finalSize) {
      // The text, and the width it scrolls over, stop left of the bar's room, as when the bar shows.
      this.gutter = Math.Min(Gutter(), finalSize.Width);
      base.ArrangeOverride(new Size(finalSize.Width - this.gutter, finalSize.Height));
      return finalSize;
    }

    // Nothing is drawn in the bar's room: text, shades, marks and the caret stop where they stop with the bar shown.
    protected override System.Windows.Media.Geometry GetLayoutClip(Size layoutSlotSize) {
      if (this.gutter <= 0) {
        return base.GetLayoutClip(layoutSlotSize);
      }
      return new System.Windows.Media.RectangleGeometry(new Rect(0, 0, Math.Max(0, this.RenderSize.Width - this.gutter), this.RenderSize.Height));
    }

    // Like CSS scrollbar-gutter: stable, the vertical bar's room stays free while the bar is hidden, so the text keeps
    // one width when the bar comes or goes: lines don't wrap again, and none goes under the bar.
    private double Gutter() {
      ScrollViewer owner = ((IScrollInfo)this).ScrollOwner;
      if (owner == null || owner.VerticalScrollBarVisibility != ScrollBarVisibility.Auto
        || owner.ComputedVerticalScrollBarVisibility == Visibility.Visible
        || !(owner.Template?.FindName("PART_VerticalScrollBar", owner) is ScrollBar bar)) {
        return 0;
      }
      double width = double.IsNaN(bar.Width) ? SystemParameters.VerticalScrollBarWidth : bar.Width;
      return width + bar.Margin.Left + bar.Margin.Right;
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) {
      base.OnPropertyChanged(e);
      if (e.Property == System.Windows.Documents.TextElement.FontSizeProperty && this.Document != null) {
        UseTextBoxTabs();
      }
    }
  }
}
