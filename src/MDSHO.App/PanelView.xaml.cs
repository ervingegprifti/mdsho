using MDSHO.ViewModels;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using MDSHO.Data;
using MDSHO.Helpers;
using System.Collections.Generic;


namespace MDSHO {
  /// <summary>
  /// Interaction logic for PanelView.xaml
  /// </summary>
  public partial class PanelView : Window {

		/// <summary>Opens the About window with this window's icons; the title menu's About and a double-click on the title icon use it. Tests replace it.</summary>
		public Action<IconGlyphs> ShowAbout { get; set; } = icons => ((App)Application.Current).ShowAboutWindow(icons);

		/// <summary>Opens the What's new list with this window's icons. Tests replace it.</summary>
		public Action<IconGlyphs> ShowWhatsNew { get; set; } = AllUpdatesWindow.Open;

		/// <summary>Restarts MDSHO from the title menu; tests replace it.</summary>
		public Action RestartMdsho { get; set; } = () => ((App)Application.Current).RestartMdsho(silent: false);

		/// <summary>Creates the window for a view model (a real window or a clone) and moves it back on screen if its saved position is no longer visible.</summary>
		public PanelView(PanelViewModel panel) {
      InitializeComponent();
			this.InitializeWindowEvents();
			this.InitializeControlEvents();
			this.Closing += (s, e) => {
				// Its dialogs close first; when one is still asking something, the panel closes after it.
				if (!e.Cancel && !OwnedDialogs.CloseAll(this)) {
					e.Cancel = true;
					this.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(Close));
				}
			};
			// Restore: a window saved on a disconnected monitor must not reopen invisible.
			try {
				ScreenInfoProvider.EnsureWindowOnScreen(panel);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
			this.DataContext = panel;
			// Drops on the shortcut tree go through the App's drop handler, which uses this window's view model.
			GongSolutions.Wpf.DragDrop.DragDrop.SetDropHandler(this.TreeViewShortcuts, new ShortcutDropHandler(panel));
			SetPinned(panel.IsTopmost);
			// A window restored at a docked position starts with square corners.
			RefreshDocked();
			// The More options dots follow the icon set (bold with solid icons).
			ShowMoreIcon();
			// On a main panel More options is the last button, so it takes the rounded corner.
			if (!panel.ShowCloseClone) {
				this.ButtonHeaderMore.Style = (Style)FindResource("StyleHeaderMostRightButton");
			}
			System.ComponentModel.PropertyChangedEventHandler iconsChanged = (s, e) => ShowMoreIcon();
			panel.Appearance.PropertyChanged += iconsChanged;
			this.Closed += (s, e) => panel.Appearance.PropertyChanged -= iconsChanged;
			InitializeSyncDot();
		}

		private readonly TextBlock syncDotText = new TextBlock { MaxWidth = 300, TextWrapping = TextWrapping.Wrap };

		// The sync dot follows SyncIndicator; a click opens Settings on the Sync page.
		private void InitializeSyncDot() {
			SyncIndicator indicator = AppServices.Current.SyncIndicator;
			System.ComponentModel.PropertyChangedEventHandler changed = (s, e) => ShowSyncDot(indicator);
			indicator.PropertyChanged += changed;
			this.Closed += (s, e) => indicator.PropertyChanged -= changed;
			this.BorderSyncDot.ToolTip = this.syncDotText;
			// "5 minutes ago" goes on without a change, so the text is built as the tooltip opens.
			this.BorderSyncDot.ToolTipOpening += (s, e) => this.syncDotText.Text = indicator.ToolTip;
			// Not a drag of the panel.
			this.BorderSyncDot.MouseLeftButtonDown += (s, e) => e.Handled = true;
			this.BorderSyncDot.MouseLeftButtonUp += (s, e) => {
				e.Handled = true;
				ShowSettingsWindow("Sync");
			};
			// A little right of the title text: follow the text's width. Hidden while the title is edited.
			this.EditableTextBlockHeaderTitle.LayoutUpdated += (s, e) => PlaceSyncDot();
			if (this.DataContext is PanelViewModel window) {
				System.ComponentModel.PropertyChangedEventHandler editing = (s, e) => {
					if (e.PropertyName == nameof(PanelViewModel.IsEditingTitle)) { ShowSyncDot(indicator); }
				};
				window.PropertyChanged += editing;
				this.Closed += (s, e) => window.PropertyChanged -= editing;
			}
			ShowSyncDot(indicator);
		}

		// The dot's left margin is the title text's width (its padding adds the gap); a long title pushes it out of view.
		private void PlaceSyncDot() {
			double left = this.EditableTextBlockHeaderTitle.DisplayWidth;
			if (this.BorderSyncDot.Margin.Left != left) {
				this.BorderSyncDot.Margin = new Thickness(left, 0, 0, 0);
			}
		}

