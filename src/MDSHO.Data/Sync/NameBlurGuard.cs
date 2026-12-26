using System.Collections.Generic;
using System.Linq;
using MDSHO.Core;

namespace MDSHO.Data {

  /// <summary>
  /// Keeps names blurred on this PC when a sync round moves items or brings panels: the blur itself is never synced, so a
  /// button another PC moved out of a blurred panel would otherwise show here. Made before the round writes, asked after,
  /// in the same transaction. Its writes touch only local columns, so they are no change to send.
  /// </summary>
  internal sealed class NameBlurGuard : RepositoryBase {
    private sealed class Row {
      public long ID { get; set; }
      public long? ParentShortcutID { get; set; }
      public long? ParentPanelID { get; set; }
      public long NameBlur { get; set; }
    }

    private readonly Dictionary<long, Row> buttonsBefore = Buttons();
    private readonly Dictionary<long, bool> blurredBefore;
    private readonly bool allPanelsBlurred;

    public NameBlurGuard() {
      Dictionary<long, bool> panels = Panels();
      this.allPanelsBlurred = panels.Count > 0 && panels.Values.All(blurred => blurred);
      this.blurredBefore = Blurred(this.buttonsBefore, panels);
    }

    /// <summary>New panels start blurred when all were; a moved item keeps its name blurred, or follows its new place.</summary>
    public void KeepBlurred(ICollection<long> addedPanels) {
      if (this.allPanelsBlurred) {
        foreach (long id in addedPanels) {
          DataStore.Panels.UpdateNameBlur(id, NameBlurs.Blurred);
        }
      }
      Dictionary<long, bool> panels = Panels();
      Dictionary<long, Row> buttons = Buttons();
      foreach (Row row in TopDown(buttons)) {
        if (!this.buttonsBefore.TryGetValue(row.ID, out Row before)
            || (before.ParentShortcutID == row.ParentShortcutID && before.ParentPanelID == row.ParentPanelID)) {
          continue;
        }
        long own = NameBlurs.AfterMove(row.NameBlur, this.blurredBefore[row.ID], IsParentBlurred(row, buttons, panels));
        if (own != row.NameBlur) {
          row.NameBlur = own;
          DataStore.Shortcuts.UpdateNameBlur(row.ID, own);
        }
      }
    }

    private static Dictionary<long, Row> Buttons() =>
      Many<Row>("SELECT ID, ParentShortcutID, ParentMDSHOWindowID AS ParentPanelID, NameBlur FROM Shortcuts").ToDictionary(r => r.ID);

    private static Dictionary<long, bool> Panels() =>
      Many<Row>("SELECT ID, NameBlur FROM MDSHOWindows").ToDictionary(r => r.ID, r => NameBlurs.IsBlurred(r.NameBlur, false));

    private static Dictionary<long, bool> Blurred(Dictionary<long, Row> buttons, Dictionary<long, bool> panels) =>
      buttons.Values.ToDictionary(r => r.ID, r => NameBlurs.IsBlurred(r.NameBlur, IsParentBlurred(r, buttons, panels)));

    // The nearest value that is set above the button, else its panel's.
    private static bool IsParentBlurred(Row row, Dictionary<long, Row> buttons, Dictionary<long, bool> panels) {
      for (int depth = 0; depth <= buttons.Count; depth++) {
        if (row.ParentShortcutID == null || !buttons.TryGetValue(row.ParentShortcutID.Value, out Row parent)) {
          return row.ParentPanelID != null && panels.TryGetValue(row.ParentPanelID.Value, out bool blurred) && blurred;
        }
        if (parent.NameBlur == NameBlurs.Blurred || parent.NameBlur == NameBlurs.Shown) {
          return parent.NameBlur == NameBlurs.Blurred;
        }
        row = parent;
      }
      return false;
    }

    // Groups before what is in them, so a group that keeps its blur covers its buttons.
    private static IEnumerable<Row> TopDown(Dictionary<long, Row> buttons) {
      ILookup<long, Row> children = buttons.Values.Where(r => r.ParentShortcutID != null).ToLookup(r => r.ParentShortcutID.Value);
      Queue<Row> todo = new Queue<Row>(buttons.Values.Where(r => r.ParentShortcutID == null));
      while (todo.Count > 0) {
        Row row = todo.Dequeue();
        yield return row;
        foreach (Row child in children[row.ID]) {
          todo.Enqueue(child);
        }
      }
    }
  }
}
