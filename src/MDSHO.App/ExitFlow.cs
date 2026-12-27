using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MDSHO.Common;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>
  /// Exit, after MDSHO's windows are gone: runs the last steps in the background and then ends MDSHO. When they take more
  /// than <see cref="ShowAfter"/>, a small window says what MDSHO is doing.
  /// </summary>
  public sealed class ExitFlow {
    /// <summary>A quicker exit shows no window.</summary>
    public static readonly TimeSpan ShowAfter = TimeSpan.FromSeconds(1);
    /// <summary>Steps that hang (a backup folder on a drive that doesn't answer) never keep MDSHO from ending.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(60);

    private readonly ExitSteps steps;
    private readonly IOneShotTimer showTimer;
    private readonly IOneShotTimer giveUpTimer;
    private readonly Action<Action> runInBackground;
    private readonly Action<Action> onWindowThread;
    private readonly Action finished;
    private bool ended;

    /// <param name="steps">The last steps.</param>
    /// <param name="showTimer">Waits for <see cref="ShowAfter"/>.</param>
    /// <param name="giveUpTimer">Waits for <see cref="GiveUpAfter"/>.</param>
    /// <param name="runInBackground">Runs the steps (Task.Run in the app).</param>
    /// <param name="onWindowThread">Runs an action later on the window's thread.</param>
    /// <param name="finished">Ends MDSHO; called once, on the window's thread.</param>
    public ExitFlow(ExitSteps steps, IOneShotTimer showTimer, IOneShotTimer giveUpTimer, Action<Action> runInBackground, Action<Action> onWindowThread, Action finished) {
      this.steps = steps;
      this.showTimer = showTimer;
      this.giveUpTimer = giveUpTimer;
      this.runInBackground = runInBackground;
      this.onWindowThread = onWindowThread;
      this.finished = finished;
    }

    /// <summary>The window that says what MDSHO is doing, or null while none was needed.</summary>
    public ClosingWindow Window { get; private set; }

    /// <summary>Starts the steps. Returns at once.</summary>
    public void Start() {
      this.steps.TextChanged += () => this.onWindowThread(ShowStep);
      this.showTimer.Start(ShowAfter, ShowWindow);
      this.giveUpTimer.Start(GiveUpAfter, () => {
        AppLog.Warning(null, "Exit took longer than {Seconds} s; MDSHO ends without waiting for the rest", GiveUpAfter.TotalSeconds);
        End();
      });
      this.runInBackground(() => {
        this.steps.Run();
        this.onWindowThread(End);
      });
    }

    private void ShowWindow() {
      if (this.ended) {
        return;
      }
      try {
        Window = new ClosingWindow { Step = this.steps.Text };
        Window.Show();
      } catch (Exception ex) {
        // MDSHO ends without it just as well.
        AppLog.Warning(ex, "The closing window could not be shown");
      }
    }

    private void ShowStep() {
      if (Window != null && !this.ended) {
        Window.Step = this.steps.Text;
      }
    }

    private void End() {
      if (this.ended) {
        return;
      }
      this.ended = true;
      this.showTimer.Stop();
      this.giveUpTimer.Stop();
      try {
        Window?.Close();
      } catch (Exception ex) {
        AppLog.Warning(ex, "The closing window could not be closed");
      }
      this.finished();
    }

    /// <summary>
    /// Hides every window at once, dialogs too (a modal one then returns to the code that opened it). They close when
    /// MDSHO ends, so an open note is still remembered as open, where it was.
    /// </summary>
    public static void HideWindows(IEnumerable<Window> windows) {
      foreach (Window window in windows.ToList()) {
        try {
          if (window.IsVisible) {
            window.Hide();
          }
        } catch (Exception ex) {
          AppLog.Warning(ex, "A window could not be hidden at exit");
        }
      }
      // An open menu or list is a window of its own that stays when the window it belongs to is hidden.
      foreach (Popup popup in PresentationSource.CurrentSources.OfType<PresentationSource>()
        .Select(s => (s.RootVisual as FrameworkElement)?.Parent).OfType<Popup>().ToList()) {
        if (popup.Child is ContextMenu menu) {
          menu.SetCurrentValue(ContextMenu.IsOpenProperty, false);
        } else {
          popup.SetCurrentValue(Popup.IsOpenProperty, false);
        }
      }
    }
  }
}
