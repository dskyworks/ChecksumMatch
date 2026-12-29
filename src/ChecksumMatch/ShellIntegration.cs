using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using ChecksumMatch.Localization;
using ChecksumMatch.Shell;
using Microsoft.Win32;

namespace ChecksumMatch
{
    public sealed class ShellIntegrationException : Exception
    {
        public ShellIntegrationException(string message) : base(message) { }
        public ShellIntegrationException(string message, Exception innerException) : base(message, innerException) { }
    }

    /// <summary>
    /// Portable integration with Windows: classic Explorer context-menu item and shortcuts.
    /// Everything points directly to the current executable; no files are copied or installed.
    /// </summary>
    public static class ShellIntegration
    {
        public const string ContextKeyPath = ShellRegistration.ContextMenuKeyPath;

        private const uint ShcneAssocChanged = 0x08000000;
        private const uint ShcnfIdList = 0x0000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        public static string AppName
        {
            get { return LanguageManager.Get("App_Name"); }
        }

        public static string MenuLabel
        {
            get { return ShellRegistration.GetContextMenuLabel(); }
        }

        public static string CurrentExecutablePath
        {
            get
            {
                string location = Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(location))
                {
                    using (Process process = Process.GetCurrentProcess())
                    {
                        location = process.MainModule != null ? process.MainModule.FileName : string.Empty;
                    }
                }
                return location;
            }
        }

        public static bool IsContextMenuActive
        {
            get { return IsClassicMenuRegistered(); }
        }

        public static bool IsDesktopShortcutActive
        {
            get { return IsShortcutActive(GetShortcutPath(Environment.SpecialFolder.DesktopDirectory)); }
        }

        public static bool IsStartMenuShortcutActive
        {
            get { return IsShortcutActive(GetShortcutPath(Environment.SpecialFolder.Programs)); }
        }

        public static void Apply(bool addContextMenu, bool createDesktopShortcut, bool createStartMenuShortcut)
        {
            string appExe = CurrentExecutablePath;

            if (addContextMenu)
            {
                WriteClassicContextMenu(appExe);
            }
            else
            {
                DeleteClassicContextMenu();
            }

            ApplyShortcut(Environment.SpecialFolder.DesktopDirectory, createDesktopShortcut, appExe);
            ApplyShortcut(Environment.SpecialFolder.Programs, createStartMenuShortcut, appExe);

            NotifyShellChanged();
        }

