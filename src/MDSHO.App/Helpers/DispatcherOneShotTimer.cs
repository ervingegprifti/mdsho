using System;
using System.Windows.Threading;

namespace MDSHO.Helpers {

  /// <summary>
  /// A one-shot timer that calls back on the UI thread. Make it on the UI thread; Start and Stop may then be called from
  /// any thread (sync starts its retry from a background round).
  /// </summary>
  public sealed class DispatcherOneShotTimer : Common.IOneShotTimer {
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private DispatcherTimer timer;

    public void Start(TimeSpan delay, Action elapsed) {
      if (!this.dispatcher.CheckAccess()) {
        this.dispatcher.BeginInvoke(new Action(() => Start(delay, elapsed)));
        return;
      }
      Stop();
      DispatcherTimer started = new DispatcherTimer(DispatcherPriority.Normal, this.dispatcher) { Interval = delay };
      started.Tick += (s, e) => {
        started.Stop();
        if (ReferenceEquals(this.timer, started)) {
          this.timer = null;
        }
        elapsed();
      };
      this.timer = started;
      started.Start();
    }

    public void Stop() {
      if (!this.dispatcher.CheckAccess()) {
        this.dispatcher.BeginInvoke(new Action(Stop));
        return;
      }
      this.timer?.Stop();
      this.timer = null;
    }
  }
}
