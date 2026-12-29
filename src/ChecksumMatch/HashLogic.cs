using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using ChecksumMatch.Localization;

namespace ChecksumMatch
{
    public sealed class HashInfo
    {
        public string Algorithm { get; private set; }
        public HashAlgorithmName AlgorithmName { get; private set; }
        public string Hash { get; private set; }

        public HashInfo(string algorithm, HashAlgorithmName algorithmName, string hash)
        {
            Algorithm = algorithm;
            AlgorithmName = algorithmName;
            Hash = hash;
        }
    }

    public sealed class FileHashes
    {
        public string Md5 { get; private set; }
        public string Sha1 { get; private set; }
        public string Sha256 { get; private set; }
        public string Sha512 { get; private set; }

        public FileHashes(string md5, string sha1, string sha256, string sha512)
        {
            Md5 = md5;
            Sha1 = sha1;
            Sha256 = sha256;
            Sha512 = sha512;
        }

        public string GetHash(HashAlgorithmName algorithm)
        {
            if (algorithm == HashAlgorithmName.MD5)
            {
                return Md5;
            }
            if (algorithm == HashAlgorithmName.SHA1)
            {
                return Sha1;
            }
            if (algorithm == HashAlgorithmName.SHA256)
            {
                return Sha256;
            }
            if (algorithm == HashAlgorithmName.SHA512)
            {
                return Sha512;
            }
            return null;
        }
    }

    public sealed class FileChangedException : IOException
    {
        public FileChangedException(string message) : base(message) { }
    }

    public sealed class ChecksumEntry
    {
        public string Algorithm { get; private set; }
        public HashAlgorithmName AlgorithmName { get; private set; }
        public string Hash { get; private set; }
        public string FileName { get; private set; }

        public string FileNameDisplay
        {
            get { return string.IsNullOrEmpty(FileName) ? "—" : FileName; }
        }

        public ChecksumEntry(string algorithm, HashAlgorithmName algorithmName, string hash, string fileName)
        {
            Algorithm = algorithm;
            AlgorithmName = algorithmName;
            Hash = hash;
            FileName = fileName;
        }
    }

    public static class HashLogic
    {
        private static readonly Regex HexTokenRegex = new Regex(@"[0-9A-Fa-f]+", RegexOptions.Compiled);
        private static readonly Regex BsdChecksumRegex = new Regex(
            @"^\s*(?:MD5|SHA-?1|SHA-?256|SHA-?512)\s*\((?<file>[^)]*)\)\s*=\s*(?<hash>.+?)\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex GnuChecksumRegex = new Regex(
            @"^\s*(?<hash>[0-9A-Fa-f]{128}|[0-9A-Fa-f]{64}|[0-9A-Fa-f]{40}|[0-9A-Fa-f]{32})[ \t]+\*?(?<file>.+?)\s*$",
            RegexOptions.Compiled);
        private static readonly Regex HashOnlyLineRegex = new Regex(
            @"^[0-9A-Fa-f\s]+$",
            RegexOptions.Compiled);

        /// <summary>
        /// Finds the first supported hash in clipboard text. The hash may be a bare value,
        /// wrapped across lines with spaces, or embedded in a label such as "SHA256: ...".
        /// Hex groups separated only by whitespace are joined, so a wrapped 64-character
        /// SHA-256 value is not mistaken for two 32-character MD5 values.
        /// </summary>
        public static HashInfo ParseClipboardHash(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            MatchCollection matches = HexTokenRegex.Matches(text);
            List<Match> run = new List<Match>();

            for (int i = 0; i < matches.Count; i++)
            {
                Match current = matches[i];

                if (run.Count > 0)
                {
                    Match previous = run[run.Count - 1];
                    int gapStart = previous.Index + previous.Length;
                    bool whitespaceOnly = true;
                    for (int j = gapStart; j < current.Index; j++)
                    {
                        if (!char.IsWhiteSpace(text[j]))
                        {
                            whitespaceOnly = false;
                            break;
                        }
                    }

                    if (!whitespaceOnly)
                    {
                        HashInfo found = FindHashInRun(run);
                        if (found != null)
                        {
                            return found;
                        }
                        run.Clear();
                    }
                }

                run.Add(current);
            }

            return FindHashInRun(run);
        }

