using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Automation.Text;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using MDSHO.Core;

namespace MDSHO.Editors {

  /// <summary>What screen readers get of a note: AvalonEdit's own answers, with "redacted" for each covered word.</summary>
  internal static class NoteReaders {
    /// <summary>The peer of the editor.</summary>
    public sealed class EditorPeer : TextEditorAutomationPeer {
      private readonly NoteTextEditor box;

      public EditorPeer(NoteTextEditor box) : base(box) => this.box = box;

      public override object GetPattern(PatternInterface pattern) {
        if (pattern == PatternInterface.Text) {
          return CreatePeerForElement(this.box.TextArea).GetPattern(pattern);
        }
        object found = base.GetPattern(pattern);
        return pattern == PatternInterface.Value && found is IValueProvider value ? new CoveredValue(value, this.box) : found;
      }
    }

    /// <summary>The peer of the part with the keyboard. AvalonEdit's own can't be derived from, so it answers behind this one.</summary>
    public sealed class AreaPeer : FrameworkElementAutomationPeer {
      private readonly NoteTextEditor box;
      private readonly AutomationPeer inner;

      public AreaPeer(NoteTextEditor box, AutomationPeer inner) : base(box.TextArea) {
        this.box = box;
        this.inner = inner;
        // The inner one tells readers of a new selection itself, and would hand them the real words.
        if (inner.GetType().GetMethod("OnSelectionChanged", BindingFlags.Instance | BindingFlags.NonPublic) is MethodInfo told) {
          box.TextArea.SelectionChanged -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), inner, told);
        }
        box.TextArea.SelectionChanged += (s, e) => RaiseAutomationEvent(AutomationEvents.TextPatternOnTextSelectionChanged);
      }

      protected override AutomationControlType GetAutomationControlTypeCore() => this.inner.GetAutomationControlType();

      protected override string GetClassNameCore() => this.inner.GetClassName();

