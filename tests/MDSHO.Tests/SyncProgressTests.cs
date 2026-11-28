using System;
using System.Collections.Generic;
using System.Linq;
using MDSHO.Core;
using MDSHO.Data;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.1.0: a round tells how far it is: files done and files in all (the other PCs' files it reads, then its own it
  /// writes), so Settings and the panels can show a percent on a big round.
  /// </summary>
  public class SyncProgressTests : IDisposable {
    private readonly SyncPcs pcs = new SyncPcs();
    private readonly SyncPc a;
    private readonly SyncPc b;

    public SyncProgressTests() {
      a = pcs.Add("Home PC");
      b = pcs.Add("Work PC");
    }

    public void Dispose() { pcs.Dispose(); }

    private static void Notes(SyncPc pc, int count) {
      pc.Use();
      for (int i = 0; i < count; i++) {
        Shortcut s = DataStore.Shortcuts.CreateNote(null, pc.FirstPanelId);
        DataStore.Shortcuts.UpdateNoteText(s.ID, "note " + i);
      }
    }

    private static List<(int Done, int Total)> Watch(SyncPc pc) {
      List<(int, int)> calls = new List<(int, int)>();
      pc.Progress = (done, total) => calls.Add((done, total));
      return calls;
    }

    [Fact]
    public void Writing_counts_each_file_up_to_the_total() {
      Notes(a, 30);
      List<(int Done, int Total)> calls = Watch(a);
      a.Sync();
      Assert.NotEmpty(calls);
      // The first panel and 30 notes at least; every file once, in order.
      Assert.True(calls.Last().Total >= 31);
      Assert.Equal(calls.Last().Total, calls.Last().Done);
      Assert.Equal(Enumerable.Range(1, calls.Count).ToArray(), calls.Select(c => c.Done).ToArray());
      Assert.All(calls, c => Assert.Equal(calls.Last().Total, c.Total));
    }

    [Fact]
    public void Reading_the_other_PCs_counts_their_new_files_first() {
      Notes(a, 30);
      a.Sync();
      List<(int Done, int Total)> calls = Watch(b);
      b.Sync();
      Assert.NotEmpty(calls);
      Assert.True(calls[0].Total >= 31, "the reads are known before the first file");
      Assert.Equal(calls.Last().Total, calls.Last().Done);
      Assert.All(calls.Zip(calls.Skip(1)), p => Assert.True(p.Second.Done > p.First.Done && p.Second.Total >= p.First.Total));
    }

    [Fact]
    public void A_round_with_nothing_to_do_reports_nothing() {
      a.Sync();
      b.Sync();
      a.Sync();
      List<(int Done, int Total)> calls = Watch(a);
      a.Sync();
      Assert.Empty(calls);
    }
  }
}
