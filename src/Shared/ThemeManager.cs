using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ChecksumMatch.Configuration;
using Microsoft.Win32;

namespace ChecksumMatch.Theming
{
    public enum ThemeMode
    {
        System = 0,
        Light = 1,
        Dark = 2
    }

    /// <summary>
    /// Applies Light/Dark resource dictionaries, follows the Windows app theme and smoothly
    /// blends the theme brush colors frame by frame, so text and icons stay crisp and live
    /// while the whole window changes colors without a brightness jump.
    /// The manual choice (System / Light / Dark) is stored in settings.ini.
    /// </summary>
    public static class ThemeManager
    {
        private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string AppsUseLightThemeValue = "AppsUseLightTheme";
        private const int WmSettingChange = 0x001A;
        private const int WmDwmColorizationColorChanged = 0x0320;

        private static readonly TimeSpan ThemeFadeDuration = TimeSpan.FromMilliseconds(320);
        private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(15);

        private static Application _application;
        private static ResourceDictionary _themeDictionary;
        private static readonly Dictionary<object, Color> DisplayedColors = new Dictionary<object, Color>();
        private static Dictionary<object, Color> _transitionStart = new Dictionary<object, Color>();
        private static Dictionary<object, Color> _transitionTarget = new Dictionary<object, Color>();
        private static DispatcherTimer _transitionTimer;
        private static Stopwatch _transitionClock;

        private static ThemeMode _mode = ThemeMode.System;
        private static bool _isDark;
        private static bool _systemDark;
        private static bool _initialized;

        public static event EventHandler ThemeChanged;

        public static ThemeMode Mode
        {
            get { return _mode; }
        }

        public static void Initialize(Application application)
        {
            if (_initialized || application == null)
            {
                return;
            }

            _application = application;
            _initialized = true;
            _mode = LoadMode();
            _systemDark = ReadSystemThemeDark();
            _isDark = ResolveIsDark(_mode, _systemDark);

            _themeDictionary = LoadThemeDictionary(_isDark);
            RememberDisplayedColors(_themeDictionary);
            _application.Resources.MergedDictionaries.Add(_themeDictionary);

            try
            {
                SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
                _application.Exit += OnApplicationExit;
            }
            catch
            {
                // The window-message hook still covers theme changes.
            }
        }

        /// <summary>
        /// Hooks a window so WM_SETTINGCHANGE / DWM colorization notifications trigger
        /// a system-theme re-check without restarting the application.
        /// </summary>
        public static void ObserveWindow(Window window)
        {
            if (window == null)
            {
                return;
            }

            try
            {
                IntPtr handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero)
                {
                    return;
                }

                HwndSource source = HwndSource.FromHwnd(handle);
                if (source != null)
                {
                    source.AddHook(WndProc);
                }
            }
            catch
            {
                // SystemEvents remains as a fallback.
            }
        }

        public static void SetMode(ThemeMode mode)
        {
            if (!_initialized)
            {
                _mode = mode;
                return;
            }

            _mode = mode;
            SaveMode(mode);

            _systemDark = ReadSystemThemeDark();
            bool newIsDark = ResolveIsDark(mode, _systemDark);
            bool themeChanged = newIsDark != _isDark || _themeDictionary == null;
            _isDark = newIsDark;

            if (themeChanged)
            {
                ApplyTheme(newIsDark);
            }

            RaiseThemeChanged();
        }

