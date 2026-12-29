using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ChecksumMatch.Configuration
{
    /// <summary>
    /// Small shared key=value store in %LOCALAPPDATA%\ChecksumMatch\settings.ini.
    /// The app keeps the theme and the interface language there.
    /// </summary>
    public static class SettingsStore
    {
        private const string FolderName = "ChecksumMatch";
        private const string FileName = "settings.ini";
        private const int MaxSettingsFileBytes = 256 * 1024;

        private static readonly object SyncRoot = new object();

        internal static string SettingsDirectoryOverride { get; set; }

        public static string SettingsDirectory
        {
            get
            {
                string directoryOverride = SettingsDirectoryOverride;
                if (!string.IsNullOrEmpty(directoryOverride))
                {
                    return directoryOverride;
                }
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    FolderName);
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(SettingsDirectory, FileName); }
        }

        public static string GetValue(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            lock (SyncRoot)
            {
                try
                {
                    string path = SettingsPath;
                    if (!File.Exists(path) || new FileInfo(path).Length > MaxSettingsFileBytes)
                    {
                        return null;
                    }

                    string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                        {
                            continue;
                        }

                        int separator = line.IndexOf('=');
                        if (separator <= 0)
                        {
                            continue;
                        }

                        string name = line.Substring(0, separator).Trim();
                        if (!string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        return line.Substring(separator + 1).Trim();
                    }
                }
                catch
                {
                    // A missing or unreadable settings file behaves like an empty one.
                }

                return null;
            }
        }

        public static void SetValue(string key, string value)
        {
            if (string.IsNullOrEmpty(key) || key.IndexOfAny(new[] { '\r', '\n', '=' }) >= 0)
            {
                return;
            }

            string normalizedValue = value ?? string.Empty;
            if (normalizedValue.IndexOfAny(new[] { '\r', '\n' }) >= 0)
            {
                normalizedValue = normalizedValue.Replace('\r', ' ').Replace('\n', ' ');
            }

            lock (SyncRoot)
            {
                try
                {
                    string path = SettingsPath;
                    string directory = Path.GetDirectoryName(path);
                    if (!Directory.Exists(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    List<string> lines = new List<string>();
                    if (File.Exists(path))
                    {
                        try
                        {
                            if (new FileInfo(path).Length <= MaxSettingsFileBytes)
                            {
                                lines.AddRange(File.ReadAllLines(path, Encoding.UTF8));
                            }
                        }
                        catch
                        {
                            lines.Clear();
                        }
                    }

                    string newLine = key + "=" + normalizedValue;
                    bool replaced = false;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                        {
                            continue;
                        }

                        int separator = line.IndexOf('=');
                        if (separator <= 0)
                        {
                            continue;
                        }

                        string name = line.Substring(0, separator).Trim();
                        if (!string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        lines[i] = newLine;
                        replaced = true;
                        break;
                    }

                    if (!replaced)
                    {
                        lines.Add(newLine);
                    }

                    string tempPath = path + ".tmp";
                    try
                    {
                        File.WriteAllText(
                            tempPath,
                            string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine,
                            new UTF8Encoding(false));
                        if (File.Exists(path))
                        {
                            try
                            {
                                File.Replace(tempPath, path, null);
                            }
                            catch
                            {
                                File.Copy(tempPath, path, true);
                                File.Delete(tempPath);
                            }
                        }
                        else
                        {
                            File.Move(tempPath, path);
                        }
                    }
                    catch
                    {
                        try
                        {
                            if (File.Exists(tempPath))
                            {
                                File.Delete(tempPath);
                            }
                        }
                        catch { }
                        throw;
                    }
                }
                catch
                {
                    // A read-only profile must not break the interface.
                }
            }
        }
    }
}
