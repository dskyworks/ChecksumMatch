using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ChecksumMatch.Localization;
using ChecksumMatch.Shell;
using ChecksumMatch.Theming;

namespace ChecksumMatch
{
    public partial class MainWindow : Window
    {
        private enum MessageKind
        {
            Success,
            Error
        }

        private const double PopupMenuWidth = 180.0;
        private const double PopupHorizontalMargin = 10.0;
        private const double ContextHighlightMinIntervalSeconds = 1.0;

        private static readonly SolidColorBrush ContextCheckTileBrush =
            new SolidColorBrush(Color.FromArgb(0x1F, 0x34, 0xD3, 0x99));
        private static readonly SolidColorBrush ContextCrossTileBrush =
            new SolidColorBrush(Color.FromArgb(0x26, 0xF8, 0x71, 0x71));
        private static readonly SolidColorBrush ContextLinkBrush =
            new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC));

        private bool _busy;
        private bool _optionsPending;
        private bool _tabDragPending;
        private bool _tabDragInProgress;
        private Point _tabDragStartPoint;
        private double _tabDragStartOffset;
        private bool _contextHighlightInProgress;
        private bool _menuOptionActivatedByKeyboard;
        private string _contextFeatureStateKey;
        private DateTime _lastContextHighlightUtc = DateTime.MinValue;
        private bool _suppressOptionEvents = true;
        private bool _hasMessage;
        private MessageKind _messageKind = MessageKind.Success;
        private Func<string> _messageTextFactory;
        private DispatcherTimer _messageAutoHideTimer;
        private int _messageAnimationVersion;
        private DispatcherTimer _copyToastTimer;

        public MainWindow() : this(null)
        {
        }

        public MainWindow(string initialPath)
        {
            InitializeComponent();
            AddHandler(UIElement.MouseUpEvent, new MouseButtonEventHandler(Window_MouseButtonHandler), true);
            AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler(Window_PreviewMouseDown), true);
            PreviewKeyDown += Window_PreviewKeyDown;
            HomePage.Initialize(initialPath);
            Closed += MainWindow_Closed;
            Deactivated += Window_Deactivated;
            LanguageManager.LanguageChanged += LanguageManager_LanguageChanged;
            ThemeManager.ThemeChanged += ThemeManager_ThemeChanged;
            UpdateVersionText();
            UpdateContextMenuHint();
            UpdateContextFeatureUi();
            UpdateLanguageMenuState();
            UpdateThemeButton();
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                ClearKeyboardFocus();
            }
        }

        private void Window_PreviewDragEnter(object sender, DragEventArgs e)
        {
            EnsureHomeTabForFileDrop(e);
            HomePage.HandleWindowDragOver(e);
        }

        private void Window_PreviewDragOver(object sender, DragEventArgs e)
        {
            EnsureHomeTabForFileDrop(e);
            HomePage.HandleWindowDragOver(e);
        }

        private void Window_PreviewDragLeave(object sender, DragEventArgs e)
        {
            HomePage.HandleWindowDragLeave();
        }

        private void Window_PreviewDrop(object sender, DragEventArgs e)
        {
            EnsureHomeTabForFileDrop(e);
            HomePage.HandleWindowDrop(e);
        }

        private void EnsureHomeTabForFileDrop(DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop) &&
                HomeTab != null && HomeTab.IsChecked != true)
            {
                HomeTab.IsChecked = true;
            }
        }

        private void Window_MouseButtonHandler(object sender, MouseButtonEventArgs e)
        {
            if (IsInsideTextInput(e.OriginalSource as DependencyObject))
            {
                return;
            }
            ClearKeyboardFocus();
        }

        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            DependencyObject source = e.OriginalSource as DependencyObject;
            if (IsInsideElement(source, LanguageSelectButton) ||
                IsInsideElement(source, ThemeSelectButton))
            {
                return;
            }
            if (IsInsideElement(source, LanguageMenuPopup.Child as DependencyObject) ||
                IsInsideElement(source, ThemeMenuPopup.Child as DependencyObject))
            {
                return;
            }
            CloseOptionMenus();
        }

        private void CloseOptionMenus()
        {
            if (LanguageMenuPopup != null)
            {
                LanguageMenuPopup.IsOpen = false;
            }
            if (ThemeMenuPopup != null)
            {
                ThemeMenuPopup.IsOpen = false;
            }
        }

        private static double GetPopupHorizontalOffset(FrameworkElement target)
        {
            double targetWidth = target != null ? target.ActualWidth : PopupMenuWidth;
            return targetWidth - PopupMenuWidth - PopupHorizontalMargin;
        }

        private static DependencyObject GetParentElement(DependencyObject element)
        {
            Visual visual = element as Visual;
            if (visual != null)
            {
                DependencyObject visualParent = VisualTreeHelper.GetParent(visual);
                if (visualParent != null)
                {
                    return visualParent;
                }
            }
            return LogicalTreeHelper.GetParent(element);
        }

        private static bool IsInsideElement(DependencyObject element, DependencyObject ancestor)
        {
            if (ancestor == null)
            {
                return false;
            }
            while (element != null)
            {
                if (ReferenceEquals(element, ancestor))
                {
                    return true;
                }
                element = GetParentElement(element);
            }
            return false;
        }

        private static bool IsInsideTextInput(DependencyObject element)
        {
            while (element != null)
            {
                if (element is TextBoxBase)
                {
                    return true;
                }
                element = GetParentElement(element);
            }
            return false;
        }

        private static void ClearKeyboardFocus()
        {
            if (Keyboard.FocusedElement != null)
            {
                Keyboard.ClearFocus();
            }
        }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            WindowHelpers.ApplyRoundedCorners(this);
            ThemeManager.ObserveWindow(this);
        }

        private void Theme_Click(object sender, RoutedEventArgs e)
        {
            if (ThemeMenuPopup.IsOpen)
            {
                ThemeMenuPopup.IsOpen = false;
                return;
            }
            OpenThemeMenu();
        }

        private void ThemeSelectButton_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Down || key == Key.Up || key == Key.F4)
            {
                e.Handled = true;
                OpenThemeMenu();
            }
        }

        private void OpenThemeMenu()
        {
            LanguageMenuPopup.IsOpen = false;
            UpdateThemeMenuState();
            ThemeMenuPopup.PlacementTarget = ThemeSelectButton;
            ThemeMenuPopup.HorizontalOffset = GetPopupHorizontalOffset(ThemeSelectButton);
            ThemeMenuPopup.IsOpen = true;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!ThemeMenuPopup.IsOpen)
                {
                    return;
                }
                RadioButton target = ThemeOptionSystem;
                if (ThemeManager.Mode == ThemeMode.Light)
                {
                    target = ThemeOptionLight;
                }
                else if (ThemeManager.Mode == ThemeMode.Dark)
                {
                    target = ThemeOptionDark;
                }
                target.Focus();
            }), DispatcherPriority.Input);
        }

        private void ThemeMenu_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            HandleMenuPreviewKeyDown(e,
                new[] { ThemeOptionSystem, ThemeOptionLight, ThemeOptionDark },
                ThemeMenuPopup,
                ThemeSelectButton);
        }

        private void UpdateThemeMenuState()
        {
            ThemeOptionSystem.IsChecked = ThemeManager.Mode == ThemeMode.System;
            ThemeOptionLight.IsChecked = ThemeManager.Mode == ThemeMode.Light;
            ThemeOptionDark.IsChecked = ThemeManager.Mode == ThemeMode.Dark;
        }

        private void ThemeOption_Click(object sender, RoutedEventArgs e)
        {
            FrameworkElement element = sender as FrameworkElement;
            string tag = element != null ? element.Tag as string : null;
            ThemeMode mode = ThemeMode.System;
            if (string.Equals(tag, "light", StringComparison.OrdinalIgnoreCase))
            {
                mode = ThemeMode.Light;
            }
            else if (string.Equals(tag, "dark", StringComparison.OrdinalIgnoreCase))
            {
                mode = ThemeMode.Dark;
            }

            bool byKeyboard = _menuOptionActivatedByKeyboard;
            _menuOptionActivatedByKeyboard = false;
            ThemeMenuPopup.IsOpen = false;
            if (byKeyboard)
            {
                ThemeSelectButton.Focus();
            }
            else
            {
                ClearKeyboardFocus();
            }
            ThemeManager.SetMode(mode);
        }

        private void ThemeManager_ThemeChanged(object sender, EventArgs e)
        {
            UpdateThemeButton();
            if (HomePage != null)
            {
                HomePage.RefreshThemeState();
            }
        }

        private void LanguageButton_Click(object sender, RoutedEventArgs e)
        {
            if (LanguageMenuPopup.IsOpen)
            {
                LanguageMenuPopup.IsOpen = false;
                return;
            }
            OpenLanguageMenu();
        }

        private void LanguageSelectButton_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Down || key == Key.Up || key == Key.F4)
            {
                e.Handled = true;
                OpenLanguageMenu();
            }
        }

        private void OpenLanguageMenu()
        {
            ThemeMenuPopup.IsOpen = false;
            UpdateLanguageMenuState();
            LanguageMenuPopup.PlacementTarget = LanguageSelectButton;
            LanguageMenuPopup.HorizontalOffset = GetPopupHorizontalOffset(LanguageSelectButton);
            LanguageMenuPopup.IsOpen = true;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!LanguageMenuPopup.IsOpen)
                {
                    return;
                }
                RadioButton target = LanguageManager.Current == AppLanguage.Russian
                    ? LanguageOptionRussian
                    : LanguageOptionEnglish;
                target.Focus();
            }), DispatcherPriority.Input);
        }

        private void LanguageMenu_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            HandleMenuPreviewKeyDown(e,
                new[] { LanguageOptionRussian, LanguageOptionEnglish },
                LanguageMenuPopup,
                LanguageSelectButton);
        }

        private void HandleMenuPreviewKeyDown(KeyEventArgs e, RadioButton[] options, Popup popup, Button owner)
        {
            if (options == null || options.Length == 0)
            {
                return;
            }

            int focusedIndex = -1;
            for (int i = 0; i < options.Length; i++)
            {
                if (options[i].IsKeyboardFocused)
                {
                    focusedIndex = i;
                    break;
                }
            }

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            switch (key)
            {
                case Key.Down:
                case Key.Right:
                    MoveMenuFocus(options, focusedIndex, 1);
                    e.Handled = true;
                    break;
                case Key.Up:
                case Key.Left:
                    MoveMenuFocus(options, focusedIndex, -1);
                    e.Handled = true;
                    break;
                case Key.Home:
                    options[0].Focus();
                    e.Handled = true;
                    break;
                case Key.End:
                    options[options.Length - 1].Focus();
                    e.Handled = true;
                    break;
                case Key.Enter:
                case Key.Space:
                    if (focusedIndex >= 0)
                    {
                        e.Handled = true;
                        RadioButton option = options[focusedIndex];
                        _menuOptionActivatedByKeyboard = true;
                        try
                        {
                            option.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        }
                        finally
                        {
                            _menuOptionActivatedByKeyboard = false;
                        }
                    }
                    break;
                case Key.Escape:
                    e.Handled = true;
                    popup.IsOpen = false;
                    ClearKeyboardFocus();
                    break;
                case Key.Tab:
                    e.Handled = true;
                    popup.IsOpen = false;
                    owner.Focus();
                    bool shiftTab = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
                    owner.MoveFocus(new TraversalRequest(
                        shiftTab ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next));
                    break;
            }
        }

        private static void MoveMenuFocus(RadioButton[] options, int focusedIndex, int delta)
        {
            int count = options.Length;
            int next = focusedIndex < 0
                ? (delta > 0 ? 0 : count - 1)
                : (focusedIndex + delta + count) % count;
            options[next].Focus();
        }

        private void LanguageOption_Click(object sender, RoutedEventArgs e)
        {
            FrameworkElement element = sender as FrameworkElement;
            string tag = element != null ? element.Tag as string : null;
            AppLanguage language = string.Equals(tag, "en", StringComparison.OrdinalIgnoreCase)
                ? AppLanguage.English
                : AppLanguage.Russian;

            bool byKeyboard = _menuOptionActivatedByKeyboard;
            _menuOptionActivatedByKeyboard = false;
            LanguageMenuPopup.IsOpen = false;
            if (byKeyboard)
            {
                LanguageSelectButton.Focus();
            }
            else
            {
                ClearKeyboardFocus();
            }

            if (language == LanguageManager.Current)
            {
                UpdateLanguageMenuState();
                return;
            }

            LanguageManager.Set(language);
        }

        private static string GetLanguageLabel(AppLanguage language)
        {
            return language == AppLanguage.Russian ? "Русский" : "English";
        }

        private void UpdateLanguageMenuState()
        {
            if (LanguageSelectButton == null || LanguageValueText == null ||
                LanguageOptionRussian == null || LanguageOptionEnglish == null)
            {
                return;
            }

            bool russian = LanguageManager.Current == AppLanguage.Russian;
            string label = GetLanguageLabel(LanguageManager.Current);
            LanguageValueText.Text = label;
            LanguageOptionRussian.IsChecked = russian;
            LanguageOptionEnglish.IsChecked = !russian;

            System.Windows.Automation.AutomationProperties.SetName(
                LanguageSelectButton, label + LanguageManager.Get("Language_AutomationSuffix"));
        }

        private void UpdateThemeButton()
        {
            if (ThemeSelectButton == null || ThemeValueText == null)
            {
                return;
            }

            string value;
            string label;

            switch (ThemeManager.Mode)
            {
                case ThemeMode.Light:
                    value = LanguageManager.Get("Theme_OptionLight");
                    label = LanguageManager.Get("Theme_LabelLight");
                    break;
                case ThemeMode.Dark:
                    value = LanguageManager.Get("Theme_OptionDark");
                    label = LanguageManager.Get("Theme_LabelDark");
                    break;
                default:
                    value = LanguageManager.Get("Theme_OptionSystem");
                    label = LanguageManager.Get("Theme_LabelSystem");
                    break;
            }

            ThemeValueText.Text = value;
            System.Windows.Automation.AutomationProperties.SetName(
                ThemeSelectButton, label + LanguageManager.Get("Theme_AutomationSuffix"));
        }

        private void UpdateVersionText()
        {
            if (VersionText != null)
            {
                VersionText.Text = LanguageManager.Format("Main_VersionFormat", AppInfo.Version);
            }
        }

        private void UpdateContextMenuHint()
        {
            if (ContextMenuHint == null)
            {
                return;
            }

            string quoted = ShellRegistration.GetQuotedContextMenuLabel();
            ContextMenuHint.Text = LanguageManager.Format("Main_ContextHintClassic", quoted);
        }

        private void UpdateContextFeatureUi()
        {
            if (ContextFeatureText == null || ContextFeatureIconTile == null ||
                ContextFeatureCheckPath == null || ContextFeatureCrossPath == null)
            {
                return;
            }

            bool enabled = ContextMenuCheckBox == null || ContextMenuCheckBox.IsChecked == true;
            string stateKey = LanguageManager.Current.ToString() + (enabled ? "|on" : "|off");
            if (string.Equals(_contextFeatureStateKey, stateKey, StringComparison.Ordinal))
            {
                return;
            }
            _contextFeatureStateKey = stateKey;

            ContextFeatureText.Inlines.Clear();
            ContextFeatureText.Inlines.Add(new Run(LanguageManager.Get("Main_FeatureContextCheck")));
            if (!enabled)
            {
                ContextFeatureText.Inlines.Add(new Run(" (" + LanguageManager.Get("Main_FeatureContextDisabledBefore")));
                Hyperlink link = new Hyperlink(new Run(LanguageManager.Get("Main_FeatureContextDisabledLink")));
                link.Foreground = ContextLinkBrush;
                link.TextDecorations = TextDecorations.Underline;
                link.Cursor = Cursors.Hand;
                link.Click += ContextFeatureSettingsLink_Click;
                ContextFeatureText.Inlines.Add(link);
                ContextFeatureText.Inlines.Add(new Run(LanguageManager.Get("Main_FeatureContextDisabledAfter")));
            }

            ContextFeatureCheckPath.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            ContextFeatureCrossPath.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
            ContextFeatureIconTile.Background = enabled ? ContextCheckTileBrush : ContextCrossTileBrush;
        }

        private void ContextFeatureSettingsLink_Click(object sender, RoutedEventArgs e)
        {
            if (SettingsTab != null)
            {
                SettingsTab.IsChecked = true;
            }
            HighlightContextMenuCard();
        }

        private void HighlightContextMenuCard()
        {
            if (ContextMenuHighlightBorder == null || SettingsTab == null || SettingsTab.IsChecked != true)
            {
                return;
            }

            DateTime now = DateTime.UtcNow;
            if (_contextHighlightInProgress ||
                (now - _lastContextHighlightUtc).TotalSeconds < ContextHighlightMinIntervalSeconds)
            {
                return;
            }

            _lastContextHighlightUtc = now;
            _contextHighlightInProgress = true;
            ContextMenuHighlightBorder.BeginAnimation(UIElement.OpacityProperty, null);
            ContextMenuHighlightBorder.Opacity = 0;

            DoubleAnimationUsingKeyFrames animation = new DoubleAnimationUsingKeyFrames();
            animation.Duration = new Duration(TimeSpan.FromSeconds(2.5));
            animation.FillBehavior = FillBehavior.Stop;
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            EasingDoubleKeyFrame fadeIn = new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.5)));
            fadeIn.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            animation.KeyFrames.Add(fadeIn);
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.5))));
            EasingDoubleKeyFrame fadeOut = new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.5)));
            fadeOut.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut };
            animation.KeyFrames.Add(fadeOut);
            animation.Completed += delegate
            {
                ContextMenuHighlightBorder.BeginAnimation(UIElement.OpacityProperty, null);
                ContextMenuHighlightBorder.Opacity = 0;
                _contextHighlightInProgress = false;
            };
            ContextMenuHighlightBorder.BeginAnimation(UIElement.OpacityProperty, animation);
        }

        private void LanguageManager_LanguageChanged(object sender, EventArgs e)
        {
            UpdateLanguageMenuState();
            UpdateThemeButton();
            UpdateVersionText();
            UpdatePageTitle(HomeTab == null || HomeTab.IsChecked == true);
            UpdateContextMenuHint();
            UpdateContextFeatureUi();
            RefreshMessage();
            HomePage.RefreshLanguageState();
        }

        private void UpdatePageTitle(bool showHome)
        {
            if (PageTitle == null)
            {
                return;
            }

            PageTitle.Text = LanguageManager.Get(showHome ? "Main_TabHome" : "Main_TabSettings");
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            CloseOptionMenus();
            IInputElement focused = Keyboard.FocusedElement;
            DependencyObject focusedElement = focused as DependencyObject;
            if (focusedElement != null)
            {
                DependencyObject scope = FocusManager.GetFocusScope(focusedElement);
                if (scope != null)
                {
                    FocusManager.SetFocusedElement(scope, null);
                }
            }

            if (FocusManager.GetFocusedElement(this) != null)
            {
                FocusManager.SetFocusedElement(this, null);
            }

            ClearKeyboardFocus();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyWindowConstraints();
            UpdateVersionText();
            UpdateContextMenuHint();
            HideMessage();
            ShellIntegration.EnsureSingleSelectionModel();
            _suppressOptionEvents = true;
            SyncOptionsFromSystem();
            _suppressOptionEvents = false;
            UpdateThemeButton();
            UpdateLanguageMenuState();
        }

        private void Option_Changed(object sender, RoutedEventArgs e)
        {
            if (_suppressOptionEvents)
            {
                return;
            }

            UpdateContextFeatureUi();
            if (_busy)
            {
                _optionsPending = true;
                return;
            }
            ApplyOptionsAsync();
        }

        private void SyncOptionsFromSystem()
        {
            bool previousSuppress = _suppressOptionEvents;
            _suppressOptionEvents = true;
            try
            {
                ContextMenuCheckBox.IsChecked = ShellIntegration.IsContextMenuActive;
                DesktopShortcutCheckBox.IsChecked = ShellIntegration.IsDesktopShortcutActive;
                StartMenuShortcutCheckBox.IsChecked = ShellIntegration.IsStartMenuShortcutActive;
            }
            finally
            {
                _suppressOptionEvents = previousSuppress;
            }

            UpdateContextFeatureUi();
        }

        private void ApplyWindowConstraints()
        {
            Rect workArea = SystemParameters.WorkArea;
            double maxWidth = Math.Max(760.0, workArea.Width - 16.0);
            double maxHeight = Math.Max(520.0, workArea.Height - 16.0);

            Width = Math.Min(940.0, maxWidth);
            Height = Math.Min(800.0, maxHeight);
        }

        private void MainWindow_Closed(object sender, EventArgs e)
        {
            LanguageManager.LanguageChanged -= LanguageManager_LanguageChanged;
            ThemeManager.ThemeChanged -= ThemeManager_ThemeChanged;
            StopMessageAutoHide();
            if (_copyToastTimer != null)
            {
                _copyToastTimer.Stop();
            }
        }

        public void ShowNotification(string text)
        {
            if (CopyToast == null || CopyToastText == null)
            {
                return;
            }

            CopyToastText.Text = text ?? string.Empty;
            CopyToast.BeginAnimation(OpacityProperty, null);
            CopyToast.Opacity = 1;
            CopyToast.Visibility = Visibility.Visible;

            if (_copyToastTimer == null)
            {
                _copyToastTimer = new DispatcherTimer();
                _copyToastTimer.Interval = TimeSpan.FromMilliseconds(1600);
                _copyToastTimer.Tick += delegate
                {
                    _copyToastTimer.Stop();
                    HideCopyToast();
                };
            }
            _copyToastTimer.Stop();
            _copyToastTimer.Start();
        }

        private void HideCopyToast()
        {
            DoubleAnimation fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220));
            fade.Completed += delegate
            {
                if (_copyToastTimer != null && _copyToastTimer.IsEnabled)
                {
                    return;
                }
                CopyToast.Visibility = Visibility.Collapsed;
                CopyToast.BeginAnimation(OpacityProperty, null);
                CopyToast.Opacity = 1;
            };
            CopyToast.BeginAnimation(OpacityProperty, fade);
        }

        private void Minimize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Tab_Checked(object sender, RoutedEventArgs e)
        {
            if (HomePage == null || SettingsPage == null || HomeTab == null)
            {
                return;
            }

            bool showHome = HomeTab.IsChecked == true;
            HomePage.Visibility = showHome ? Visibility.Visible : Visibility.Collapsed;
            SettingsPage.Visibility = showHome ? Visibility.Collapsed : Visibility.Visible;
            UpdatePageTitle(showHome);
            AnimateTabIndicator(showHome);

            if (!showHome && IsLoaded)
            {
                SyncOptionsFromSystem();
            }
        }

        private void AnimateTabIndicator(bool showHome)
        {
            if (TabSelectionIndicator == null || TabSelectionTransform == null || HomeTab == null)
            {
                return;
            }

            double targetX = showHome ? 0.0 : GetTabSettingsOffset();
            if (!IsLoaded)
            {
                TabSelectionTransform.BeginAnimation(TranslateTransform.XProperty, null);
                TabSelectionTransform.X = targetX;
                return;
            }

            DoubleAnimation animation = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(220));
            animation.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut };
            TabSelectionTransform.BeginAnimation(TranslateTransform.XProperty, animation);
        }

        private double GetTabSettingsOffset()
        {
            if (HomeTab == null)
            {
                return 0.0;
            }
            double offset = HomeTab.ActualWidth + HomeTab.Margin.Right;
            return offset > 0.0 ? offset : 130.0;
        }

        private void TabSwitchContainer_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (HomeTab == null || SettingsTab == null || TabSelectionTransform == null)
            {
                return;
            }
            _tabDragPending = true;
            _tabDragInProgress = false;
            _tabDragStartPoint = e.GetPosition(TabSwitchContainer);
        }

        private void TabSwitchContainer_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_tabDragPending)
            {
                return;
            }
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                ResetTabDragState();
                return;
            }

            Point position = e.GetPosition(TabSwitchContainer);
            double delta = position.X - _tabDragStartPoint.X;
            if (!_tabDragInProgress)
            {
                if (Math.Abs(delta) < SystemParameters.MinimumHorizontalDragDistance)
                {
                    return;
                }
                double currentOffset = TabSelectionTransform.X;
                _tabDragStartOffset = currentOffset - delta;
                _tabDragInProgress = true;
                TabSelectionTransform.BeginAnimation(TranslateTransform.XProperty, null);
            }

            double maxOffset = GetTabSettingsOffset();
            double offset = Math.Max(0.0, Math.Min(maxOffset, _tabDragStartOffset + delta));
            TabSelectionTransform.X = offset;
            e.Handled = true;
        }

        private void TabSwitchContainer_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_tabDragPending)
            {
                return;
            }
            bool wasDragging = _tabDragInProgress;
            _tabDragPending = false;
            _tabDragInProgress = false;
            if (!wasDragging)
            {
                return;
            }

            e.Handled = true;
            if (Mouse.Captured != null)
            {
                Mouse.Capture(null);
            }

            double maxOffset = GetTabSettingsOffset();
            double offset = Math.Max(0.0, Math.Min(maxOffset, TabSelectionTransform.X));
            bool showHome = offset < maxOffset / 2.0;
            bool currentlyHome = HomeTab.IsChecked == true;
            if (showHome != currentlyHome)
            {
                if (showHome)
                {
                    HomeTab.IsChecked = true;
                }
                else
                {
                    SettingsTab.IsChecked = true;
                }
            }
            else
            {
                AnimateTabIndicator(showHome);
            }
        }

        private void TabSwitchContainer_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (!_tabDragInProgress)
            {
                return;
            }
            ResetTabDragState();
            AnimateTabIndicator(HomeTab != null && HomeTab.IsChecked == true);
        }

        private void ResetTabDragState()
        {
            _tabDragPending = false;
            _tabDragInProgress = false;
        }

        private async void ApplyOptionsAsync()
        {
            if (_busy)
            {
                _optionsPending = true;
                return;
            }

            bool addContextMenu = ContextMenuCheckBox.IsChecked == true;
            bool desktopShortcut = DesktopShortcutCheckBox.IsChecked == true;
            bool startMenuShortcut = StartMenuShortcutCheckBox.IsChecked == true;

            _busy = true;
            bool success = false;

            try
            {
                await Task.Run(delegate { ShellIntegration.Apply(addContextMenu, desktopShortcut, startMenuShortcut); });

                if (!_optionsPending)
                {
                    SyncOptionsFromSystem();
                    success = true;
                }
            }
            catch (Exception ex)
            {
                if (!_optionsPending)
                {
                    Exception error = ex;
                    SyncOptionsFromSystem();
                    ShowMessage(MessageKind.Error, delegate
                    {
                        return DescribeError(error, LanguageManager.Get("Main_OptionsFailedPrefix"));
                    });
                }
            }
            finally
            {
                _busy = false;
                if (_optionsPending)
                {
                    _optionsPending = false;
                    ApplyOptionsAsync();
                }
                else if (success)
                {
                    ShowLocalizedMessage(MessageKind.Success, "Main_OptionsApplied");
                }
            }
        }

        private void ApplyMessageStyle(Color tileColor, Color iconColor, Color textColor)
        {
            MessageIconTile.Background = new SolidColorBrush(tileColor);
            MessageIcon.Foreground = new SolidColorBrush(iconColor);
            MessageText.Foreground = new SolidColorBrush(textColor);
        }

        private void ApplyMessage(MessageKind kind, string text)
        {
            switch (kind)
            {
                case MessageKind.Success:
                    ApplyMessageStyle(
                        Color.FromArgb(0x1F, 0x34, 0xD3, 0x99),
                        Color.FromArgb(0xFF, 0x86, 0xEF, 0xAC),
                        Color.FromArgb(0xFF, 0xA7, 0xF3, 0xD0));
                    MessageIcon.Text = "\uE73E";
                    break;
                default:
                    ApplyMessageStyle(
                        Color.FromArgb(0x26, 0xF8, 0x71, 0x71),
                        Color.FromArgb(0xFF, 0xF8, 0x71, 0x71),
                        Color.FromArgb(0xFF, 0xFC, 0xA5, 0xA5));
                    MessageIcon.Text = "\uE783";
                    break;
            }

            MessageText.Text = text;
            int version = ++_messageAnimationVersion;
            StopMessageAutoHide();

            MessagePanel.BeginAnimation(OpacityProperty, null);
            MessagePanel.Opacity = 0;
            MessagePanel.Visibility = Visibility.Visible;

            DoubleAnimation fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.5));
            fadeIn.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut };
            fadeIn.Completed += delegate
            {
                if (version == _messageAnimationVersion)
                {
                    StartMessageAutoHide();
                }
            };
            MessagePanel.BeginAnimation(OpacityProperty, fadeIn);
        }

        private void StartMessageAutoHide()
        {
            StopMessageAutoHide();
            _messageAutoHideTimer = new DispatcherTimer();
            _messageAutoHideTimer.Interval = TimeSpan.FromSeconds(2);
            _messageAutoHideTimer.Tick += delegate
            {
                StopMessageAutoHide();
                BeginMessageFadeOut();
            };
            _messageAutoHideTimer.Start();
        }

        private void StopMessageAutoHide()
        {
            if (_messageAutoHideTimer != null)
            {
                _messageAutoHideTimer.Stop();
                _messageAutoHideTimer = null;
            }
        }

        private void BeginMessageFadeOut()
        {
            int version = _messageAnimationVersion;
            DoubleAnimation fade = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.5));
            fade.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut };
            fade.Completed += delegate
            {
                if (version != _messageAnimationVersion)
                {
                    return;
                }
                MessagePanel.BeginAnimation(OpacityProperty, null);
                MessagePanel.Opacity = 1;
                _hasMessage = false;
                _messageTextFactory = null;
                MessagePanel.Visibility = Visibility.Collapsed;
            };
            MessagePanel.BeginAnimation(OpacityProperty, fade);
        }

        private void ShowMessage(MessageKind kind, Func<string> textFactory)
        {
            _messageKind = kind;
            _messageTextFactory = textFactory;
            _hasMessage = true;
            ApplyMessage(kind, textFactory != null ? textFactory() : string.Empty);
        }

        private void ShowLocalizedMessage(MessageKind kind, string key)
        {
            ShowMessage(kind, delegate { return LanguageManager.Get(key); });
        }

        private void RefreshMessage()
        {
            if (!_hasMessage || _messageTextFactory == null)
            {
                return;
            }

            ApplyMessage(_messageKind, _messageTextFactory());
        }

        private void HideMessage()
        {
            _messageAnimationVersion++;
            StopMessageAutoHide();
            MessagePanel.BeginAnimation(OpacityProperty, null);
            MessagePanel.Opacity = 1;
            _hasMessage = false;
            _messageTextFactory = null;
            MessagePanel.Visibility = Visibility.Collapsed;
        }

        private static string DescribeError(Exception ex, string fallbackPrefix)
        {
            if (ex is ShellIntegrationException)
            {
                return ex.Message;
            }
            return fallbackPrefix + " " + ex.Message;
        }
    }
}
