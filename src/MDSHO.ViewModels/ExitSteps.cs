using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using MDSHO.Common;

namespace MDSHO.ViewModels {

  /// <summary>
  /// What MDSHO still does when it closes, after its windows are gone: each step on its own, so one that fails never stops
  /// the next, with the time each took in the log. Runs in the background at Exit, and on the window's thread when Windows
  /// signs out.
  /// </summary>
  public sealed class ExitSteps {
    private readonly List<(string Name, string Text, Action<Action<string>> Run)> steps = new List<(string, string, Action<Action<string>>)>();
    private readonly ManualResetEventSlim done = new ManualResetEventSlim();

    /// <summary>What is being done now, for the user: "Backing up", say. Empty before the first step.</summary>
    public string Text { get; private set; } = "";

    /// <summary>Raised when <see cref="Text"/> changed (on the thread the steps run on).</summary>
    public event Action TextChanged;

    /// <summary>Adds a step: its name in the log, its text for the user (null keeps the last one) and the work, which gets
    /// an action that changes the text.</summary>
    public ExitSteps Add(string name, string text, Action<Action<string>> run) {
      this.steps.Add((name, text, run));
      return this;
    }

    /// <summary>Runs the steps in order. Never throws.</summary>
    public void Run() {
      try {
        foreach ((string name, string text, Action<Action<string>> run) in this.steps) {
          Stopwatch took = Stopwatch.StartNew();
          try {
            if (text != null) {
              Say(text);
            }
            run(Say);
          } catch (Exception ex) {
            AppLog.Error(ex, "Exit step {Step} failed", name);
          }
          AppLog.Information("Exit step {Step} took {Ms} ms", name, took.ElapsedMilliseconds);
        }
      } finally {
        this.done.Set();
      }
    }

    private void Say(string text) {
      if (text != Text) {
        Text = text;
        TextChanged?.Invoke();
      }
    }

    /// <summary>Waits until every step ran. False when they still run after the limit.</summary>
    public bool Wait(TimeSpan limit) {
      return this.done.Wait(limit);
    }
  }
}
