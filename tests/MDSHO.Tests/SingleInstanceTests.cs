using System;
using System.Diagnostics;
using System.Threading;
using MDSHO.Common;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.8.1: only one MDSHO runs. Starting it again while the old one is closing waits for it; while it really runs, the
  /// second start is told so at once. A thread stands for each MDSHO, as a lock belongs to a thread.
  /// </summary>
  public class SingleInstanceTests {
    private readonly string name = @"Local\MDSHO-Tests-" + Guid.NewGuid().ToString("N");

    // Another MDSHO that holds the lock until told to end; it may say first that it is closing.
    private sealed class Other : IDisposable {
      private readonly ManualResetEventSlim end = new ManualResetEventSlim();
      private readonly Thread thread;
      public Other(string name, bool closing) {
        using (ManualResetEventSlim ready = new ManualResetEventSlim()) {
          thread = new Thread(() => {
            using (SingleInstance instance = new SingleInstance(name)) {
              Got = instance.Acquire(TimeSpan.Zero);
              if (closing) {
                instance.TellClosing();
              }
              ready.Set();
              end.Wait(TimeSpan.FromSeconds(20));
            }
          }) { IsBackground = true };
          thread.Start();
          Assert.True(ready.Wait(TimeSpan.FromSeconds(10)));
        }
      }
      public bool Got { get; private set; }
      public void EndAfter(int ms) { new Timer(_ => end.Set(), null, ms, Timeout.Infinite); }
      public void Dispose() { end.Set(); thread.Join(); }
    }

    [Fact]
    public void The_first_start_gets_the_lock() {
      using (SingleInstance first = new SingleInstance(name)) {
        Assert.True(first.Acquire(TimeSpan.FromSeconds(5)));
        Assert.False(first.WaitedForClosing);
      }
    }

    [Fact]
    public void A_second_start_while_MDSHO_runs_is_told_at_once() {
      using (Other other = new Other(name, closing: false))
      using (SingleInstance second = new SingleInstance(name)) {
        Assert.True(other.Got);
        Stopwatch watch = Stopwatch.StartNew();
        Assert.False(second.Acquire(TimeSpan.FromSeconds(10)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), "waited " + watch.Elapsed);
      }
    }

    [Fact]
    public void A_second_start_while_MDSHO_closes_waits_for_it_and_starts() {
      using (Other other = new Other(name, closing: true))
      using (SingleInstance second = new SingleInstance(name)) {
        Stopwatch watch = Stopwatch.StartNew();
        other.EndAfter(600);
        Assert.True(second.Acquire(TimeSpan.FromSeconds(15)));
        Assert.True(second.WaitedForClosing);
        Assert.True(watch.Elapsed > TimeSpan.FromMilliseconds(400), "waited only " + watch.Elapsed);
      }
    }

    [Fact]
    public void A_second_start_gives_up_when_the_closing_one_never_ends() {
      using (new Other(name, closing: true))
      using (SingleInstance second = new SingleInstance(name)) {
        Stopwatch watch = Stopwatch.StartNew();
        Assert.False(second.Acquire(TimeSpan.FromMilliseconds(500)));
        Assert.InRange(watch.Elapsed, TimeSpan.FromMilliseconds(400), TimeSpan.FromSeconds(5));
      }
    }

    [Fact]
    public void Of_two_that_wait_the_one_that_comes_second_is_told_MDSHO_runs() {
      using (Other old = new Other(name, closing: true)) {
        bool? late = null;
        bool firstGot = false;
        using (ManualResetEventSlim firstIn = new ManualResetEventSlim()) {
          Thread first = new Thread(() => {
            using (SingleInstance a = new SingleInstance(name)) {
              firstGot = a.Acquire(TimeSpan.FromSeconds(15));
              firstIn.Set();
              // Runs on, longer than the other one may take to find out.
              SpinWait.SpinUntil(() => late != null, TimeSpan.FromSeconds(10));
            }
          }) { IsBackground = true };
          first.Start();
          old.Dispose();
          Assert.True(firstIn.Wait(TimeSpan.FromSeconds(10)));
          Assert.True(firstGot);
          Stopwatch watch = Stopwatch.StartNew();
          using (SingleInstance b = new SingleInstance(name)) {
            late = b.Acquire(TimeSpan.FromSeconds(8));
          }
          Assert.False(late);
          Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), "waited " + watch.Elapsed);
          first.Join();
        }
      }
    }

    [Fact]
    public void After_it_ended_MDSHO_starts_again() {
      using (new Other(name, closing: true)) { }
      using (SingleInstance next = new SingleInstance(name)) {
        Assert.True(next.Acquire(TimeSpan.Zero));
      }
    }
  }
}