        private static HashInfo FindHashInRun(List<Match> run)
        {
            if (run.Count == 0)
            {
                return null;
            }

            if (run.Count > 1)
            {
                StringBuilder combined = new StringBuilder();
                for (int i = 0; i < run.Count; i++)
                {
                    combined.Append(run[i].Value);
                }

                HashInfo merged = CreateFromToken(combined.ToString());
                if (merged != null)
                {
                    return merged;
                }
            }

            for (int i = 0; i < run.Count; i++)
            {
                HashInfo single = CreateFromToken(run[i].Value);
                if (single != null)
                {
                    return single;
                }
            }

            return null;
        }

        private static HashInfo CreateFromToken(string token)
        {
            if (string.IsNullOrEmpty(token) || !IsHex(token))
            {
                return null;
            }

            switch (token.Length)
            {
                case 32:
                    return new HashInfo("MD5", HashAlgorithmName.MD5, token.ToUpperInvariant());
                case 40:
                    return new HashInfo("SHA-1", HashAlgorithmName.SHA1, token.ToUpperInvariant());
                case 64:
                    return new HashInfo("SHA-256", HashAlgorithmName.SHA256, token.ToUpperInvariant());
                case 128:
                    return new HashInfo("SHA-512", HashAlgorithmName.SHA512, token.ToUpperInvariant());
                default:
                    return null;
            }
        }

        public static bool IsHex(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Reads a checksum file (GNU, BSD, labeled, bare hashes, certutil output) with
        /// UTF-8/UTF-16/UTF-32/ANSI encoding detection. Returns the recognized entries in file order.
        /// </summary>
        public static List<ChecksumEntry> ReadChecksumFile(string path)
        {
            const int maxBytes = 4 * 1024 * 1024;
            byte[] buffer;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                int length = (int)Math.Min(stream.Length, maxBytes);
                buffer = new byte[length];
                int offset = 0;
                while (offset < length)
                {
                    int read = stream.Read(buffer, offset, length - offset);
                    if (read <= 0)
                    {
                        break;
                    }
                    offset += read;
                }
                if (offset != length)
                {
                    Array.Resize(ref buffer, offset);
                }
            }

            return ParseChecksumText(DecodeChecksumText(buffer));
        }

        public static List<ChecksumEntry> ParseChecksumText(string text)
        {
            List<ChecksumEntry> entries = new List<ChecksumEntry>();
            if (string.IsNullOrEmpty(text))
            {
                return entries;
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                {
                    continue;
                }

                ChecksumEntry entry = ParseChecksumLine(line);
                if (entry == null)
                {
                    continue;
                }

                string key = (entry.Hash ?? string.Empty) + "\0" + (entry.FileName ?? string.Empty);
                if (seen.Add(key))
                {
                    entries.Add(entry);
                }
            }

            return entries;
        }

        private static ChecksumEntry ParseChecksumLine(string line)
        {
            Match bsd = BsdChecksumRegex.Match(line);
            if (bsd.Success)
            {
                HashInfo bsdInfo = ParseClipboardHash(bsd.Groups["hash"].Value);
                if (bsdInfo != null)
                {
                    return new ChecksumEntry(
                        bsdInfo.Algorithm,
                        bsdInfo.AlgorithmName,
                        bsdInfo.Hash,
                        CleanChecksumFileName(bsd.Groups["file"].Value));
                }
            }

            Match gnu = GnuChecksumRegex.Match(line);
            if (gnu.Success)
            {
                HashInfo gnuInfo = CreateFromToken(gnu.Groups["hash"].Value);
                if (gnuInfo != null)
                {
                    return new ChecksumEntry(
                        gnuInfo.Algorithm,
                        gnuInfo.AlgorithmName,
                        gnuInfo.Hash,
                        CleanChecksumFileName(gnu.Groups["file"].Value));
                }
            }

            int separator = line.IndexOf(':');
            if (separator > 0)
            {
                HashInfo labeled = ParseClipboardHash(line.Substring(separator + 1));
                if (labeled != null)
                {
                    return new ChecksumEntry(labeled.Algorithm, labeled.AlgorithmName, labeled.Hash, null);
                }
            }
            else
            {
                int equals = line.IndexOf('=');
                if (equals > 0)
                {
                    HashInfo labeled = ParseClipboardHash(line.Substring(equals + 1));
                    if (labeled != null)
                    {
                        return new ChecksumEntry(labeled.Algorithm, labeled.AlgorithmName, labeled.Hash, null);
                    }
                }
            }

            // Bare hash, including certutil-style output with spaces between byte pairs.
            if (HashOnlyLineRegex.IsMatch(line))
            {
                HashInfo bare = ParseClipboardHash(line);
                if (bare != null)
                {
                    return new ChecksumEntry(bare.Algorithm, bare.AlgorithmName, bare.Hash, null);
                }
            }

            return null;
        }

