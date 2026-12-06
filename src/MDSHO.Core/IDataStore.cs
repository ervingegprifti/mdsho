namespace MDSHO.Core {

  /// <summary>
  /// Entry point to the persistence layer: the repositories, transaction scopes and the schema upgrade.
  /// </summary>
  public interface IDataStore {
    /// <summary>Panels repository.</summary>
    IPanelRepository Panels { get; }
    /// <summary>Clones repository.</summary>
    IPanelCloneRepository Clones { get; }
    /// <summary>Shortcuts repository.</summary>
    IShortcutRepository Shortcuts { get; }
    /// <summary>The places of note windows.</summary>
    INoteWindowRepository NoteWindows { get; }
    /// <summary>The default colours saved for panels and for notes.</summary>
    IDefaultColorsRepository DefaultColors { get; }
    /// <summary>App-wide settings on this PC.</summary>
    IAppSettingsRepository AppSettings { get; }
    /// <summary>Screen setups and window places on this PC.</summary>
    IScreenSetupRepository ScreenSetups { get; }
    /// <summary>The History table.</summary>
    IHistoryRepository History { get; }
    /// <summary>The deleted panels and buttons, kept for sync.</summary>
    IDeletedItemsRepository DeletedItems { get; }
    /// <summary>The images pasted in notes.</summary>
    INoteImageRepository NoteImages { get; }
    /// <summary>Begin a transaction scope (joins the current one on this thread, if any).</summary>
    ITransactionScope BeginTransaction();
    /// <summary>Create the database if missing and apply every pending schema migration (with a backup first).
    /// Throws <see cref="DatabaseTooNewException"/>, without touching the file, when the database is newer than this app.</summary>
    void Upgrade();
  }

}
