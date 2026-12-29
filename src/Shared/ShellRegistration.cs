using System;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using ChecksumMatch.Localization;
using Microsoft.Win32;

namespace ChecksumMatch.Shell
{
    /// <summary>
    /// Registry locations used for the classic Explorer context menu item.
    /// Localized values are refreshed when the UI language changes.
    /// </summary>
    public static class ShellRegistration
    {
        public const string ContextMenuKeyPath = @"Software\Classes\*\shell\ChecksumMatch";

        public static string GetContextMenuLabel()
        {
            return LanguageManager.Get("ContextMenu_Title");
        }

        public static string GetQuotedContextMenuLabel()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                LanguageManager.Get("ContextMenu_Quoted"),
                GetContextMenuLabel());
        }

        public static void UpdateLocalizedLabels()
        {
            UpdateContextMenuLabel();
        }

        private static void UpdateContextMenuLabel()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ContextMenuKeyPath, true))
                {
                    if (key != null && IsRegisteredForCurrentExecutable(key))
                    {
                        key.SetValue(string.Empty, GetContextMenuLabel(), RegistryValueKind.String);
                    }
                }
            }
            catch
            {
                // The menu item is not registered or the key is read-only.
            }
        }

        private static bool IsRegisteredForCurrentExecutable(RegistryKey menuKey)
        {
            using (RegistryKey commandKey = menuKey.OpenSubKey("command"))
            {
                if (commandKey == null)
                {
                    return false;
                }

                string command = commandKey.GetValue(string.Empty) as string;
                if (string.IsNullOrEmpty(command))
                {
                    return false;
                }

                string location = Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(location))
                {
                    using (Process process = Process.GetCurrentProcess())
                    {
                        location = process.MainModule != null ? process.MainModule.FileName : string.Empty;
                    }
                }
                if (string.IsNullOrEmpty(location))
                {
                    return false;
                }

                return string.Equals(command, "\"" + location + "\" \"%1\"", StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