        private static string CleanChecksumFileName(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }

            string result = value.Trim();
            if (result.Length >= 2 && result[0] == '"' && result[result.Length - 1] == '"')
            {
                result = result.Substring(1, result.Length - 2).Trim();
            }
            return result.Length == 0 ? null : result;
        }

        private static string DecodeChecksumText(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return string.Empty;
            }

            if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
            {
                return new UTF32Encoding(false, true).GetString(bytes, 4, bytes.Length - 4);
            }
            if (bytes.Length >= 4 && bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)
            {
                return new UTF32Encoding(true, true).GetString(bytes, 4, bytes.Length - 4);
            }
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }

            // UTF-16 without BOM (for example, redirected certutil output).
            if (bytes.Length >= 4 && bytes[0] != 0 && bytes[1] == 0 && bytes[2] != 0 && bytes[3] == 0)
            {
                return Encoding.Unicode.GetString(bytes);
            }
            if (bytes.Length >= 4 && bytes[0] == 0 && bytes[1] != 0 && bytes[2] == 0 && bytes[3] != 0)
            {
                return Encoding.BigEndianUnicode.GetString(bytes);
            }

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Default.GetString(bytes);
            }
        }

        /// <summary>
        /// Computes MD5, SHA-1, SHA-256 and SHA-512 in a single read-only pass over the file.
        /// The file is opened with FileShare.Read, so it is never modified and cannot change while it is being hashed.
        /// </summary>
        public static FileHashes ComputeAllHashes(string path, IProgress<double> progress, CancellationToken cancellationToken)
        {
            const int bufferSize = 1024 * 1024;

            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.SequentialScan))
            using (IncrementalHash md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5))
            using (IncrementalHash sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1))
            using (IncrementalHash sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            using (IncrementalHash sha512 = IncrementalHash.CreateHash(HashAlgorithmName.SHA512))
            {
                long total = stream.Length;
                DateTime startLastWriteTimeUtc = File.GetLastWriteTimeUtc(path);
                long processed = 0;
                byte[] buffer = new byte[bufferSize];
                Stopwatch stopwatch = Stopwatch.StartNew();
                long lastReport = -1000;
                int read;

                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    md5.AppendData(buffer, 0, read);
                    sha1.AppendData(buffer, 0, read);
                    sha256.AppendData(buffer, 0, read);
                    sha512.AppendData(buffer, 0, read);
                    processed += read;

                    if (progress != null && (stopwatch.ElapsedMilliseconds - lastReport >= 70 || processed >= total))
                    {
                        lastReport = stopwatch.ElapsedMilliseconds;
                        double percent = total > 0 ? (processed * 100.0 / total) : 100.0;
                        if (percent > 100.0)
                        {
                            percent = 100.0;
                        }
                        progress.Report(percent);
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (stream.Length != total || File.GetLastWriteTimeUtc(path) != startLastWriteTimeUtc)
                {
                    throw new FileChangedException(LanguageManager.Get("App_FileChangedDuringHash"));
                }
                return new FileHashes(
                    ToHex(md5.GetHashAndReset()),
                    ToHex(sha1.GetHashAndReset()),
                    ToHex(sha256.GetHashAndReset()),
                    ToHex(sha512.GetHashAndReset()));
            }
        }

        private static string ToHex(byte[] hashBytes)
        {
            StringBuilder builder = new StringBuilder(hashBytes.Length * 2);
            for (int i = 0; i < hashBytes.Length; i++)
            {
                builder.Append(hashBytes[i].ToString("X2", CultureInfo.InvariantCulture));
            }
            return builder.ToString();
        }

        public static string FormatSize(long bytes)
        {
            string[] units = LanguageManager.IsRussian
                ? new string[] { "Б", "КБ", "МБ", "ГБ", "ТБ" }
                : new string[] { "B", "KB", "MB", "GB", "TB" };
            double value = bytes;
            int unit = 0;

            while (value >= 1024.0 && unit < units.Length - 1)
            {
                value /= 1024.0;
                unit++;
            }

            if (unit == 0)
            {
                return bytes.ToString(CultureInfo.InvariantCulture) + " " + units[0];
            }

            return string.Format(LanguageManager.Culture, "{0:0.##} {1}", value, units[unit]);
        }
    }
}
