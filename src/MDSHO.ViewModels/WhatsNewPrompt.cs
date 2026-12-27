using System;
using System.Collections.Generic;
using MDSHO.Common;
using MDSHO.Data;

namespace MDSHO.ViewModels {

  /// <summary>What the popup after an update shows: the old and the new version, and the changes between them.</summary>
  public sealed record WhatsNewUpdate(string From, string To, IReadOnlyList<ChangeGroup> Groups);

  /// <summary>
  /// Decides when the What's new popup shows: once after an update, a few seconds after the panels open, never over another
  /// MDSHO dialog. Not on a new install, after a downgrade, when the old version isn't known, or without changes to show.
  /// The old version is kept in AppSettings until the popup shows, so closing MDSHO before that only puts it off to the
  /// next start. A failure is logged and never stops MDSHO.
  /// </summary>
  public sealed class WhatsNewPrompt {
    /// <summary>AppSettings key: the version updated from, while its popup has not shown yet; "" after it.</summary>
    public const string FromKey = "WhatsNewFrom";
    /// <summary>The wait after start, and again while a dialog is open.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private readonly string appVersion;
    private readonly IOneShotTimer timer;
    private readonly Func<bool> isDialogOpen;
    private readonly Func<IReadOnlyList<ChangelogVersion>> changelog;
    private readonly Action<WhatsNewUpdate> show;

    /// <param name="appVersion">This MDSHO version (Major.Minor.Build).</param>
    /// <param name="timer">Calls back after the wait.</param>
    /// <param name="isDialogOpen">True while another MDSHO dialog is open.</param>
    /// <param name="changelog">Reads the changelog; only called when there is an update to show.</param>
    /// <param name="show">Shows the window.</param>
    public WhatsNewPrompt(string appVersion, IOneShotTimer timer, Func<bool> isDialogOpen, Func<IReadOnlyList<ChangelogVersion>> changelog, Action<WhatsNewUpdate> show) {
      this.appVersion = appVersion ?? throw new ArgumentNullException(nameof(appVersion));
      this.timer = timer ?? throw new ArgumentNullException(nameof(timer));
      this.isDialogOpen = isDialogOpen ?? throw new ArgumentNullException(nameof(isDialogOpen));
      this.changelog = changelog ?? throw new ArgumentNullException(nameof(changelog));
      this.show = show ?? throw new ArgumentNullException(nameof(show));
    }

    /// <summary>True from <see cref="Start"/> until the popup of an update has shown; the review prompt waits for it.</summary>
    public bool IsWaiting { get; private set; }

    /// <summary>
    /// At start, before this version is saved as the last one run: keeps <paramref name="lastVersion"/> when this version is
    /// newer. An older one still waiting stays, so no change is missed. Never throws.
    /// </summary>
    public void RecordUpdate(string lastVersion) {
      try {
        Version last = Changelog.ParseVersion(lastVersion);
        Version now = Changelog.ParseVersion(this.appVersion);
        Version waiting = Changelog.ParseVersion(DataStore.AppSettings.Get(FromKey));
        if (last == null || last > now) {
          if (waiting != null) {
            DataStore.AppSettings.Set(FromKey, "");
          }
        } else if (last < now && (waiting == null || last < waiting)) {
          DataStore.AppSettings.Set(FromKey, last.ToString());
        }
      } catch (Exception ex) {
        AppLog.Warning(ex, "The update for What's new could not be saved");
      }
    }

    /// <summary>Once the panels are open: waits a few seconds, then shows the popup of an update that has not shown yet. Never throws.</summary>
    public void Start() {
      try {
        if (Changelog.ParseVersion(DataStore.AppSettings.Get(FromKey)) != null) {
          IsWaiting = true;
          this.timer.Start(Wait, Check);
        }
      } catch (Exception ex) {
        IsWaiting = false;
        AppLog.Warning(ex, "What's new could not start");
      }
    }

    /// <summary>When MDSHO closes: the popup waits for the next start.</summary>
    public void Stop() {
      this.timer.Stop();
    }

    private void Check() {
      try {
        if (this.isDialogOpen()) {
          this.timer.Start(Wait, Check);
          return;
        }
        string from = DataStore.AppSettings.Get(FromKey);
        IReadOnlyList<ChangeGroup> groups = Changelog.Since(this.changelog(), Changelog.ParseVersion(from), Changelog.ParseVersion(this.appVersion));
        // Forgotten before it shows, so it can't show twice; put back when it could not show.
        DataStore.AppSettings.Set(FromKey, "");
        if (groups.Count > 0) {
          try {
            this.show(new WhatsNewUpdate(from, this.appVersion, groups));
          } catch {
            DataStore.AppSettings.Set(FromKey, from);
            throw;
          }
          AppLog.Information("What's new was shown for the update from {From} to {To}", from, this.appVersion);
        }
        IsWaiting = false;
      } catch (Exception ex) {
        IsWaiting = false;
        AppLog.Warning(ex, "What's new could not be shown");
      }
    }
  }
}
