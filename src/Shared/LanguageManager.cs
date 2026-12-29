using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using ChecksumMatch.Configuration;
using ChecksumMatch.Shell;

namespace ChecksumMatch.Localization
{
    public enum AppLanguage
    {
        Russian = 0,
        English = 1
    }

    /// <summary>
    /// Holds the interface language. It follows the Windows display language by default
    /// and remembers an explicit Russian/English choice in the shared settings.ini.
    /// </summary>
    public static class LanguageManager
    {
        private const string LanguageValueName = "language";
        private static AppLanguage _current = AppLanguage.Russian;
        private static bool _initialized;

        public static event EventHandler LanguageChanged;

        public static AppLanguage Current
        {
            get { return _current; }
        }

        public static bool IsRussian
        {
            get { return _current == AppLanguage.Russian; }
        }

        public static CultureInfo Culture
        {
            get
            {
                return _current == AppLanguage.Russian
                    ? CultureInfo.GetCultureInfo("ru-RU")
                    : CultureInfo.GetCultureInfo("en-US");
            }
        }

        public static void Initialize()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            _current = LoadLanguage();
            ApplyThreadCulture(_current);
        }

        public static AppLanguage DetectSystemLanguage()
        {
            try
            {
                CultureInfo ui = CultureInfo.CurrentUICulture;
                if (ui != null && string.Equals(ui.TwoLetterISOLanguageName, "ru", StringComparison.OrdinalIgnoreCase))
                {
                    return AppLanguage.Russian;
                }
            }
            catch
            {
                // Fall back to English when the system language cannot be read.
            }

            return AppLanguage.English;
        }

        public static string Get(string key)
        {
            return Strings.Get(_current, key);
        }

        public static string Format(string key, params object[] args)
        {
            return string.Format(Culture, Strings.Get(_current, key), args);
        }

        public static void Set(AppLanguage language)
        {
            string value = language == AppLanguage.Russian ? "ru" : "en";
            SettingsStore.SetValue(LanguageValueName, value);

            bool changed = language != _current;
            _current = language;
            ApplyThreadCulture(language);

            if (changed)
            {
                EventHandler handler = LanguageChanged;
                if (handler != null)
                {
                    handler(null, EventArgs.Empty);
                }
            }

            // The context menu follows the selected language.
            ShellRegistration.UpdateLocalizedLabels();
        }

        private static AppLanguage LoadLanguage()
        {
            string value = SettingsStore.GetValue(LanguageValueName);
            if (!string.IsNullOrEmpty(value))
            {
                value = value.Trim().ToLowerInvariant();
                if (value == "ru")
                {
                    return AppLanguage.Russian;
                }
                if (value == "en")
                {
                    return AppLanguage.English;
                }
            }

            return DetectSystemLanguage();
        }

        private static void ApplyThreadCulture(AppLanguage language)
        {
            try
            {
                CultureInfo culture = language == AppLanguage.Russian
                    ? CultureInfo.GetCultureInfo("ru-RU")
                    : CultureInfo.GetCultureInfo("en-US");
                CultureInfo.CurrentUICulture = culture;
                CultureInfo.DefaultThreadCurrentUICulture = culture;
            }
            catch
            {
                // Formatting still uses LanguageManager.Culture.
            }
        }
    }

    /// <summary>
    /// Binding source for XAML: {loc:Loc Key} binds to this indexer so all texts update live.
    /// </summary>
    public sealed class LocalizationSource : INotifyPropertyChanged
    {
        private static readonly LocalizationSource InstanceValue = new LocalizationSource();

        public static LocalizationSource Instance
        {
            get { return InstanceValue; }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private LocalizationSource()
        {
            LanguageManager.LanguageChanged += OnLanguageChanged;
        }

        public string this[string key]
        {
            get { return LanguageManager.Get(key); }
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs("Item[]"));
            }
        }
    }

    /// <summary>
    /// XAML markup extension: Text="{loc:Loc App_Name}".
    /// </summary>
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class LocExtension : MarkupExtension
    {
        public LocExtension()
        {
        }

        public LocExtension(string key)
        {
            Key = key;
        }

        [ConstructorArgument("key")]
        public string Key { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            Binding binding = new Binding("[" + Key + "]");
            binding.Source = LocalizationSource.Instance;
            binding.Mode = BindingMode.OneWay;
            return binding.ProvideValue(serviceProvider);
        }
    }
}
