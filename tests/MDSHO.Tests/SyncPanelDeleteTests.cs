using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Button = System.Windows.Controls.Button;
using System.Windows.Input;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Panel = MDSHO.Core.Panel;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.2.5: a real-PC bug on 2.2.4. On PC 1 all buttons of panel A are moved to panel B and the empty panel A is deleted;
  /// after its sync PC 2 must have A gone (nothing brought back) and the buttons only in B.
  /// </summary>
  public class SyncPanelDeleteTests : IDisposable {
    private readonly SyncPcs pcs = new SyncPcs();
    private readonly SyncPc a;
    private readonly SyncPc b;

    public SyncPanelDeleteTests() {
      a = pcs.Add("Home PC");
      b = pcs.Add("Work PC");
    }

    public void Dispose() { pcs.Dispose(); }

    private static Shortcut Note(SyncPc pc, long? group, long? panel, string name) {
      pc.Use();
      Shortcut s = DataStore.Shortcuts.CreateNote(group, panel);
      DataStore.Shortcuts.UpdateName(s.ID, name);
      return DataStore.Shortcuts.Get(s.ID);
    }

    private void UseCloud() {
      FakeCloudStore cloud = new FakeCloudStore();
      a.Store = cloud;
      b.Store = cloud;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Moving_all_buttons_out_then_deleting_the_panel_deletes_it_on_the_other_PC(bool cloud) {
      if (cloud) {
        UseCloud();
      }
      a.Use();
      Panel panelA = DataStore.Panels.Create("", 0, 0);
      DataStore.Panels.UpdateTitle(panelA.ID, "Panel A");
      long panelB = a.FirstPanelId;
      Shortcut one = Note(a, null, panelA.ID, "One");
      Shortcut two = Note(a, null, panelA.ID, "Two");
      a.Use();
      Shortcut group = DataStore.Shortcuts.CreateGroup(null, panelA.ID);
      Shortcut inner = Note(a, group.ID, null, "Inner");
      a.Sync();
      b.Sync();
      a.Sync();
      Assert.NotNull(b.Panel(panelA.SyncId));
      Assert.Equal(4, b.Buttons().Count(s => s.ParentWindowID == b.Panel(panelA.SyncId).ID || s.ParentShortcutID != null));

      // PC 1: move all buttons of A to B (as a drag does), then delete the empty A.
      a.Use();
      foreach (long id in new[] { one.ID, two.ID, group.ID }) {
        DataStore.Shortcuts.UpdateParentShortcutIDAndParentWindowID(id, null, panelB);
      }
      DataStore.Shortcuts.UpdatePositions(DataStore.Shortcuts.GetRoots(panelB).Select(s => s.ID));
      Assert.Empty(DataStore.Shortcuts.GetRoots(panelA.ID));
      DataStore.Panels.Delete(panelA.ID);
      a.Sync();

      SyncResult result = b.Sync();
      Assert.Null(b.Panel(panelA.SyncId));
      long bOnB = b.Panel(a.FirstPanelSyncId).ID;
      foreach (Shortcut s in new[] { one, two, group }) {
        Assert.Equal(bOnB, b.Button(s.SyncId).ParentWindowID);
      }
      Assert.Equal(b.Button(group.SyncId).ID, b.Button(inner.SyncId).ParentShortcutID);
      Assert.Single(result.RemovedPanels);
      Assert.Contains(bOnB, result.ChangedPanels);

      // Nothing comes back on the next rounds.
      a.Sync();
      b.Sync();
      Assert.Null(a.Panel(panelA.SyncId));
      Assert.Null(b.Panel(panelA.SyncId));
      Assert.Equal(a.Snapshot(), b.Snapshot());
    }
  }

  /// <summary>
  /// 2.2.5: the same bug on screen. The open panels must match the database after an applied round: the deleted panel's
  /// window closes, the panel the buttons moved to shows them, and a click on a button of a stale view does not throw.
  /// </summary>
  public class SyncPanelDeleteViewTests {

    private static PanelView Open(PanelViewModel panel) {
      PanelView view = new PanelView(panel) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
      view.Show();
      view.Left = -10000;
      view.Top = -10000;
      return view;
    }

    [Fact]
    public void After_the_round_the_deleted_panel_closes_and_the_other_shows_the_moved_buttons() {
      Action<ShortcutViewModel> originalNotesDeleted = ShortcutViewModel.NotesDeleted;
      WpfAppHost.Run(() => {
        List<PanelView> views = new List<PanelView>();
        using (SyncPcs pcs = new SyncPcs()) {
          try {
            SyncPc a = pcs.Add("Home PC");
            SyncPc b = pcs.Add("Work PC");
            a.Use();
            Panel panelA = DataStore.Panels.Create("", 0, 0);
            DataStore.Panels.UpdateTitle(panelA.ID, "Panel A");
            Shortcut one = DataStore.Shortcuts.CreateNote(null, panelA.ID);
            Shortcut two = DataStore.Shortcuts.CreateNote(null, panelA.ID);
            a.Sync();
            b.Sync();
            a.Sync();

            // PC 2 runs with both panels open.
            b.Use();
            AppViewModel app = ViewModelFactory.CreateAppViewModel(b.Home);
            foreach (PanelViewModel panel in app.Panels.ToList()) {
              views.Add(Open(panel));
            }
            WpfAppHost.Pump();
            PanelView viewA = views.Single(v => ((PanelViewModel)v.DataContext).ID == b.Panel(panelA.SyncId).ID);
            bool closedA = false;
            viewA.Closed += (s, e) => closedA = true;

            // PC 1: all buttons of A to B, then A deleted.
            a.Use();
            DataStore.Shortcuts.UpdateParentShortcutIDAndParentWindowID(one.ID, null, a.FirstPanelId);
            DataStore.Shortcuts.UpdateParentShortcutIDAndParentWindowID(two.ID, null, a.FirstPanelId);
            DataStore.Panels.Delete(panelA.ID);
            a.Sync();

            // PC 2's round, shown the way App.ShowSyncedChanges shows it.
            List<long> notesClosed = new List<long>();
            ShortcutViewModel.NotesDeleted = s => notesClosed.Add(s.ID);
            SyncResult result = b.Sync();
            app.ApplySync(result, w => views.Add(Open(w)), w => w.CloseThisWindow(null));
            WpfAppHost.Pump();

            Assert.True(closedA, "The window of the deleted panel is still open.");
            List<long> inDb = b.Panels().Select(p => p.ID).OrderBy(x => x).ToList();
            Assert.Equal(inDb, app.Panels.Where(p => !p.IsClone).Select(p => p.ID).OrderBy(x => x));
            Assert.Equal(inDb, views.Where(v => v.IsVisible).Select(v => ((PanelViewModel)v.DataContext).ID).OrderBy(x => x));
            PanelViewModel panelB = app.Panels.Single(p => p.ID == b.Panel(a.FirstPanelSyncId).ID);
            Assert.Equal(new[] { b.Button(one.SyncId).ID, b.Button(two.SyncId).ID }.OrderBy(x => x), panelB.RootShortcuts.Select(s => s.ID).OrderBy(x => x));
            // The moved buttons still exist: their note windows stay open.
            Assert.Empty(notesClosed);
          } finally {
            ShortcutViewModel.NotesDeleted = originalNotesDeleted;
            foreach (PanelView view in views) {
              view.Close();
            }
            WpfAppHost.Pump();
          }
        }
      });
    }

    [Fact]
    public void A_click_on_a_button_whose_panel_is_gone_does_not_throw() {
      WpfAppHost.Run(() => {
        using (TempDb db = new TempDb()) {
          long panelId = DataStore.Panels.GetAll().Single().ID;
          DataStore.Shortcuts.CreateNote(null, panelId);
          AppViewModel app = ViewModelFactory.CreateAppViewModel(db.Folder);
          PanelViewModel panel = app.Panels.Single();
          PanelView view = Open(panel);
          try {
            WpfAppHost.Pump();
            Button button = WpfAppHost.VisualDescendants<Button>(view).First(x => x.Name == "ButtonShortcut");
            // The panel is gone from the app (as after a sync removed it) while its view still shows the button.
            app.Panels.Remove(panel);
            MouseButtonEventArgs down = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent, Source = button };
            button.RaiseEvent(down);
          } finally {
            view.Close();
            WpfAppHost.Pump();
          }
        }
      });
    }
  }
}
