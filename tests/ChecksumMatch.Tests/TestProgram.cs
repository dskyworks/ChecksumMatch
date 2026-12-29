using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using ChecksumMatch;
using ChecksumMatch.Configuration;
using ChecksumMatch.Localization;

namespace ChecksumMatch.Tests
{
    internal static class TestProgram
    {
        private const string HashMd5Abc = "900150983cd24fb0d6963f7d28e17f72";
        private const string HashSha1Abc = "a9993e364706816aba3e25717850c26c9cd0d89d";
        private const string HashSha256Abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        private const string HashSha512Abc =
            "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a" +
            "2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f";

        private static int _passed;
        private static int _failed;

        private sealed class ProgressSink : IProgress<double>
        {
            public double Last = -1.0;
            public int Count;

            public void Report(double value)
            {
                Last = value;
                Count++;
            }
        }

        private static int Main()
        {
            Run("parse bare hashes", TestParseBareHashes);
            Run("parse labeled and wrapped hashes", TestParseLabeledAndWrappedHashes);
            Run("parse multiple hashes and labels", TestParseMultipleHashesAndLabels);
            Run("parse certutil spaced hash", TestParseCertutilSpacedHash);
            Run("parse invalid input", TestParseInvalidInput);
            Run("parse long input", TestParseLongInput);
            Run("parse checksum text formats", TestParseChecksumTextFormats);
            Run("parse checksum text edge cases", TestParseChecksumTextEdgeCases);
            Run("parse checksum deduplication", TestParseChecksumDeduplication);
            Run("deduplicate large input", TestDeduplicateLargeInput);
            Run("read checksum file encodings", TestReadChecksumFileEncodings);
            Run("read checksum file extra encodings", TestReadChecksumFileExtraEncodings);
            Run("format file size", TestFormatSize);
            Run("settings store", TestSettingsStore);
            Run("compute hashes for abc", TestComputeHashesAbc);
            Run("compute hashes for empty file", TestComputeHashesEmpty);
            Run("compute hashes errors and cancellation", TestComputeHashesErrorsAndCancellation);

            Console.WriteLine();
            Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + ": " + ex.Message);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception(message);
            }
        }

        private static void AssertEqual(string expected, string actual, string message)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
            {
                throw new Exception(message + " Expected '" + expected + "', got '" + actual + "'.");
            }
        }

        private static string Repeat(string value, int count)
        {
            StringBuilder builder = new StringBuilder(value.Length * count);
            for (int i = 0; i < count; i++)
            {
                builder.Append(value);
            }
            return builder.ToString();
        }

        private static void TestParseBareHashes()
        {
            HashInfo md5 = HashLogic.ParseClipboardHash(HashMd5Abc);
            Assert(md5 != null, "MD5 not parsed.");
            AssertEqual("MD5", md5.Algorithm, "MD5 algorithm.");
            AssertEqual(HashMd5Abc.ToUpperInvariant(), md5.Hash, "MD5 value.");
            Assert(md5.AlgorithmName == HashAlgorithmName.MD5, "MD5 enum.");

            HashInfo sha1 = HashLogic.ParseClipboardHash(HashSha1Abc.ToUpperInvariant());
            Assert(sha1 != null, "SHA-1 not parsed.");
            AssertEqual("SHA-1", sha1.Algorithm, "SHA-1 algorithm.");
            Assert(sha1.AlgorithmName == HashAlgorithmName.SHA1, "SHA-1 enum.");

            HashInfo sha256 = HashLogic.ParseClipboardHash(HashSha256Abc);
            Assert(sha256 != null, "SHA-256 not parsed.");
            AssertEqual("SHA-256", sha256.Algorithm, "SHA-256 algorithm.");
            Assert(sha256.AlgorithmName == HashAlgorithmName.SHA256, "SHA-256 enum.");

            HashInfo sha512 = HashLogic.ParseClipboardHash(HashSha512Abc);
            Assert(sha512 != null, "SHA-512 not parsed.");
            AssertEqual("SHA-512", sha512.Algorithm, "SHA-512 algorithm.");
            Assert(sha512.AlgorithmName == HashAlgorithmName.SHA512, "SHA-512 enum.");
        }

        private static void TestParseLabeledAndWrappedHashes()
        {
            HashInfo labeled = HashLogic.ParseClipboardHash("SHA256: " + HashSha256Abc);
            Assert(labeled != null && labeled.AlgorithmName == HashAlgorithmName.SHA256,
                "Labeled hash not parsed.");

            string wrapped = HashSha256Abc.Substring(0, 32) + "\r\n" + HashSha256Abc.Substring(32);
            HashInfo wrappedInfo = HashLogic.ParseClipboardHash(wrapped);
            Assert(wrappedInfo != null && wrappedInfo.AlgorithmName == HashAlgorithmName.SHA256,
                "Wrapped hash not parsed.");
            AssertEqual(HashSha256Abc.ToUpperInvariant(), wrappedInfo.Hash, "Wrapped hash value.");

            HashInfo withNoise = HashLogic.ParseClipboardHash("abc " + HashSha256Abc);
            Assert(withNoise != null && withNoise.AlgorithmName == HashAlgorithmName.SHA256,
                "Hash after short hex token not parsed.");
        }

        private static void TestParseMultipleHashesAndLabels()
        {
            string text = "MD5: " + HashMd5Abc + "\nSHA256: " + HashSha256Abc;
            HashInfo first = HashLogic.ParseClipboardHash(text);
            Assert(first != null && first.AlgorithmName == HashAlgorithmName.MD5,
                "First hash in multi-hash text not parsed.");
            AssertEqual(HashMd5Abc.ToUpperInvariant(), first.Hash, "First hash value.");

            HashInfo labeled = HashLogic.ParseClipboardHash("checksum = " + HashSha1Abc);
            Assert(labeled != null && labeled.AlgorithmName == HashAlgorithmName.SHA1,
                "Labeled SHA-1 not parsed.");
            AssertEqual(HashSha1Abc.ToUpperInvariant(), labeled.Hash, "Labeled SHA-1 value.");

            string spaced = HashSha512Abc.Substring(0, 64) + "   \r\n" + HashSha512Abc.Substring(64);
            HashInfo spacedInfo = HashLogic.ParseClipboardHash(spaced);
            Assert(spacedInfo != null && spacedInfo.AlgorithmName == HashAlgorithmName.SHA512,
                "Wrapped SHA-512 not parsed.");
            AssertEqual(HashSha512Abc.ToUpperInvariant(), spacedInfo.Hash, "Wrapped SHA-512 value.");
        }

        private static void TestParseCertutilSpacedHash()
        {
            StringBuilder spaced = new StringBuilder();
            for (int i = 0; i < HashSha256Abc.Length; i += 2)
            {
                if (i > 0)
                {
                    spaced.Append(' ');
                }
                spaced.Append(HashSha256Abc.Substring(i, 2));
            }

            HashInfo info = HashLogic.ParseClipboardHash(spaced.ToString());
            Assert(info != null && info.AlgorithmName == HashAlgorithmName.SHA256,
                "Spaced certutil hash not parsed.");
            AssertEqual(HashSha256Abc.ToUpperInvariant(), info.Hash, "Spaced hash value.");
        }

        private static void TestParseInvalidInput()
        {
            Assert(HashLogic.ParseClipboardHash(null) == null, "Null input must return null.");
            Assert(HashLogic.ParseClipboardHash(string.Empty) == null, "Empty input must return null.");
            Assert(HashLogic.ParseClipboardHash("zzzz") == null, "Non-hex input must return null.");
            Assert(HashLogic.ParseClipboardHash(HashSha256Abc.Substring(1)) == null,
                "63-char hash must return null.");
            Assert(HashLogic.ParseClipboardHash("a" + HashMd5Abc) == null,
                "33-hex token must return null.");
        }

        private static void TestParseLongInput()
        {
            string input = Repeat("xyz ", 100000) + HashSha256Abc;
            HashInfo info = HashLogic.ParseClipboardHash(input);
            Assert(info != null && info.AlgorithmName == HashAlgorithmName.SHA256,
                "Hash at the end of long input not parsed.");
        }

        private static void TestParseChecksumTextFormats()
        {
            string gnu = HashSha256Abc + " *file.bin\n";
            List<ChecksumEntry> gnuEntries = HashLogic.ParseChecksumText(gnu);
            Assert(gnuEntries.Count == 1, "GNU line count.");
            AssertEqual(HashSha256Abc.ToUpperInvariant(), gnuEntries[0].Hash, "GNU hash.");
            AssertEqual("file.bin", gnuEntries[0].FileName, "GNU file name.");

            string bsd = "\uFEFFSHA256 (file.bin) = " + HashSha256Abc + "\r\n";
            List<ChecksumEntry> bsdEntries = HashLogic.ParseChecksumText(bsd);
            Assert(bsdEntries.Count == 1, "BSD line count.");
            AssertEqual("file.bin", bsdEntries[0].FileName, "BSD file name.");

            string labeled = "# comment\n; comment\n\nSHA256: " + HashSha256Abc + "\n";
            List<ChecksumEntry> labeledEntries = HashLogic.ParseChecksumText(labeled);
            Assert(labeledEntries.Count == 1, "Labeled line count.");
            Assert(labeledEntries[0].FileName == null, "Labeled line must not have file name.");

            List<ChecksumEntry> empty = HashLogic.ParseChecksumText(string.Empty);
            Assert(empty.Count == 0, "Empty checksum text must produce no entries.");
        }

        private static void TestParseChecksumTextEdgeCases()
        {
            string text = "  # comment\r\n; comment\n" +
                "SHA-256 (dir/my file.bin) = " + HashSha256Abc + "\n" +
                "SHA1=" + HashSha1Abc + "\n" +
                "  " + HashMd5Abc + " *last.bin";
            List<ChecksumEntry> entries = HashLogic.ParseChecksumText(text);
            Assert(entries.Count == 3, "Expected 3 entries, got " + entries.Count + ".");
            AssertEqual("dir/my file.bin", entries[0].FileName, "BSD path with spaces.");
            Assert(entries[1].FileName == null && entries[1].AlgorithmName == HashAlgorithmName.SHA1,
                "Labeled equals entry not parsed.");
            AssertEqual("last.bin", entries[2].FileName, "Last line without newline.");
            AssertEqual(HashMd5Abc.ToUpperInvariant(), entries[2].Hash, "Bare hash value.");
        }

        private static void TestParseChecksumDeduplication()
        {
            string text = HashSha256Abc + " *file.bin\n" +
                          HashSha256Abc.ToUpperInvariant() + " *FILE.BIN\n" +
                          HashMd5Abc + " *other.bin\n";
            List<ChecksumEntry> entries = HashLogic.ParseChecksumText(text);
            Assert(entries.Count == 2, "Duplicate entries must be removed, got " + entries.Count + ".");
            AssertEqual("file.bin", entries[0].FileName, "First unique entry.");
            AssertEqual("other.bin", entries[1].FileName, "Second unique entry.");
        }

        private static void TestDeduplicateLargeInput()
        {
            string line = HashSha256Abc + " *file.bin\n";
            string text = Repeat(line, 12000);
            List<ChecksumEntry> entries = HashLogic.ParseChecksumText(text);
            Assert(entries.Count == 1, "Large duplicate input must collapse to one entry.");
        }

        private static void TestReadChecksumFileEncodings()
        {
            string directory = Path.Combine(Path.GetTempPath(), "ChecksumMatchTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string gnuLine = HashSha256Abc + " *file.bin\n";

                string utf8Path = Path.Combine(directory, "utf8.txt");
                File.WriteAllText(utf8Path, gnuLine, new UTF8Encoding(true));
                List<ChecksumEntry> utf8 = HashLogic.ReadChecksumFile(utf8Path);
                Assert(utf8.Count == 1 && utf8[0].FileName == "file.bin", "UTF-8 BOM file not parsed.");

                string utf16Path = Path.Combine(directory, "utf16.txt");
                File.WriteAllText(utf16Path, gnuLine, Encoding.Unicode);
                List<ChecksumEntry> utf16 = HashLogic.ReadChecksumFile(utf16Path);
                Assert(utf16.Count == 1 && utf16[0].FileName == "file.bin", "UTF-16 file not parsed.");

                string utf16BePath = Path.Combine(directory, "utf16be.txt");
                File.WriteAllText(utf16BePath, gnuLine, Encoding.BigEndianUnicode);
                List<ChecksumEntry> utf16Be = HashLogic.ReadChecksumFile(utf16BePath);
                Assert(utf16Be.Count == 1 && utf16Be[0].FileName == "file.bin", "UTF-16 BE file not parsed.");

                StringBuilder spaced = new StringBuilder();
                for (int i = 0; i < HashSha256Abc.Length; i += 2)
                {
                    if (i > 0)
                    {
                        spaced.Append(' ');
                    }
                    spaced.Append(HashSha256Abc.Substring(i, 2).ToUpperInvariant());
                }
                string noBomPath = Path.Combine(directory, "certutil.txt");
                File.WriteAllBytes(noBomPath, Encoding.Unicode.GetBytes(spaced.ToString()));
                List<ChecksumEntry> noBom = HashLogic.ReadChecksumFile(noBomPath);
                Assert(noBom.Count == 1 && noBom[0].AlgorithmName == HashAlgorithmName.SHA256,
                    "UTF-16 without BOM certutil output not parsed.");
            }
            finally
            {
                try { Directory.Delete(directory, true); } catch { }
            }
        }

        private static void TestReadChecksumFileExtraEncodings()
        {
            string directory = Path.Combine(Path.GetTempPath(), "ChecksumMatchTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string gnuLine = HashSha256Abc + " *file.bin\n";

                string utf32LePath = Path.Combine(directory, "utf32le.txt");
                File.WriteAllText(utf32LePath, gnuLine, new UTF32Encoding(false, true));
                List<ChecksumEntry> utf32Le = HashLogic.ReadChecksumFile(utf32LePath);
                Assert(utf32Le.Count == 1 && utf32Le[0].FileName == "file.bin", "UTF-32 LE file not parsed.");

                string utf32BePath = Path.Combine(directory, "utf32be.txt");
                File.WriteAllText(utf32BePath, gnuLine, new UTF32Encoding(true, true));
                List<ChecksumEntry> utf32Be = HashLogic.ReadChecksumFile(utf32BePath);
                Assert(utf32Be.Count == 1 && utf32Be[0].FileName == "file.bin", "UTF-32 BE file not parsed.");

                string utf8NoBomPath = Path.Combine(directory, "utf8nobom.txt");
                File.WriteAllText(utf8NoBomPath, gnuLine, new UTF8Encoding(false));
                List<ChecksumEntry> utf8NoBom = HashLogic.ReadChecksumFile(utf8NoBomPath);
                Assert(utf8NoBom.Count == 1 && utf8NoBom[0].FileName == "file.bin",
                    "UTF-8 without BOM file not parsed.");

                string invalidPath = Path.Combine(directory, "invalid.bin");
                File.WriteAllBytes(invalidPath, new byte[] { 0x80, 0x81, 0x82, 0xFF });
                List<ChecksumEntry> invalid = HashLogic.ReadChecksumFile(invalidPath);
                Assert(invalid != null && invalid.Count == 0, "Invalid bytes must yield no entries without throwing.");
            }
            finally
            {
                try { Directory.Delete(directory, true); } catch { }
            }
        }

        private static void TestFormatSize()
        {
            AssertEqual(LanguageManager.IsRussian ? "0 Б" : "0 B", HashLogic.FormatSize(0), "Zero bytes.");
            AssertEqual(LanguageManager.IsRussian ? "1 КБ" : "1 KB", HashLogic.FormatSize(1024), "Kilobytes.");
            AssertEqual(LanguageManager.IsRussian ? "1,5 МБ" : "1.5 MB",
                HashLogic.FormatSize(1536 * 1024), "Fractional megabytes.");
            AssertEqual(LanguageManager.IsRussian ? "1 ТБ" : "1 TB",
                HashLogic.FormatSize(1024L * 1024 * 1024 * 1024), "Terabytes.");
        }

        private static void TestSettingsStore()
        {
            string directory = Path.Combine(Path.GetTempPath(), "ChecksumMatchSettings_" + Guid.NewGuid().ToString("N"));
            SettingsStore.SettingsDirectoryOverride = directory;
            try
            {
                Assert(SettingsStore.GetValue(null) == null, "Null key must return null.");
                Assert(SettingsStore.GetValue("theme") == null, "Missing setting must return null.");

                SettingsStore.SetValue("theme", "dark");
                AssertEqual("dark", SettingsStore.GetValue("theme"), "Stored setting.");
                SettingsStore.SetValue("theme", "light");
                AssertEqual("light", SettingsStore.GetValue("theme"), "Updated setting.");
                Assert(File.Exists(SettingsStore.SettingsPath), "Settings file must exist.");

                string[] lines = File.ReadAllLines(SettingsStore.SettingsPath, Encoding.UTF8);
                int themeLines = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].StartsWith("theme=", StringComparison.Ordinal))
                    {
                        themeLines++;
                    }
                }
                Assert(themeLines == 1, "Theme key must not be duplicated.");

                SettingsStore.SetValue("language", "ru\ninjected");
                AssertEqual("ru injected", SettingsStore.GetValue("language"),
                    "Newlines in values must be sanitized.");
                Assert(!File.ReadAllText(SettingsStore.SettingsPath).Contains("\ninjected"),
                    "Value must not create a new settings line.");

                SettingsStore.SetValue("bad\nkey", "value");
                Assert(SettingsStore.GetValue("bad\nkey") == null, "Invalid key must be ignored.");
                Assert(File.ReadAllLines(SettingsStore.SettingsPath, Encoding.UTF8).Length == 2,
                    "Invalid key must not be written.");
            }
            finally
            {
                SettingsStore.SettingsDirectoryOverride = null;
                try
                {
                    if (Directory.Exists(directory))
                    {
                        Directory.Delete(directory, true);
                    }
                }
                catch { }
            }
        }

        private static void TestComputeHashesAbc()
        {
            string directory = Path.Combine(Path.GetTempPath(), "ChecksumMatchTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string path = Path.Combine(directory, "abc.txt");
                File.WriteAllText(path, "abc", new UTF8Encoding(false));
                ProgressSink progress = new ProgressSink();
                FileHashes hashes = HashLogic.ComputeAllHashes(path, progress, CancellationToken.None);
                Assert(string.Equals(hashes.Md5, HashMd5Abc, StringComparison.OrdinalIgnoreCase), "MD5 mismatch.");
                Assert(string.Equals(hashes.Sha1, HashSha1Abc, StringComparison.OrdinalIgnoreCase), "SHA-1 mismatch.");
                Assert(string.Equals(hashes.Sha256, HashSha256Abc, StringComparison.OrdinalIgnoreCase), "SHA-256 mismatch.");
                Assert(string.Equals(hashes.Sha512, HashSha512Abc, StringComparison.OrdinalIgnoreCase), "SHA-512 mismatch.");
                Assert(progress.Count >= 1 && progress.Last == 100.0, "Progress must report 100%.");
            }
            finally
            {
                try { Directory.Delete(directory, true); } catch { }
            }
        }

        private static void TestComputeHashesEmpty()
        {
            string directory = Path.Combine(Path.GetTempPath(), "ChecksumMatchTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string path = Path.Combine(directory, "empty.bin");
                File.WriteAllBytes(path, new byte[0]);
                FileHashes hashes = HashLogic.ComputeAllHashes(path, null, CancellationToken.None);
                Assert(string.Equals(hashes.Md5, "d41d8cd98f00b204e9800998ecf8427e", StringComparison.OrdinalIgnoreCase),
                    "Empty file MD5 mismatch.");
                Assert(string.Equals(hashes.Sha256, "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
                    StringComparison.OrdinalIgnoreCase), "Empty file SHA-256 mismatch.");
            }
            finally
            {
                try { Directory.Delete(directory, true); } catch { }
            }
        }

        private static void TestComputeHashesErrorsAndCancellation()
        {
            string missing = Path.Combine(Path.GetTempPath(), "ChecksumMatchTests_" + Guid.NewGuid().ToString("N") + ".bin");
            bool threwIo = false;
            try
            {
                HashLogic.ComputeAllHashes(missing, null, CancellationToken.None);
            }
            catch (IOException)
            {
                threwIo = true;
            }
            Assert(threwIo, "Missing file must throw IOException.");

            string directory = Path.Combine(Path.GetTempPath(), "ChecksumMatchTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string path = Path.Combine(directory, "abc.txt");
                File.WriteAllText(path, "abc");
                CancellationTokenSource cts = new CancellationTokenSource();
                cts.Cancel();
                bool canceled = false;
                try
                {
                    HashLogic.ComputeAllHashes(path, null, cts.Token);
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                }
                Assert(canceled, "Canceled token must throw OperationCanceledException.");
            }
            finally
            {
                try { Directory.Delete(directory, true); } catch { }
            }
        }
    }
}