        public static bool ReadSystemThemeDark()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath, false))
                {
                    if (key != null)
                    {
                        object value = key.GetValue(AppsUseLightThemeValue);
                        if (value is int)
                        {
                            return (int)value == 0;
                        }

                        if (value != null)
                        {
                            int numeric;
                            if (int.TryParse(value.ToString(), out numeric))
                            {
                                return numeric == 0;
                            }
                        }
                    }
                }
            }
            catch
            {
                // Fall back to the light theme when the setting cannot be read.
            }

            return false;
        }

        private static bool ResolveIsDark(ThemeMode mode, bool systemDark)
        {
            if (mode == ThemeMode.Dark)
            {
                return true;
            }
            if (mode == ThemeMode.Light)
            {
                return false;
            }
            return systemDark;
        }

        private static ResourceDictionary LoadThemeDictionary(bool dark)
        {
            string uri = dark
                ? "pack://application:,,,/Themes/Dark.xaml"
                : "pack://application:,,,/Themes/Light.xaml";

            ResourceDictionary source = new ResourceDictionary();
            source.Source = new Uri(uri, UriKind.Absolute);

            ResourceDictionary dictionary = new ResourceDictionary();
            foreach (DictionaryEntry entry in source)
            {
                SolidColorBrush brush = entry.Value as SolidColorBrush;
                if (brush != null)
                {
                    dictionary[entry.Key] = new SolidColorBrush(brush.Color);
                }
                else
                {
                    dictionary[entry.Key] = entry.Value;
                }
            }
            return dictionary;
        }

        private static void RememberDisplayedColors(ResourceDictionary dictionary)
        {
            DisplayedColors.Clear();
            foreach (DictionaryEntry entry in dictionary)
            {
                SolidColorBrush brush = entry.Value as SolidColorBrush;
                if (brush != null)
                {
                    DisplayedColors[entry.Key] = brush.Color;
                }
            }
        }

        private static void ApplyTheme(bool dark)
        {
            if (_application == null)
            {
                return;
            }

            if (_themeDictionary == null)
            {
                _themeDictionary = LoadThemeDictionary(dark);
                RememberDisplayedColors(_themeDictionary);
                _application.Resources.MergedDictionaries.Add(_themeDictionary);
                return;
            }

            ResourceDictionary target;
            try
            {
                target = LoadThemeDictionary(dark);
            }
            catch
            {
                return;
            }

            StartColorTransition(target);
        }

        private static void StartColorTransition(ResourceDictionary target)
        {
            _transitionStart = new Dictionary<object, Color>(DisplayedColors);
            _transitionTarget = new Dictionary<object, Color>();

            foreach (DictionaryEntry entry in target)
            {
                SolidColorBrush brush = entry.Value as SolidColorBrush;
                if (brush != null)
                {
                    _transitionTarget[entry.Key] = brush.Color;
                }
                else
                {
                    _themeDictionary[entry.Key] = entry.Value;
                }
            }

            if (_transitionTimer == null)
            {
                _transitionTimer = new DispatcherTimer(DispatcherPriority.Render);
                _transitionTimer.Interval = FrameInterval;
                _transitionTimer.Tick += OnTransitionTick;
            }

            _transitionClock = Stopwatch.StartNew();
            _transitionTimer.Start();
        }

        private static void OnTransitionTick(object sender, EventArgs e)
        {
            if (_transitionClock == null)
            {
                _transitionTimer.Stop();
                return;
            }

            double progress = _transitionClock.Elapsed.TotalMilliseconds / ThemeFadeDuration.TotalMilliseconds;
            if (progress > 1.0)
            {
                progress = 1.0;
            }

            ApplyTransitionFrame(CubicEaseInOut(progress));

            if (progress >= 1.0)
            {
                _transitionTimer.Stop();
                _transitionClock.Stop();
                _transitionClock = null;
                // Notify listeners again once animated brushes have reached their final colors.
                RaiseThemeChanged();
            }
        }

        private static void ApplyTransitionFrame(double amount)
        {
            foreach (KeyValuePair<object, Color> pair in _transitionTarget)
            {
                Color targetColor = pair.Value;
                Color startColor;
                if (!_transitionStart.TryGetValue(pair.Key, out startColor))
                {
                    startColor = targetColor;
                }

                Color color;
                if (amount <= 0.0)
                {
                    color = startColor;
                }
                else if (amount >= 1.0)
                {
                    color = targetColor;
                }
                else
                {
                    color = InterpolateColor(startColor, targetColor, amount);
                }

                Color displayed;
                if (DisplayedColors.TryGetValue(pair.Key, out displayed) && displayed == color)
                {
                    continue;
                }

                // Brushes stored in a ResourceDictionary are sealed by WPF, so each frame gets
                // a fresh brush. DynamicResource references pick up the new color immediately.
                _themeDictionary[pair.Key] = new SolidColorBrush(color);
                DisplayedColors[pair.Key] = color;
            }
        }

        private static double CubicEaseInOut(double t)
        {
            if (t <= 0.0)
            {
                return 0.0;
            }
            if (t >= 1.0)
            {
                return 1.0;
            }
            if (t < 0.5)
            {
                return 4.0 * t * t * t;
            }
            double f = -2.0 * t + 2.0;
            return 1.0 - (f * f * f) / 2.0;
        }

        private static Color InterpolateColor(Color from, Color to, double amount)
        {
            return Color.FromArgb(
                (byte)Math.Round(from.A + (to.A - from.A) * amount),
                (byte)Math.Round(from.R + (to.R - from.R) * amount),
                (byte)Math.Round(from.G + (to.G - from.G) * amount),
                (byte)Math.Round(from.B + (to.B - from.B) * amount));
        }

        private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General ||
                e.Category == UserPreferenceCategory.Color ||
                e.Category == UserPreferenceCategory.Desktop)
            {
                ScheduleSystemThemeRefresh();
            }
        }

        private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmSettingChange || msg == WmDwmColorizationColorChanged)
            {
                ScheduleSystemThemeRefresh();
            }
            return IntPtr.Zero;
        }

        private static void ScheduleSystemThemeRefresh()
        {
            if (!_initialized || _application == null)
            {
                return;
            }

            try
            {
                _application.Dispatcher.BeginInvoke(
                    new Action(RefreshSystemTheme),
                    DispatcherPriority.Background);
            }
            catch
            {
                // Application is shutting down.
            }
        }

        private static void RefreshSystemTheme()
        {
            if (!_initialized)
            {
                return;
            }

            bool systemDark = ReadSystemThemeDark();
            _systemDark = systemDark;

            // A manual Light/Dark choice overrides the Windows setting until "System" is selected again.
            if (_mode != ThemeMode.System)
            {
                return;
            }

            if (systemDark == _isDark && _themeDictionary != null)
            {
                return;
            }

            _isDark = systemDark;
            ApplyTheme(systemDark);
            RaiseThemeChanged();
        }

        private static void RaiseThemeChanged()
        {
            EventHandler handler = ThemeChanged;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }

        private static void OnApplicationExit(object sender, ExitEventArgs e)
        {
            try
            {
                if (_transitionTimer != null)
                {
                    _transitionTimer.Stop();
                }
            }
            catch { }

            try
            {
                SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            }
            catch { }
        }

        private static ThemeMode LoadMode()
        {
            string value = SettingsStore.GetValue("theme");
            if (!string.IsNullOrEmpty(value))
            {
                value = value.Trim().ToLowerInvariant();
                if (value == "light")
                {
                    return ThemeMode.Light;
                }
                if (value == "dark")
                {
                    return ThemeMode.Dark;
                }
            }

            return ThemeMode.System;
        }

        private static void SaveMode(ThemeMode mode)
        {
            string value;
            switch (mode)
            {
                case ThemeMode.Light:
                    value = "light";
                    break;
                case ThemeMode.Dark:
                    value = "dark";
                    break;
                default:
                    value = "system";
                    break;
            }

            SettingsStore.SetValue("theme", value);
        }
    }
}