      public override object GetPattern(PatternInterface pattern) {
        object found = this.inner.GetPattern(pattern);
        return pattern == PatternInterface.Value && found is IValueProvider value ? new CoveredValue(value, this.box)
          : pattern == PatternInterface.Text && found is ITextProvider text ? new CoveredText(text, this.box, ProviderFromPeer(this))
          : found;
      }
    }

    // The text from one place to another; a covered word is "redacted", also when only a part of it is in there.
    private static string Covered(NoteTextEditor box, int from, int to) {
      TextDocument document = box.Document;
      string text = document.GetText(from, to - from);
      if (from == to || box.Covered == null) {
        return text;
      }
      System.Text.StringBuilder read = new System.Text.StringBuilder();
      int at = from;
      foreach ((int start, int length) in box.Covered(from, to).Where(b => b.Start < to && b.Start + b.Length > from)) {
        read.Append(text, at - from, Math.Max(0, start - at)).Append(NoteRedactions.Redacted);
        at = Math.Min(to, start + length);
      }
      return read.Append(text, at - from, to - at).ToString();
    }

    private sealed class CoveredValue : IValueProvider {
      private readonly IValueProvider inner;
      private readonly NoteTextEditor box;

      public CoveredValue(IValueProvider inner, NoteTextEditor box) {
        this.inner = inner;
        this.box = box;
      }

      public bool IsReadOnly => this.inner.IsReadOnly;

      public string Value => Covered(this.box, 0, this.box.Document.TextLength);

      public void SetValue(string value) => this.inner.SetValue(value);
    }

    private sealed class CoveredText : ITextProvider {
      private readonly ITextProvider inner;
      private readonly NoteTextEditor box;
      private readonly IRawElementProviderSimple element;

      public CoveredText(ITextProvider inner, NoteTextEditor box, IRawElementProviderSimple element) {
        this.inner = inner;
        this.box = box;
        this.element = element;
      }

      private ITextRangeProvider Wrap(ITextRangeProvider range) => range == null ? null : new CoveredRange(range, this.box, this.element);

      public ITextRangeProvider DocumentRange => Wrap(this.inner.DocumentRange);

      public SupportedTextSelection SupportedTextSelection => this.inner.SupportedTextSelection;

      public ITextRangeProvider[] GetSelection() => this.inner.GetSelection()?.Select(Wrap).ToArray();

      public ITextRangeProvider[] GetVisibleRanges() => this.inner.GetVisibleRanges()?.Select(Wrap).ToArray();

      public ITextRangeProvider RangeFromChild(IRawElementProviderSimple child) => Wrap(this.inner.RangeFromChild(child));

      public ITextRangeProvider RangeFromPoint(Point point) => Wrap(this.inner.RangeFromPoint(point));
    }

    private sealed class CoveredRange : ITextRangeProvider {
      private readonly ITextRangeProvider inner;
      private readonly NoteTextEditor box;
      private readonly IRawElementProviderSimple element;

      public CoveredRange(ITextRangeProvider inner, NoteTextEditor box, IRawElementProviderSimple element) {
        this.inner = inner;
        this.box = box;
        this.element = element;
      }

      // Where AvalonEdit's range is; it has no public way to ask.
      private ISegment Place => this.inner.GetType().GetField("segment", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(this.inner) as ISegment;

      private static ITextRangeProvider Inner(ITextRangeProvider range) => (range as CoveredRange)?.inner ?? range;

      private ITextRangeProvider Wrap(ITextRangeProvider range) => range == null ? null : new CoveredRange(range, this.box, this.element);

      public string GetText(int maxLength) {
        if (!(Place is ISegment place)) {
          // Rather nothing than a covered word.
          return "";
        }
        string text = Covered(this.box, place.Offset, place.EndOffset);
        return maxLength >= 0 && text.Length > maxLength ? text.Substring(0, maxLength) : text;
      }

      // A covered word can't be searched for either.
      public ITextRangeProvider FindText(string text, bool backward, bool ignoreCase) {
        CoveredRange found = Wrap(this.inner.FindText(text, backward, ignoreCase)) as CoveredRange;
        return found?.Place is ISegment at && !this.box.Covered(at.Offset, at.EndOffset).Any(b => b.Start < at.EndOffset && b.Start + b.Length > at.Offset)
          ? found : null;
      }

      public ITextRangeProvider Clone() => Wrap(this.inner.Clone());

      public bool Compare(ITextRangeProvider range) => this.inner.Compare(Inner(range));

      public int CompareEndpoints(TextPatternRangeEndpoint endpoint, ITextRangeProvider target, TextPatternRangeEndpoint targetEndpoint) =>
        this.inner.CompareEndpoints(endpoint, Inner(target), targetEndpoint);

      public void ExpandToEnclosingUnit(TextUnit unit) => this.inner.ExpandToEnclosingUnit(unit);

      public ITextRangeProvider FindAttribute(int attribute, object value, bool backward) => Wrap(this.inner.FindAttribute(attribute, value, backward));

      public object GetAttributeValue(int attribute) => this.inner.GetAttributeValue(attribute);

      public double[] GetBoundingRectangles() => this.inner.GetBoundingRectangles();

      public IRawElementProviderSimple[] GetChildren() => this.inner.GetChildren();

      public IRawElementProviderSimple GetEnclosingElement() => this.element;

      public int Move(TextUnit unit, int count) => this.inner.Move(unit, count);

      public void MoveEndpointByRange(TextPatternRangeEndpoint endpoint, ITextRangeProvider target, TextPatternRangeEndpoint targetEndpoint) =>
        this.inner.MoveEndpointByRange(endpoint, Inner(target), targetEndpoint);

      public int MoveEndpointByUnit(TextPatternRangeEndpoint endpoint, TextUnit unit, int count) => this.inner.MoveEndpointByUnit(endpoint, unit, count);

      public void Select() => this.inner.Select();

      public void AddToSelection() => this.inner.AddToSelection();

      public void RemoveFromSelection() => this.inner.RemoveFromSelection();

      public void ScrollIntoView(bool alignToTop) => this.inner.ScrollIntoView(alignToTop);
    }
  }
}
