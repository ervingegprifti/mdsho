using System;
using System.Collections.Generic;
using System.Linq;
using MDSHO.Common;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>When the What's new popup shows: once per update, not on a new install or a downgrade, never over another dialog.</summary>
  public class WhatsNewPromptTests : IDisposable {
    private const string Log = "## [2.10.0]\n### Added\n- Ten.\n## [2.9.0]\n### Fixed\n- Nine.\n## [2.8.0]\n### Changed\n- Eight.\n";
    private readonly TempDb db = new TempDb();
    private readonly List<WhatsNewUpdate> shown = new List<WhatsNewUpdate>();
    private ScreenSetupTests.FakeTimer timer = new ScreenSetupTests.FakeTimer();
    private bool dialogOpen;
    private string log = Log;
    private Action<WhatsNewUpdate> show;

    public WhatsNewPromptTests() { show = shown.Add; }

    public void Dispose() { db.Dispose(); }

    private WhatsNewPrompt Prompt(string version) {
      return new WhatsNewPrompt(version, timer, () => dialogOpen, () => Changelog.Parse(log), u => show(u));
    }

    private static BackupService Backups(string version) {
      return new BackupService(new FakeClock(), "TESTPC", System.IO.Path.GetTempPath(), version, new ScreenSetupTests.FakeTimer(), a => a());
    }

    /// <summary>A start of MDSHO as App does it: the old version is read, then this one is saved.</summary>
    private WhatsNewPrompt StartUp(string version) {
      timer = new ScreenSetupTests.FakeTimer();
      WhatsNewPrompt prompt = Prompt(version);
      App.RememberVersion(Backups(version), prompt);
      prompt.Start();
      return prompt;
    }

    private static string[] Texts(WhatsNewUpdate update) {
      return update.Groups.SelectMany(g => g.Items.Select(i => g.Kind + ": " + i.Text)).ToArray();
    }

    [Fact]
    public void Shows_a_few_seconds_after_the_first_start_of_a_new_version() {
      StartUp("2.9.0");
      WhatsNewPrompt prompt = StartUp("2.10.0");
      Assert.Empty(shown);
      Assert.True(prompt.IsWaiting);
      Assert.InRange(timer.Delay.Value, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10));
      timer.Fire();
      WhatsNewUpdate update = Assert.Single(shown);
      Assert.Equal(("2.9.0", "2.10.0"), (update.From, update.To));
      Assert.Equal(new[] { "New: Ten." }, Texts(update));
      Assert.False(prompt.IsWaiting);
      Assert.False(timer.Running);
    }

    [Fact]
    public void An_update_over_several_versions_shows_all_their_changes() {
      StartUp("2.7.0");
      StartUp("2.10.0");
      timer.Fire();
      Assert.Equal(new[] { "New: Ten.", "Changed: Eight.", "Fixed: Nine." }, Texts(Assert.Single(shown)));
    }

    [Fact]
    public void Not_on_a_new_install_nor_when_the_old_version_is_not_known() {
      WhatsNewPrompt prompt = StartUp("2.10.0");
      Assert.False(timer.Running);
      Assert.False(prompt.IsWaiting);
      DataStore.AppSettings.Set(BackupService.LastAppVersionKey, "something");
      StartUp("2.10.0");
      Assert.False(timer.Running);
      Assert.Empty(shown);
    }

    [Fact]
    public void Not_on_the_same_version_or_a_downgrade() {
      StartUp("2.9.0");
      StartUp("2.9.0");
      Assert.False(timer.Running);
      StartUp("2.8.0");
      Assert.False(timer.Running);
      Assert.Empty(shown);
    }

    [Fact]
    public void Closing_MDSHO_drops_the_waiting_popup_and_the_next_start_shows_it() {
      StartUp("2.9.0");
      StartUp("2.10.0").Stop();
      Assert.False(timer.Running);
      StartUp("2.10.0");
      timer.Fire();
      Assert.Single(shown);
    }

    [Fact]
    public void Shows_only_once_for_an_update() {
      StartUp("2.9.0");
      StartUp("2.10.0");
      timer.Fire();
      StartUp("2.10.0");
      Assert.False(timer.Running);
      Assert.Single(shown);
    }

    [Fact]
    public void Shows_at_the_next_start_when_MDSHO_closed_before_it_showed() {
      StartUp("2.9.0");
      StartUp("2.10.0"); // closed at once
      Assert.Equal("2.10.0", DataStore.AppSettings.Get(BackupService.LastAppVersionKey));
      Assert.Equal("2.9.0", DataStore.AppSettings.Get(WhatsNewPrompt.FromKey));
      StartUp("2.10.0");
      timer.Fire();
      Assert.Equal("2.9.0", Assert.Single(shown).From);
      StartUp("2.10.0");
      Assert.False(timer.Running);
    }

    [Fact]
    public void A_second_update_before_it_showed_keeps_the_first_old_version() {
      StartUp("2.8.0");
      StartUp("2.9.0");
      StartUp("2.10.0");
      timer.Fire();
      WhatsNewUpdate update = Assert.Single(shown);
      Assert.Equal("2.8.0", update.From);
      Assert.Equal(new[] { "New: Ten.", "Fixed: Nine." }, Texts(update));
    }

    [Fact]
    public void A_downgrade_forgets_an_update_that_did_not_show() {
      StartUp("2.8.0");
      StartUp("2.10.0");
      WhatsNewPrompt prompt = StartUp("2.9.0");
      Assert.False(timer.Running);
      Assert.False(prompt.IsWaiting);
    }

    [Fact]
    public void Waits_while_another_dialog_is_open() {
      StartUp("2.9.0");
      dialogOpen = true;
      WhatsNewPrompt prompt = StartUp("2.10.0");
      timer.Fire();
      timer.Fire();
      Assert.Empty(shown);
      Assert.True(prompt.IsWaiting);
      Assert.True(timer.Running);
      dialogOpen = false;
      timer.Fire();
      Assert.Single(shown);
    }

    [Fact]
    public void Shows_nothing_when_there_are_no_changes_to_show() {
      log = "## [2.9.0]\n### Added\n- Nine.\n";
      StartUp("2.9.0");
      WhatsNewPrompt prompt = StartUp("2.10.0");
      timer.Fire();
      Assert.Empty(shown);
      Assert.False(prompt.IsWaiting);
      StartUp("2.10.0");
      Assert.False(timer.Running);
    }

    [Fact]
    public void A_failure_is_logged_never_thrown_and_the_next_start_tries_again() {
      using (LogCapture capture = new LogCapture()) {
        StartUp("2.9.0");
        show = u => throw new InvalidOperationException("no window");
        WhatsNewPrompt prompt = StartUp("2.10.0");
        timer.Fire();
        Assert.False(prompt.IsWaiting); // the review prompt doesn't wait for ever
        Assert.False(timer.Running);
        Assert.Contains(capture.Events, e => e.Level == Serilog.Events.LogEventLevel.Warning && e.Exception is InvalidOperationException);
      }
      show = shown.Add;
      StartUp("2.10.0");
      timer.Fire();
      Assert.Single(shown);
    }

    [Fact]
    public void Without_a_database_nothing_is_thrown() {
      IDataStoreFailure(() => {
        WhatsNewPrompt prompt = Prompt("2.10.0");
        prompt.RecordUpdate("2.9.0");
        prompt.Start();
        Assert.False(prompt.IsWaiting);
      });
    }

    // Runs with the settings table gone: every read and write fails.
    private void IDataStoreFailure(Action body) {
      db.Exec("ALTER TABLE AppSettings RENAME TO AppSettingsGone");
      try {
        body();
      } finally {
        db.Exec("ALTER TABLE AppSettingsGone RENAME TO AppSettings");
      }
    }

    [Fact]
    public void The_setting_stays_on_this_PC() {
      SyncSetting setting = SyncFields.Settings.Single(s => s.Key == WhatsNewPrompt.FromKey);
      Assert.Equal(SyncScope.Local, setting.Scope);
    }

    [Fact]
    public void The_review_prompt_waits_until_the_popup_has_shown_and_is_closed() {
      using (FakeAppServices fake = new FakeAppServices()) {
        Func<bool> old = ReviewWindow.IsDialogOpen;
        bool windowOpen = false;
        ReviewWindow.IsDialogOpen = () => windowOpen;
        try {
          timer = new ScreenSetupTests.FakeTimer();
          show = u => windowOpen = true;
          WhatsNewPrompt prompt = Prompt("2.10.0");
          fake.Services.WhatsNew = prompt;
          Assert.False(fake.Services.ReviewMustWait());
          prompt.RecordUpdate("2.9.0");
          prompt.Start();
          Assert.True(fake.Services.ReviewMustWait()); // it comes first
          timer.Fire();
          Assert.True(fake.Services.ReviewMustWait()); // it is open
          windowOpen = false;
          Assert.False(fake.Services.ReviewMustWait());
        } finally {
          ReviewWindow.IsDialogOpen = old;
        }
      }
    }
  }
}
