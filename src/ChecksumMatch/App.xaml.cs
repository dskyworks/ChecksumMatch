using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using ChecksumMatch.Localization;
using ChecksumMatch.Theming;

namespace ChecksumMatch
{
    public partial class App : Application
    {
        public App()
        {
            DispatcherUnhandledException += App_DispatcherUnhandledException;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            LanguageManager.Initialize();
            ThemeManager.Initialize(this);

            string initialPath = null;
            if (e.Args != null && e.Args.Length > 0)
            {
                bool optionsEnded = false;
                for (int i = 0; i < e.Args.Length; i++)
                {
                    string arg = e.Args[i];
                    if (string.IsNullOrWhiteSpace(arg))
                    {
                        continue;
                    }
                    if (!optionsEnded && string.Equals(arg, "--", StringComparison.Ordinal))
                    {
                        optionsEnded = true;
                        continue;
                    }
                    if (!optionsEnded && arg.StartsWith("--", StringComparison.Ordinal))
                    {
                        bool exists = false;
                        try
                        {
                            exists = File.Exists(arg) || Directory.Exists(arg);
                        }
                        catch
                        {
                            exists = false;
                        }
                        if (!exists)
                        {
                            continue;
                        }
                    }
                    initialPath = arg;
                    break;
                }
            }

            MainWindow window = new MainWindow(initialPath);
            MainWindow = window;
            window.Show();
        }

        private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            string details = e.Exception != null ? e.Exception.Message : string.Empty;
            MessageBox.Show(
                LanguageManager.Format("App_UnexpectedErrorFormat", details),
                LanguageManager.Get("App_WindowTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