        public static void EnsureSingleSelectionModel()
        {
            if (!IsClassicMenuRegistered())
            {
                return;
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ContextKeyPath, true))
                {
                    if (key == null)
                    {
                        return;
                    }
                    if (string.Equals(key.GetValue("MultiSelectModel") as string, "Single", StringComparison.Ordinal))
                    {
                        return;
                    }
                    key.SetValue("MultiSelectModel", "Single", RegistryValueKind.String);
                }
                NotifyShellChanged();
            }
            catch
            {
                // The menu is not registered or the key is read-only.
            }
        }

        public static void NotifyShellChanged()
        {
            try
            {
                SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        private static bool IsClassicMenuRegistered()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ContextKeyPath))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    using (RegistryKey commandKey = key.OpenSubKey("command"))
                    {
                        if (commandKey == null)
                        {
                            return false;
                        }

                        string command = commandKey.GetValue(string.Empty) as string;
                        return !string.IsNullOrEmpty(command) &&
                               string.Equals(command, BuildContextMenuCommand(CurrentExecutablePath), StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        private static void WriteClassicContextMenu(string appExe)
        {
            try
            {
                using (RegistryKey menuKey = Registry.CurrentUser.CreateSubKey(ContextKeyPath))
                {
                    if (menuKey == null)
                    {
                        throw new ShellIntegrationException(LanguageManager.Get("ShellIntegration_ClassicMenuOpenFailed"));
                    }

                    menuKey.SetValue(string.Empty, MenuLabel, RegistryValueKind.String);
                    menuKey.SetValue("Icon", appExe + ",0", RegistryValueKind.String);
                    menuKey.SetValue("MultiSelectModel", "Single", RegistryValueKind.String);

                    using (RegistryKey commandKey = menuKey.CreateSubKey("command"))
                    {
                        if (commandKey == null)
                        {
                            throw new ShellIntegrationException(LanguageManager.Get("ShellIntegration_ClassicMenuCommandFailed"));
                        }
                        commandKey.SetValue(string.Empty, BuildContextMenuCommand(appExe), RegistryValueKind.String);
                    }
                }
            }
            catch (ShellIntegrationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ShellIntegrationException(LanguageManager.Format("ShellIntegration_ClassicMenuAddFailed", ex.Message), ex);
            }
        }

        private static string BuildContextMenuCommand(string appExe)
        {
            return "\"" + appExe + "\" \"%1\"";
        }

        private static void DeleteClassicContextMenu()
        {
            if (!IsClassicMenuRegistered())
            {
                return;
            }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(ContextKeyPath, false);
            }
            catch (Exception ex)
            {
                throw new ShellIntegrationException(LanguageManager.Format("ShellIntegration_ClassicMenuDeleteFailed", ex.Message), ex);
            }
        }

        private static void ApplyShortcut(Environment.SpecialFolder folder, bool enabled, string appExe)
        {
            string shortcutPath = GetShortcutPath(folder);
            if (!enabled)
            {
                TryDeleteShortcut(shortcutPath, appExe);
                return;
            }

            try
            {
                string workingDirectory = Path.GetDirectoryName(appExe) ?? string.Empty;
                CreateShortcut(shortcutPath, appExe, workingDirectory);
            }
            catch (ShellIntegrationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ShellIntegrationException(LanguageManager.Format("ShellIntegration_ShortcutCreateFailed", ex.Message), ex);
            }
        }

        private static bool IsShortcutActive(string shortcutPath)
        {
            try
            {
                if (string.IsNullOrEmpty(shortcutPath) || !File.Exists(shortcutPath))
                {
                    return false;
                }

                string target = GetShortcutTarget(shortcutPath);
                return !string.IsNullOrEmpty(target) &&
                       string.Equals(target, CurrentExecutablePath, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static string GetShortcutTarget(string shortcutPath)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                return null;
            }

            object shell = null;
            object shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });
                if (shortcut == null)
                {
                    return null;
                }
                object target = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                return target as string;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (shortcut != null)
                {
                    try { Marshal.FinalReleaseComObject(shortcut); } catch { }
                }
                if (shell != null)
                {
                    try { Marshal.FinalReleaseComObject(shell); } catch { }
                }
            }
        }

        private static void TryDeleteShortcut(string shortcutPath, string appExe)
        {
            try
            {
                if (string.IsNullOrEmpty(shortcutPath) || !File.Exists(shortcutPath))
                {
                    return;
                }
                string target = GetShortcutTarget(shortcutPath);
                if (string.IsNullOrEmpty(target) ||
                    !string.Equals(target, appExe, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
                File.Delete(shortcutPath);
            }
            catch { }
        }

        private static string GetShortcutPath(Environment.SpecialFolder folder)
        {
            string directory = Environment.GetFolderPath(folder);
            if (string.IsNullOrEmpty(directory))
            {
                throw new ShellIntegrationException(LanguageManager.Get("ShellIntegration_ShortcutUnavailable"));
            }

            string name = AppName;
            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(invalid, '_');
            }
            return Path.Combine(directory, name + ".lnk");
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory)
        {
            string directory = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                throw new ShellIntegrationException(LanguageManager.Get("ShellIntegration_ShortcutUnavailable"));
            }

            object shell = null;
            object shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });
                if (shortcut == null)
                {
                    throw new ShellIntegrationException(LanguageManager.Get("ShellIntegration_ShortcutUnavailable"));
                }

                Type shortcutType = shortcut.GetType();
                shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                shortcutType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory });
                shortcutType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath + ",0" });
                shortcutType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { AppName });
                shortcutType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { string.Empty });
                shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, new object[0]);
            }
            catch (TargetInvocationException ex)
            {
                if (ex.InnerException != null)
                {
                    throw ex.InnerException;
                }
                throw;
            }
            finally
            {
                if (shortcut != null)
                {
                    try { Marshal.FinalReleaseComObject(shortcut); } catch { }
                }
                if (shell != null)
                {
                    try { Marshal.FinalReleaseComObject(shell); } catch { }
                }
            }
        }
    }
}