		/// <summary>The sync dot's opacity while syncing: on at once, fading away over 1.2 s, a short rest, again.</summary>
		public static System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames SyncDotFade() {
			System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames fade = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames {
				Duration = TimeSpan.FromMilliseconds(1400),
				RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
			};
			fade.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.Zero)));
			fade.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(0.05, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1200))) {
				EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
			});
			// A few steps a second: at full speed it slows typing in a note while a round runs.
			System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(fade, 5);
			fade.Freeze();
			return fade;
		}

		private bool syncDotFading;

		// The four states: a 1 px hollow ring while sync is off, a steady filled dot while connected, fading while a
		// round runs, steady orange on a problem. The dot takes the panel's title text colour (the problem dot stays
		// orange) and follows a colour change live; it is hidden only while the title is edited.
		private void ShowSyncDot(SyncIndicator indicator) {
			SyncDot dot = indicator.Dot;
			bool editing = (this.DataContext as PanelViewModel)?.IsEditingTitle == true;
			this.BorderSyncDot.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
			this.syncDotText.Text = indicator.ToolTip;
			System.Windows.Data.BindingOperations.ClearBinding(this.EllipseSyncDot, System.Windows.Shapes.Shape.FillProperty);
			System.Windows.Data.BindingOperations.ClearBinding(this.EllipseSyncDot, System.Windows.Shapes.Shape.StrokeProperty);
			if (dot == SyncDot.Off) {
				// Hollow: a 1 px ring in the title's colour, with nothing inside.
				System.Windows.Data.BindingOperations.SetBinding(this.EllipseSyncDot, System.Windows.Shapes.Shape.StrokeProperty,
					new System.Windows.Data.Binding(nameof(System.Windows.Controls.Control.Foreground)) { Source = this.EditableTextBlockHeaderTitle });
				this.EllipseSyncDot.StrokeThickness = 1;
				this.EllipseSyncDot.Fill = System.Windows.Media.Brushes.Transparent;
			} else {
				this.EllipseSyncDot.ClearValue(System.Windows.Shapes.Shape.StrokeProperty);
				this.EllipseSyncDot.StrokeThickness = 0;
				// The filled dot takes the panel's title text colour, so it reads as part of the title. A problem stays
				// orange, to stand out from the rest of the title bar.
				if (dot == SyncDot.Problem) {
					this.EllipseSyncDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Theme.SyncProblemDot");
				} else {
					System.Windows.Data.BindingOperations.SetBinding(this.EllipseSyncDot, System.Windows.Shapes.Shape.FillProperty,
						new System.Windows.Data.Binding(nameof(System.Windows.Controls.Control.Foreground)) { Source = this.EditableTextBlockHeaderTitle });
				}
			}
			bool fade = dot == SyncDot.Syncing;
			if (fade != this.syncDotFading) {
				// Null stops the fade and leaves the dot at full opacity.
				this.EllipseSyncDot.BeginAnimation(UIElement.OpacityProperty, fade ? SyncDotFade() : null);
			}
			this.syncDotFading = fade;
		}

		// A box in the menu's Mark row: closes the menu; the box's command sets the mark.
		private void MarkBox_Click(object sender, RoutedEventArgs e) {
			MDSHO.Helpers.ColorRow.CloseMenu(sender, e);
		}

		// IconGlyphs.More: three dots in Segoe UI, as on the note title bar; a glyph of the icon font keeps the icon font.
		private void ShowMoreIcon() {
			IconGlyphs icons = (this.DataContext as PanelViewModel)?.Appearance?.Icons;
			if (icons == null) {
				return;
			}
			Button more = this.ButtonHeaderMore;
			more.Content = icons.More;
			if (TextEditWindow.IsIconFontGlyph(icons.More)) {
				more.ClearValue(FontFamilyProperty);
				more.ClearValue(FontSizeProperty);
				more.ClearValue(FontWeightProperty);
			} else {
				more.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
				more.FontSize = 11;
				more.FontWeight = FontWeights.Normal; // bold dots look heavy, so never bold
			}
		}

		/// <summary>Opens the title menu (the right-click one) below More options, right edges lined up (the button and Alt+F).</summary>
		public void OpenMoreMenu() {
			ContextMenu menu = this.GridHeader.ContextMenu;
			UpdateHeaderMenuItems();
			menu.PlacementTarget = this.ButtonHeaderMore;
			menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
			menu.CustomPopupPlacementCallback = (popup, target, offset) => new[] {
				// Below the button, right edges lined up; above it when there is no room below.
				new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(target.Width - popup.Width, target.Height), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal),
				new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(target.Width - popup.Width, -popup.Height), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)
			};
			// Once closed, however it closes, a right-click opens it at the mouse again.
			System.ComponentModel.DependencyPropertyDescriptor isOpen = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ContextMenu.IsOpenProperty, typeof(ContextMenu));
			EventHandler closed = null;
			closed = (s, e) => {
				if (!menu.IsOpen) {
					isOpen.RemoveValueChanged(menu, closed);
					menu.ClearValue(ContextMenu.PlacementTargetProperty);
					menu.ClearValue(ContextMenu.PlacementProperty);
					menu.ClearValue(ContextMenu.CustomPopupPlacementCallbackProperty);
				}
			};
			isOpen.AddValueChanged(menu, closed);
			menu.IsOpen = true;
		}

		/// <summary>Works out again whether the window is docked to a screen side, which decides rounded or square corners.</summary>
		private void RefreshDocked() {
			try {
				(this.DataContext as PanelViewModel)?.RefreshDocked(AppServices.Current.Screens.AllScreens());
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}


		/// <summary>Coming back to the window (e.g. from Explorer) rechecks the shortcut targets for the missing-target icon.</summary>
		protected override void OnActivated(EventArgs e) {
			base.OnActivated(e);
			lastUsed = new WeakReference<PanelView>(this);
			(this.DataContext as PanelViewModel)?.RefreshTargetKinds();
		}

		private static WeakReference<PanelView> lastUsed;

		/// <summary>The panel activated last, while it is still shown; otherwise null.</summary>
		public static PanelView LastUsed {
			get {
				PanelView view = null;
				lastUsed?.TryGetTarget(out view);
				return view != null && view.IsVisible && view.WindowState != WindowState.Minimized ? view : null;
			}
		}

		#region INITIALIZERS
		private void InitializeWindowEvents() {
      this.Loaded += PanelView_Loaded;
      this.StateChanged += PanelView_StateChanged;
      this.PreviewKeyDown += PanelView_PreviewKeyDown;
		}
    private void InitializeControlEvents() {
      // Slow-click rename of the buttons and the title.
      this.slowClick = SlowClicks.Create(SlowClickRename);
      this.PreviewMouseDown += SlowClick_PreviewMouseDown;
      this.PreviewMouseMove += (s, e) => {
        if (e.LeftButton == MouseButtonState.Pressed) {
          Point at = e.GetPosition(this);
          this.slowClick.Move(at.X, at.Y);
        }
      };
      this.PreviewMouseLeftButtonUp += (s, e) => this.slowClick.Release();
      this.Deactivated += (s, e) => this.slowClick.Cancel();
      this.PreviewKeyDown += (s, e) => this.slowClick.Cancel();
      // Header
      this.ContentControlHeader.MouseDoubleClick += ContentControlHeader_MouseDoubleClick;
			this.GridHeader.MouseLeftButtonDown += GridHeader_MouseLeftButtonDown;
      this.GridHeader.ContextMenuOpening += GridHeader_ContextMenuOpening;
      // Header MenuItems.
      this.MenuItemHeaderSettings.Click += (s, e) => ShowSettingsWindow();
      this.MenuItemHeaderChangeColours.Click += (s, e) => ShowChangeColours();
      this.MenuItemHeaderCloneToAllScreens.Click += MenuItemHeaderCloneToAllScreens_Click;
      this.MenuItemHeaderRenamePanel.Click += MenuItemHeaderRenamePanel_Click;
      this.MenuItemHeaderBlurPanel.Click += MenuItemHeaderBlurPanel_Click;
      this.MenuItemHeaderBlurAllPanels.Click += MenuItemHeaderBlurAllPanels_Click;
      this.MenuItemHeaderNewPanel.Click += MenuItemHeaderNewPanel_Click;
			this.MenuItemHeaderDockLeft.Click += MenuItemHeaderDockLeft_Click;
      this.MenuItemHeaderDockRight.Click += MenuItemHeaderDockRight_Click;
      this.MenuItemHeaderKeepOnTop.Click += ButtonHeaderPin_Click;
      this.MenuItemHeaderBringPanels.Click += MenuItemHeaderBringPanels_Click;
      this.MenuItemHeaderBringOtherWindows.Click += MenuItemHeaderBringOtherWindows_Click;
			this.MenuItemHeaderBrowseAppData.Click += MenuItemHeaderBrowseAppData_Click;
			this.MenuItemHeaderRate.Click += MenuItemHeaderRate_Click;
			this.MenuItemHeaderShare.Click += MenuItemHeaderShare_Click;
			this.MenuItemHeaderSupport.Click += MenuItemHeaderSupport_Click;
			this.MenuItemHeaderWhatsNew.Click += MenuItemHeaderWhatsNew_Click;
			this.MenuItemHeaderAbout.Click += MenuItemHeaderAbout_Click;
      this.MenuItemHeaderDeletePanel.Click += MenuItemHeaderDeletePanel_Click;
      this.MenuItemHeaderRestartMdsho.Click += MenuItemHeaderRestartMdsho_Click;
      this.MenuItemHeaderExitMdsho.Click += MenuItemHeaderExitMdsho_Click;
      // Header Controls
      this.ButtonHeaderPin.Click += ButtonHeaderPin_Click;
      this.BorderHeaderRoundedCorners.SizeChanged += (s, e) => ShowPinIfItFits();
      this.ButtonHeaderMore.Click += (s, e) => OpenMoreMenu();
      this.ButtonHeaderDockLeft.Click += ButtonHeaderDockLeft_Click;
      this.ButtonHeaderDockRight.Click += ButtonHeaderDockRight_Click;
      // Body Controls.

		}


    private void GridHeader_ContextMenuOpening(object sender, ContextMenuEventArgs e) {
      this.UpdateHeaderMenuItems();
    }

    /// <summary>Sets the title menu items that depend on the panel: Keep on top is ticked while on; Delete panel is hidden on clones and on the last panel.</summary>
    public void UpdateHeaderMenuItems() {
			PanelViewModel panel = (PanelViewModel)this.DataContext;
			if (panel != null) {
				this.MenuItemHeaderBlurPanel.Header = panel.BlurMenuText;
				this.MenuItemHeaderBlurAllPanels.Header = panel.AppViewModel.BlurAllMenuText;
				this.MenuItemHeaderKeepOnTop.IsChecked = panel.IsTopmost;
				this.MenuItemHeaderKeepOnTop.Icon = panel.IsTopmost ? null // the tick takes its place
					: new TextBlock { Text = panel.Appearance.Icons.PinOff, Style = (Style)FindResource("StyleMenuItemFontIcon") };
				if (panel.IsClone) {
					this.MenuItemHeaderDeletePanel.Visibility = Visibility.Collapsed;
				} else {
					// The last panel can't be deleted.
					this.MenuItemHeaderDeletePanel.Visibility = (panel.AppViewModel.CountPanels() > 1) ? Visibility.Visible : Visibility.Collapsed;
        }
				// Exit MDSHO is always under the separator above Close or Delete, so it always shows.
			}
		}
    #endregion INITIALIZERS


    #region WINDOW EVENTS
    private void PanelView_StateChanged(object sender, EventArgs e) {
			// Prevent window state from other than normal.
			if (this.WindowState != WindowState.Normal) {
				this.WindowState = WindowState.Normal;
			}
		}
		#endregion WINDOW EVENTS


		#region CONTROL EVENTS
		// Header
		// A double-click on the MDSHO icon opens About; on the rest of the title bar it centres the window.
		private void ContentControlHeader_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
			if (e.OriginalSource == this.TextBlockHeaderIcon) {
				OpenAbout();
			} else if (!IsOnPin(e.OriginalSource as DependencyObject)) {
				CenterWindowToItsOwnScreen();
			}
		}
		private void MenuItemHeaderNewPanel_Click(object sender, RoutedEventArgs e) {
			try {
				Common.ScreenInfo screen = WindowLookup.GetScreenFromWindow(this);
				App app = (App)Application.Current;
				app.NewPanel(screen);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		// "This screen" is the screen this panel is on.
		private void MenuItemHeaderBringPanels_Click(object sender, RoutedEventArgs e) {
			App.BringPanelsToThisScreen((this.DataContext as PanelViewModel)?.AppViewModel, WindowLookup.GetScreenFromWindow(this));
		}
		private void MenuItemHeaderBringOtherWindows_Click(object sender, RoutedEventArgs e) {
			App.BringOtherWindows(WindowLookup.GetScreenFromWindow(this));
		}
		private void MenuItemHeaderDeletePanel_Click(object sender, RoutedEventArgs e) {
      try {
				if (AppMessages.ConfirmDeletePanel(this, (this.DataContext as PanelViewModel)?.Appearance?.SolidIcons ?? true)) {
					{
						PanelViewModel panel = (PanelViewModel)this.DataContext;
						if (panel.IsClone) {
							// Just check and make sure we do not delete a window from its clone.
							return;
						}

						// So one thing is for sure that this is not a clone.

						// Delete all clones belonging to this window.
						for (int i = panel.Clones.Count - 1; i >= 0; i--) {
							PanelViewModel clone = panel.Clones[i];
							clone.CloseThisWindow(null);
							// The implementation of clone.CloseThisWindow(null); is at PanelView_Loaded.
						}

						// Delete all shortcuts and this window (one transaction, then view models and files).
						panel.DeletePanelAndShortcuts();
						this.Close();
					}
				}
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		private void MenuItemHeaderBrowseAppData_Click(object sender, RoutedEventArgs e) {
			App.BrowseAppData();
		}
		private void MenuItemHeaderRate_Click(object sender, RoutedEventArgs e) {
			_ = AppServices.Current.StoreActions.RateAsync();
		}
		private void MenuItemHeaderShare_Click(object sender, RoutedEventArgs e) {
			_ = AppServices.Current.StoreActions.ShareAsync();
		}
		private void MenuItemHeaderSupport_Click(object sender, RoutedEventArgs e) {
			_ = AppServices.Current.StoreActions.SupportAsync();
		}
		private void MenuItemHeaderWhatsNew_Click(object sender, RoutedEventArgs e) {
			try {
				this.ShowWhatsNew(((PanelViewModel)this.DataContext).Appearance.Icons);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		private void MenuItemHeaderAbout_Click(object sender, RoutedEventArgs e) {
			OpenAbout();
		}
		private void OpenAbout() {
			try {
				this.ShowAbout(((PanelViewModel)this.DataContext).Appearance.Icons);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		private void MenuItemHeaderRestartMdsho_Click(object sender, RoutedEventArgs e) {
      try {
        this.RestartMdsho();
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
		}
		private void MenuItemHeaderExitMdsho_Click(object sender, RoutedEventArgs e) {
      try {
				App app = (App)Application.Current;
				app.ExitMdsho(silent: false);
      } catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		#endregion CONTROL EVENTS


		#region MOVE & SIZE WINDOW
		private void GridHeader_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
			double left = this.Left, top = this.Top;
			this.DragMove();
			// DragMove returns on the release; a move means a drag, not a click.
			if (this.Left != left || this.Top != top) {
				this.slowClick.Cancel();
			} else {
				this.slowClick.Release();
			}
		}
		private HwndSource hwndSource;
		// The window is saved only when the user lets go of it (WM_EXITSIZEMOVE), not on every pixel of a drag.
		// WM_MOVING. Sent to a window that the user is moving.
		private const int WM_MOVING = 0x0216;
		// WM_SIZING. Sent to a window that the user is resizing.
		private const int WM_SIZING = 0x214;
		// WM_EXITSIZEMOVE. Sent one time to a window, after it has exited the moving or sizing modal loop.
		private const int WM_EXITSIZEMOVE = 0x232;
		//
		private bool windowWasMoved = false;
		private bool windowWasResized = false;
		private void PanelView_Loaded(object sender, RoutedEventArgs e) {
			try {
				if (this.DataContext is PanelViewModel keyedWindow && !keyboardWired) {
					keyboardWired = true;
					this.TreeViewShortcuts.PreviewKeyDown += TreeViewShortcuts_PreviewKeyDown;
				}
				if (this.DataContext is ICloseWindow vm) {
					vm.CloseWindow += () => {
						PanelViewModel panel = (PanelViewModel)(this.DataContext);
						if (panel.IsClone) {
							// Database first, then the parent's Clones (frees the screen), then close.
							panel.DeleteClone();
							this.Close();
            } else if (panel.IsRemovedBySync) {
							// Another PC deleted the panel: the database already has it gone.
							this.Close();
						}
					};
				}
				//
				hwndSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
				hwndSource.AddHook(new HwndSourceHook(WndProc));
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		// WM_SYSCOMMAND with SC_CLOSE: Alt+F4 or the taskbar's "Close window". Close() from code (Delete Window, app exit,
		// shutdown) sends WM_CLOSE directly and never comes through here.
		private const int WM_SYSCOMMAND = 0x0112;
		private const int SC_CLOSE = 0xF060;
		/// <summary>
		/// Alt+F4: on a clone it does exactly what "Close this clone" does (deletes it and frees its screen); on a real window
		/// it is ignored, because a window only goes away through Delete Window or Exit.
		/// </summary>
		private void SystemCloseRequested() {
			try {
				if (this.DataContext is PanelViewModel panel && panel.IsClone) {
					panel.CloseThisWindow(null);
				}
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) {
			if (msg == WM_SYSCOMMAND && ((int)wParam.ToInt64() & 0xFFF0) == SC_CLOSE) {
				handled = true;
				SystemCloseRequested();
				return IntPtr.Zero;
			}
			// Detect moving
			if (msg == WM_MOVING) {
				if (windowWasMoved == false) {
					// indicate that the user is moving and not resizing the window
					windowWasMoved = true;
				}
			}
			// Detect sizing
			if (msg == WM_SIZING) {
				if (windowWasResized == false) {
					// indicate that the user is resizing and not moving the window
					windowWasResized = true;
				}
			}
			// Detect move or size stopped
			if (msg == WM_EXITSIZEMOVE) {
				// check that this is the end of move and not resize operation
				if (windowWasMoved == true) {
					MoveWindowStoped();
					RefreshDocked();
					// set it back to false for the next move
					windowWasMoved = false;
				}
				// check that this is the end of resize and not move operation
				if (windowWasResized == true) {
					SizeWindowStoped();
					RefreshDocked();
					// set it back to false for the next resize
					windowWasResized = false;
				}
			}
			return IntPtr.Zero;
		}
		private void MoveWindowStoped() {
			try {
				// Save.
				PanelViewModel panel = (PanelViewModel)this.DataContext;
				Common.ScreenInfo screen = WindowLookup.GetScreenFromWindow(this);
				string screenDeviceName = screen.DeviceName;
				if (panel.IsClone) {
					DataStore.Clones.UpdateLeftTopScreenDeviceName(panel.ID, panel.Left, panel.Top, screenDeviceName);
				} else {
					DataStore.Panels.UpdateLeftTopScreenDeviceName(panel.ID, panel.Left, panel.Top, screenDeviceName);
				}
				App.RememberPlace(panel);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		private void SizeWindowStoped() {
			try {
				// Save.
				PanelViewModel panel = (PanelViewModel)this.DataContext;
				Common.ScreenInfo screen = WindowLookup.GetScreenFromWindow(this);
				string screenDeviceName = screen.DeviceName;
				if (panel.IsClone) {
					DataStore.Clones.UpdateWidthHeightScreenDeviceName(panel.ID, panel.Width, panel.Height, screenDeviceName);
				} else {
					DataStore.Panels.UpdateWidthHeightScreenDeviceName(panel.ID, panel.Width, panel.Height, screenDeviceName);
				}
				App.RememberPlace(panel);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		#endregion MOVE & SIZE WINDOW


		#region FUNCTIONS
		/// <summary>The gap between a panel and its Settings or Colours window (DIPs), like a note and its Note colours window.</summary>
		public const double DialogGap = 20;

		/// <summary>The modifier keys held now; tests replace it.</summary>
		public static Func<ModifierKeys> KeyboardModifiers = () => Keyboard.Modifiers;

		/// <summary>Shows the Settings or Colours window modally. Tests replace it so no modal window blocks them.</summary>
		public static Func<Window, bool?> ShowSettingsDialog = w => ModalClickFeedback.ShowDialog(w);

		/// <summary>The Settings window while it is open, else null (the tray's Settings... brings it to the front).</summary>
		public static Window OpenSettings { get; private set; }

		/// <summary>Settings for this panel, on one page when given (the sync dot opens Sync). An open Settings comes to the front instead.</summary>
		public void ShowSettingsWindow(string page = null) {
			if (OpenSettings != null) {
				OpenSettings.Activate();
				return;
			}
			ShowDialogBesideThis(panel => {
				SettingsWindow settings = new SettingsWindow(panel);
				if (page != null) {
					settings.ShowPage(page);
				}
				OpenSettings = settings;
				settings.Closed += (s, e) => { if (OpenSettings == settings) { OpenSettings = null; } };
				return settings;
			});
		}

		private void ShowChangeColours() {
			ShowDialogBesideThis(panel => new ColorsWindow(panel));
		}

		// Opens the dialog beside this panel, DialogGap away: on its right when there is room, otherwise on its left.
		private void ShowDialogBesideThis(Func<PanelViewModel, Window> create) {
			try {
				Window dialog = create((PanelViewModel)this.DataContext);
				DialogPlacement.BesideWindow(dialog, this, DialogGap);
				try {
					ShowSettingsDialog(dialog);
				} finally {
					// Modal: once it returns the window is done with, even when a test's seam left it open.
					if (OpenSettings == dialog) {
						OpenSettings = null;
					}
				}
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		private void CenterWindowToItsOwnScreen() {
			PanelViewModel panel = (PanelViewModel)this.DataContext;
			Common.ScreenInfo screen = WindowLookup.GetScreenFromWindow(this);
			Common.ScreenPoint center = Common.ScreenGeometry.CenterNewWindow(screen);
			int centerLeft = (int)center.X;
			int centerTop = (int)center.Y;
			int centerWidth = Common.AppConstants.InitialPanelWidth;
			int centerHeight = Common.AppConstants.InitialPanelHeight;

			if (panel.Left == (long)centerLeft && panel.Top == (long)centerTop && panel.Width == (long)centerWidth && panel.Height == (long)centerHeight) {
				// Do nothing.
      } else {
				// Center Window
				panel.Left = (long)centerLeft;
				panel.Top = (long)centerTop;
				panel.Width = (long)centerWidth;
				panel.Height = (long)centerHeight;
      }

			// Save to Database.
			if (panel.IsClone) {
				DataStore.Clones.UpdateLeftTopWidthHeight(panel.ID, panel.Left, panel.Top, panel.Width, panel.Height);
			} else {
				DataStore.Panels.UpdateLeftTopWidthHeight(panel.ID, panel.Left, panel.Top, panel.Width, panel.Height);
      }
			RefreshDocked();
			App.RememberPlace(panel);
		}
		#endregion FUNCTIONS


		#region CLONE THIS WINDOW TO OTHER SCREENS
		private void MenuItemHeaderCloneToAllScreens_Click(object sender, RoutedEventArgs e) {
      try {
				CloneToAllScreens();
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		private void CloneToAllScreens() {
			PanelViewModel panel = (PanelViewModel)(this.DataContext);
			// If invoked from a clone, clone the original window instead.
			if (panel.IsClone) {
				panel = panel.ParentPanel;
				if (panel == null) {
					return;
				}
			}

			// Screens that already show the original window or one of its clones.
			HashSet<string> occupiedScreenDeviceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			occupiedScreenDeviceNames.Add(GetScreenDeviceNameOfWindow(panel));
			foreach (PanelViewModel existingClone in panel.Clones) {
				occupiedScreenDeviceNames.Add(GetScreenDeviceNameOfWindow(existingClone));
			}

			// Loop through all available screens and clone only to the free ones.
			List<PanelViewModel> newClones = new List<PanelViewModel>();
			foreach (Common.ScreenInfo screen in AppServices.Current.Screens.AllScreens()) {
				string screenDeviceName = screen.DeviceName;
				if (occupiedScreenDeviceNames.Contains(screenDeviceName)) {
					continue;
				}
				// Position the new window clone at the center of the screen
				Common.ScreenPoint cloneCenter = Common.ScreenGeometry.CenterNewWindow(screen);
				int left = (int)cloneCenter.X;
				int top = (int)cloneCenter.Y;
				int countBefore = panel.Clones.Count;
				panel.ClonePanel(screenDeviceName, left, top);
				for (int i = countBefore; i < panel.Clones.Count; i++) {
					newClones.Add(panel.Clones[i]);
				}
				occupiedScreenDeviceNames.Add(screenDeviceName);
			}

			// Create windows only for the clones created in this call.
			foreach (PanelViewModel clone in newClones) {
				PanelView windowView = new PanelView(clone);
				windowView.Show();
				App.RememberPlace(clone);
			}
		}
		private static string GetScreenDeviceNameOfWindow(PanelViewModel panel) {
			// Prefer the screen the open window is actually on, fall back to the saved screen.
			Common.ScreenInfo screen = WindowLookup.GetScreenFromViewModel(panel);
			if (screen != null) {
				return screen.DeviceName;
			}
			return panel.ScreenDeviceName ?? string.Empty;
		}
		#endregion CLONE THIS WINDOW TO OTHER SCREENS


		#region RENAME WINDOW TITLE
		private void MenuItemHeaderRenamePanel_Click(object sender, RoutedEventArgs e) {
			try {
				((PanelViewModel)this.DataContext).BeginEditTitle();
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		#endregion RENAME WINDOW TITLE


		#region BLUR NAMES
		private void MenuItemHeaderBlurPanel_Click(object sender, RoutedEventArgs e) {
			try {
				PanelViewModel panel = (PanelViewModel)this.DataContext;
				panel.SetNameBlurred(!panel.IsNameBlurred);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		private void MenuItemHeaderBlurAllPanels_Click(object sender, RoutedEventArgs e) {
			try {
				AppViewModel app = ((PanelViewModel)this.DataContext).AppViewModel;
				app.SetAllPanelsBlurred(!app.AreAllPanelsBlurred);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		#endregion BLUR NAMES


		#region KEYBOARD SHORTCUTS
		private bool keyboardWired;
		private void TreeViewShortcuts_PreviewKeyDown(object sender, KeyEventArgs e) {
			try {
				// Ignore while typing in any TextBox (rename etc.): it handles its own Enter/Esc.
				bool isEditing = Keyboard.FocusedElement is TextBox;
				ShortcutViewModel selected = this.TreeViewShortcuts.SelectedItem as ShortcutViewModel;
				if (this.DataContext is PanelViewModel panel && panel.HandleKey(KeyInput.ToShortcutKey(e.Key), KeyInput.ToShortcutModifiers(Keyboard.Modifiers), selected, isEditing)) {
					e.Handled = true;
				}
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		/// <summary>Alt+F opens the title menu. Esc sends the panels back after "Bring panels to front"; while typing, Esc stays with the edit box.</summary>
		private void PanelView_PreviewKeyDown(object sender, KeyEventArgs e) {
			if (e.Key == Key.System && e.SystemKey == Key.F && KeyboardModifiers() == ModifierKeys.Alt) {
				// Alt+F opens the title menu, as on the note title bar.
				e.Handled = true;
				OpenMoreMenu();
				return;
			}
			if (e.Key != Key.Escape) {
				return;
			}
			try {
				bool isEditing = Keyboard.FocusedElement is TextBox || (this.DataContext as PanelViewModel)?.IsEditingTitle == true;
				if (AppServices.Current.PanelsToFront?.HandleEscape(isEditing) == true) {
					e.Handled = true;
				}
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}

		/// <summary>Focuses the selected button, or the first one.</summary>
		public void FocusButtons() {
			TreeView tree = this.TreeViewShortcuts;
			TreeViewItem item = (tree.SelectedItem != null ? FindContainer(tree, tree.SelectedItem) : null)
				?? (tree.Items.Count > 0 ? tree.ItemContainerGenerator.ContainerFromIndex(0) as TreeViewItem : null);
			if (item == null || !item.Focus()) {
				tree.Focus();
			}
		}

		// The item's container, at any depth in the open groups.
		private static TreeViewItem FindContainer(ItemsControl parent, object item) {
			if (parent.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem direct) {
				return direct;
			}
			foreach (object child in parent.Items) {
				if (parent.ItemContainerGenerator.ContainerFromItem(child) is TreeViewItem childContainer && childContainer.IsExpanded) {
					TreeViewItem found = FindContainer(childContainer, item);
					if (found != null) {
						return found;
					}
				}
			}
			return null;
		}
		#endregion KEYBOARD SHORTCUTS


    #region SLOW-CLICK RENAME
		private Common.SlowClickRename slowClick;

		// Like Explorer: a click, then another slow click on the same selected button, or on the title text, renames it.
		// Off for buttons when the panel opens them with a single click.
		private void SlowClick_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
			if (e.ChangedButton != MouseButton.Left) {
				this.slowClick.Cancel();
				return;
			}
			PanelViewModel window = this.DataContext as PanelViewModel;
			Point at = e.GetPosition(this);
			object target = null;
			bool canRename = false;
			for (DependencyObject d = e.OriginalSource as DependencyObject; d != null; d = GetParent(d)) {
				if (d is Button button && button.Name == "ButtonShortcut" && button.DataContext is ShortcutViewModel shortcut) {
					// A button of a panel no longer in the app (a stale view) has no owning panel: nothing to rename.
					if (shortcut.OwningPanel is PanelViewModel owning && !owning.Appearance.SingleClickToOpen) {
						target = shortcut;
						canRename = MayRenameByClicks(shortcut);
					}
					break;
				}
				if (d == this.EditableTextBlockHeaderTitle) {
					if (window != null && MayRenameByClicks(window) && IsOnTitleText(e)) {
						target = window;
						canRename = true;
					}
					break;
				}
			}
			if (target == null) {
				this.slowClick.Cancel();
			} else {
				this.slowClick.Press(target, at.X, at.Y, canRename);
			}
		}

		// Never a blurred name: the edit box would show it. F2 and Rename in the menu still open it.
		private static bool MayRenameByClicks(object target) => target switch {
			ShortcutViewModel shortcut => shortcut.IsSelected && !shortcut.IsEditing && !shortcut.IsNameBlurred,
			PanelViewModel panel => !panel.IsEditingTitle && !panel.IsNameBlurred,
			_ => false
		};

		// The title box spans its column; only a click on the text itself counts.
		private bool IsOnTitleText(MouseButtonEventArgs e) {
			if (this.EditableTextBlockHeaderTitle.Template?.FindName("PART_Display", this.EditableTextBlockHeaderTitle) is not TextBlock text) {
				return false;
			}
			Point at = e.GetPosition(text);
			return at.X >= 0 && at.X <= text.DesiredSize.Width && at.Y >= 0 && at.Y <= text.ActualHeight;
		}

		private static DependencyObject GetParent(DependencyObject d) {
			return d is System.Windows.Media.Visual || d is System.Windows.Media.Media3D.Visual3D
				? System.Windows.Media.VisualTreeHelper.GetParent(d)
				: LogicalTreeHelper.GetParent(d);
		}

		private void SlowClickRename(object target) {
			try {
				if (!this.IsActive) { return; }
				if (target is ShortcutViewModel shortcut) {
					if (MayRenameByClicks(shortcut) && !shortcut.OwningPanel.Appearance.SingleClickToOpen) {
						shortcut.RenameCommand.Execute(null);
					}
				} else if (target is PanelViewModel window && MayRenameByClicks(window)) {
					window.BeginEditTitle();
				}
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		#endregion SLOW-CLICK RENAME


    #region SCROLL INTO VIEW
		private bool bringingIntoView;

		// A click focuses a button, which asks to be scrolled into view, and a long name scrolls the panel sideways.
		// Scroll only up or down: the sideways scroll stays where it is.
		private void TreeViewItem_RequestBringIntoView(object sender, RequestBringIntoViewEventArgs e) {
			if (this.bringingIntoView || e.TargetObject is not FrameworkElement target) { return; }
			ScrollContentPresenter viewport = FindDescendant<ScrollContentPresenter>(this.TreeViewShortcuts);
			if (viewport == null || !target.IsDescendantOf(viewport)) { return; }
			e.Handled = true;
			Rect rect = e.TargetRect.IsEmpty ? new Rect(target.RenderSize) : e.TargetRect;
			// A zero-width rectangle at the left edge of the view needs no sideways scroll.
			double left = viewport.TranslatePoint(new Point(0, 0), target).X;
			this.bringingIntoView = true;
			try {
				target.BringIntoView(new Rect(left, rect.Y, 0, rect.Height));
			} finally {
				this.bringingIntoView = false;
			}
		}

		private static T FindDescendant<T>(DependencyObject parent) where T : DependencyObject {
			for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++) {
				DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
				if (child is T match) { return match; }
				T found = FindDescendant<T>(child);
				if (found != null) { return found; }
			}
			return null;
		}
		#endregion SCROLL INTO VIEW


    #region RUN SHORTCUT
		private void ButtonShortcut_Click(object sender, RoutedEventArgs e) {
			try {
				ShortcutViewModel shortcut = (ShortcutViewModel)((Button)sender).DataContext;
				shortcut.IsSelected = true;
				bool singleClick = shortcut.OwningPanel.Appearance.SingleClickToOpen;
				shortcut.Click(singleClick);
				if (!singleClick) {
					e.Handled = true;
				}
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		private void ButtonShortcut_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
			try {
				ShortcutViewModel shortcut = (ShortcutViewModel)((Button)sender).DataContext;
				shortcut.IsSelected = true;
				bool singleClick = shortcut.OwningPanel.Appearance.SingleClickToOpen;
				shortcut.DoubleClick(singleClick);
				if (singleClick) {
					e.Handled = true;
				}
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		#endregion RUN SHORTCUT


		#region KEEP ON TOP
		// Keep on top (the pin button and the title menu): each panel and clone has its own pin, remembered in its row.
		private void ButtonHeaderPin_Click(object sender, RoutedEventArgs e) {
			try {
				PanelViewModel panel = (PanelViewModel)this.DataContext;
				panel.SetTopmost(!panel.IsTopmost);
				SetPinned(panel.IsTopmost);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		/// <summary>Puts the panel on top of other apps, or back among them. Its open notes keep their own pins.</summary>
		private void SetPinned(bool pinned) {
			if (pinned) {
				PinnedPanels.ReleaseNotes(this);
			}
			this.Topmost = pinned;
		}
		// The pin goes first when the title bar has no room for every button.
		private void ShowPinIfItFits() {
			double needed = this.TextBlockHeaderIcon.ActualWidth + 2; // 2: the border
			foreach (Button button in new[] { this.ButtonHeaderPin, this.ButtonHeaderDockLeft, this.ButtonHeaderDockRight, this.ButtonHeaderMore, this.ButtonHeaderCloseClone }) {
				if (button == this.ButtonHeaderPin || button.Visibility == Visibility.Visible) {
					needed += button.Width;
				}
			}
			this.ButtonHeaderPin.Visibility = this.BorderHeaderRoundedCorners.ActualWidth >= needed ? Visibility.Visible : Visibility.Collapsed;
		}
		private bool IsOnPin(DependencyObject d) {
			for (; d != null; d = GetParent(d)) {
				if (d == this.ButtonHeaderPin) {
					return true;
				}
			}
			return false;
		}
		#endregion KEEP ON TOP


		#region DOCK WINDOW
		// Dock Window Left
		private void MenuItemHeaderDockLeft_Click(object sender, RoutedEventArgs e) {
			DockLeft();
		}
		private void ButtonHeaderDockLeft_Click(object sender, RoutedEventArgs e) {
			DockLeft();
		}
		// Dock Window Right
		private void MenuItemHeaderDockRight_Click(object sender, RoutedEventArgs e) {
			DockRight();
		}
		private void ButtonHeaderDockRight_Click(object sender, RoutedEventArgs e) {
			DockRight();
		}
		private void DockLeft() {
			try {
				PanelViewModel panel = (PanelViewModel)(this.DataContext);
				Common.ScreenInfo screen = WindowLookup.GetScreenFromWindow(this);
				Common.ScreenRect dock = Common.ScreenGeometry.DockLeft(screen, panel.Width);
				panel.ApplyDock((long)dock.Left, (long)dock.Top, (long)dock.Height); // saves geometry, corners turn square
				App.RememberPlace(panel);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		private void DockRight() {
			try {
				PanelViewModel panel = (PanelViewModel)(this.DataContext);
				Common.ScreenInfo screen = WindowLookup.GetScreenFromWindow(this);
				Common.ScreenRect dock = Common.ScreenGeometry.DockRight(screen, panel.Width);
				panel.ApplyDock((long)dock.Left, (long)dock.Top, (long)dock.Height); // saves geometry, corners turn square
				App.RememberPlace(panel);
			} catch (Exception ex) {
				ErrorDialog.ShowDialog(ex);
			}
		}
		#endregion DOCK WINDOW


	}

}