using System;
using System.ComponentModel;
using MDSHO.Common;

namespace MDSHO.ViewModels {

  /// <summary>Which sync dot the panels show.</summary>
  public enum SyncDot {
    /// <summary>A hollow circle in the title text's colour: sync is off.</summary>
    Off,
    /// <summary>A filled dot in the title text's colour: sync is on and up to date.</summary>
    Connected,
    /// <summary>A dot in the title text's colour that fades in and out: a round has run longer than a second.</summary>
    Syncing,
    /// <summary>An orange dot that stays: something is wrong.</summary>
    Problem
  }

  /// <summary>
  /// The sync dot in every panel's title bar, from <see cref="SyncService"/>. It is hollow while sync is off and filled
  /// while connected. A round makes it fade in and out only once it has run <see cref="Delay"/>, so a small round doesn't
  /// blink. A problem shows at once and stays while sync tries again. The tooltip says what the Sync page says.
  /// </summary>
  public sealed class SyncIndicator : INotifyPropertyChanged {
    /// <summary>How long a round runs before the dot fades.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);

    private SyncService sync;
    private readonly Action changed;
    private readonly IOneShotTimer timer;
    private readonly Action<Action> toUi;
    private int updateWaits;
    private SyncDot dot = SyncDot.Off;
    private string toolTip = "";
    private SyncState problem;
    private string problemHint;

    /// <param name="sync">The sync service.</param>
    /// <param name="timer">Waits <see cref="Delay"/> (on the UI thread).</param>
    /// <param name="toUi">Runs an action on the UI thread (sync tells of changes on its own thread).</param>
    public SyncIndicator(SyncService sync, IOneShotTimer timer, Action<Action> toUi) {
      this.timer = timer ?? throw new ArgumentNullException(nameof(timer));
      this.toUi = toUi ?? throw new ArgumentNullException(nameof(toUi));
      this.changed = () => {
        // One update waits at a time: a round can report many times at once.
        if (System.Threading.Interlocked.Exchange(ref this.updateWaits, 1) == 0) {
          this.toUi(() => {
            System.Threading.Interlocked.Exchange(ref this.updateWaits, 0);
            Update();
          });
        }
      };
      Follow(sync);
    }

    /// <summary>Follows another sync service (the app makes its own at start, after the panels opened).</summary>
    public void Follow(SyncService sync) {
      if (sync == null) {
        throw new ArgumentNullException(nameof(sync));
      }
      if (this.sync != null) {
        this.sync.Changed -= this.changed;
      }
      this.sync = sync;
      sync.Changed += this.changed;
      Update();
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler PropertyChanged;

    /// <summary>The dot to show.</summary>
    public SyncDot Dot {
      get { return this.dot; }
      private set {
        if (this.dot != value) {
          this.dot = value;
          PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Dot)));
        }
      }
    }

    /// <summary>
    /// "Sync is off. Click for Sync settings.", the synced or problem words with "Click for Sync settings.", or
    /// "Syncing..." with the progress. Built when read, as its times go on without a change of the sync.
    /// </summary>
    public string ToolTip {
      get {
        SyncState state = this.sync.State;
        if (state == SyncState.Syncing) {
          // A problem stays, with its words, while sync tries again.
          return Dot == SyncDot.Problem ? ProblemText() : SyncingText();
        }
        return this.sync.IsProblem ? ProblemText() : this.sync.StatusText + " Click for Sync settings.";
      }
    }

    private string ProblemText() {
      if (this.sync.IsProblem) {
        this.problem = this.sync.State;
        this.problemHint = this.sync.StatusHint;
      }
      return this.sync.StatusTextOf(this.problem) + " " + this.problemHint + " Click for Sync settings.";
    }

    // Tells when the words changed.
    private void TellToolTip() {
      string now = ToolTip;
      if (this.toolTip != now) {
        this.toolTip = now;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ToolTip)));
      }
    }

    private void Update() {
      if (this.sync.State == SyncState.Off) {
        StopWaiting();
        TellToolTip();
        Dot = SyncDot.Off;
        return;
      }
      if (this.sync.IsProblem) {
        StopWaiting();
        TellToolTip();
        Dot = SyncDot.Problem;
        return;
      }
      if (this.sync.State != SyncState.Syncing) {
        StopWaiting();
        TellToolTip();
        Dot = SyncDot.Connected;
        return;
      }
      // A problem stays orange, with its words, while sync tries again.
      if (Dot == SyncDot.Problem) {
        return;
      }
      // The dot stays a steady "connected" dot through a quick round; only a longer one makes it fade.
      if (Dot != SyncDot.Syncing) {
        Dot = SyncDot.Connected;
      }
      TellToolTip();
      if (Dot != SyncDot.Syncing && !this.waiting) {
        this.waiting = true;
        this.timer.Start(Delay, () => {
          this.waiting = false;
          if (this.sync.State == SyncState.Syncing) {
            TellToolTip();
            Dot = SyncDot.Syncing;
          }
        });
      }
    }

    private bool waiting;

    private void StopWaiting() {
      this.waiting = false;
      this.timer.Stop();
    }

    private string SyncingText() {
      if (!this.sync.IsBigRound) {
        return "Syncing...";
      }
      TimeSpan? left = this.sync.TimeLeft;
      return "Syncing " + this.sync.Percent + "%, " + this.sync.ProgressText + (left == null ? "" : ", " + SyncService.TimeLeftText(left.Value)) + ".";
    }
  }
}
