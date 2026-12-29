using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ChecksumMatch.Localization;
using Microsoft.Win32;

namespace ChecksumMatch
{
    public partial class HomeView : UserControl
    {
        private const string GlyphSearch = "M4,10.5 A6.5,6.5 0 1 1 17,10.5 A6.5,6.5 0 1 1 4,10.5 M15.2,15.2 L20.5,20.5";
        private const string GlyphClock = "M3,12 A9,9 0 1 1 21,12 A9,9 0 1 1 3,12 M12,7.5 L12,12 L15.5,14";
        private const string GlyphAlert = "M12,4 L21,19.5 L3,19.5 Z M12,9.5 L12,14 M12,16.8 L12,17";
        private const string GlyphCheck = "M5,12.5 L10,17.5 L19,7.5";
        private const string GlyphCross = "M7,7 L17,17 M17,7 L7,17";

        private const int MaxHashInputLength = 4096;
        private const long ChecksumSniffMaxBytes = 1024 * 1024;
        private const long MaxTotalSniffBytes = 32L * 1024 * 1024;
        private const int MaxSniffedChecksumFiles = 64;

        private static readonly string[] ChecksumFileExtensions = new string[]
        {
            ".md5", ".sha1", ".sha256", ".sha512", ".sha", ".sum", ".sums", ".checksum", ".checksums"
        };

        private enum VisualState
        {
            Neutral,
            Computing,
            Success,
            Danger,
            Warning
        }

        private sealed class DroppedFileInfo
        {
            public string Path;
            public bool HasChecksumExtension;
            public List<ChecksumEntry> Entries;

            public bool HasEntries
            {
                get { return Entries != null && Entries.Count > 0; }
            }

            public bool IsChecksumCandidate
            {
                get { return HasChecksumExtension || HasEntries; }
            }
        }

        private string _pendingInitialPath;
        private string _currentPath;
        private string _computedHash;
        private FileHashes _fileHashes;
        private bool _showFileHashes;
        private List<ChecksumEntry> _loadedChecksums;
        private string _checksumSourcePath;
        private bool _checksumNoticeVisible;
        private int _checksumFileLoadVersion;
        private List<MultiFileResult> _multiResults;
        private CancellationTokenSource _multiCts;
        private DispatcherTimer _copyResetTimer;
        private DispatcherTimer _hashChangeTimer;
        private bool _suppressHashInputEvents = true;
        private string _clipboardReadError;
        private int _dropSniffVersion;
        private int _dragFeedbackVersion;
        private string _dragCandidatePath;
        private int _dragCandidateVersion;
        private bool _dragCandidateResolved;
        private bool _dragCandidateIsChecksum;
        private FrameworkElement _dragHoverTarget;
        private bool _dragHoverMultiple;

        public HomeView()
        {
            InitializeComponent();
            DataObject.AddPastingHandler(HashInput, HashInput_Pasting);
            UpdatePlaceholderVisibility();
        }

        public void Initialize(string initialPath)
        {
            _pendingInitialPath = initialPath;
        }

        public void RefreshLanguageState()
        {
            if (!IsLoaded)
            {
                return;
            }

            UpdateChecksumNoticeUi();
            UpdateChecksumFileLink();
            HideChecksumStatus();

            if (_multiResults != null)
            {
                RefreshMultiLanguageState();
            }
            else
            {
                ResetToEmptyState();
            }
        }

        public void RefreshThemeState()
        {
            if (_multiResults == null)
            {
                return;
            }
            for (int i = 0; i < _multiResults.Count; i++)
            {
                _multiResults[i].RefreshTheme();
            }
        }

        private async void HomeView_Loaded(object sender, RoutedEventArgs e)
        {
            _suppressHashInputEvents = false;

            string initialPath = _pendingInitialPath;
            _pendingInitialPath = null;
            bool fromContextMenu = !string.IsNullOrEmpty(initialPath);
            string prefillText = null;

            if (fromContextMenu)
            {
                prefillText = await TryGetClipboardTextAsync();
                _clipboardReadError = prefillText == null
                    ? LanguageManager.Get("App_ClipboardBusyError")
                    : null;
            }

            if (!IsLoaded)
            {
                return;
            }

            _suppressHashInputEvents = true;
            string initialText = string.Empty;
            if (fromContextMenu && prefillText != null)
            {
                HashInfo clipboardHash = ParseHashText(prefillText);
                if (clipboardHash != null)
                {
                    initialText = clipboardHash.Hash;
                }
            }
            HashInput.Text = initialText;
            _suppressHashInputEvents = false;
            UpdatePlaceholderVisibility();

            if (fromContextMenu)
            {
                SelectFile(initialPath);
            }
            else
            {
                ResetToEmptyState();
                HashInput.Focus();
            }
        }

        private void HomeView_Unloaded(object sender, RoutedEventArgs e)
        {
            CancelMulti();
            StopHashChangeTimer();
            ResetDragCandidateFeedback();
            if (_copyResetTimer != null)
            {
                _copyResetTimer.Stop();
            }
        }

        private void UpdatePlaceholderVisibility()
        {
            if (HashInput == null || HashInputPlaceholder == null)
            {
                return;
            }

            HashInputPlaceholder.Visibility = string.IsNullOrWhiteSpace(HashInput.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void SetHashInputText(string text)
        {
            bool previous = _suppressHashInputEvents;
            _suppressHashInputEvents = true;
            try
            {
                HashInput.Text = text ?? string.Empty;
            }
            finally
            {
                _suppressHashInputEvents = previous;
            }
            UpdatePlaceholderVisibility();
        }

        private void HashInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (HashInput == null || HashInputPlaceholder == null)
            {
                return;
            }

            UpdatePlaceholderVisibility();

            if (_suppressHashInputEvents)
            {
                return;
            }

            _clipboardReadError = null;
            _loadedChecksums = null;
            HideChecksumNotice();
            HideChecksumStatus();
            ScheduleHashRecheck();
        }

        private void HashInput_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            string text = null;
            try
            {
                if (e.DataObject.GetDataPresent(DataFormats.UnicodeText))
                {
                    text = e.DataObject.GetData(DataFormats.UnicodeText) as string;
                }
                else if (e.DataObject.GetDataPresent(DataFormats.Text))
                {
                    text = e.DataObject.GetData(DataFormats.Text) as string;
                }
            }
            catch
            {
                text = null;
            }

            HashInfo info = ParseHashText(text);
            if (info == null)
            {
                e.CancelCommand();
                return;
            }

            DataObject dataObject = new DataObject();
            dataObject.SetText(info.Hash);
            e.DataObject = dataObject;
            e.FormatToApply = DataFormats.UnicodeText;
        }

        private void ScheduleHashRecheck()
        {
            if (_hashChangeTimer == null)
            {
                _hashChangeTimer = new DispatcherTimer();
                _hashChangeTimer.Interval = TimeSpan.FromMilliseconds(350);
                _hashChangeTimer.Tick += delegate
                {
                    _hashChangeTimer.Stop();
                    RecheckFromHashInput();
                };
            }

            _hashChangeTimer.Stop();
            _hashChangeTimer.Start();
        }

        private void StopHashChangeTimer()
        {
            if (_hashChangeTimer != null)
            {
                _hashChangeTimer.Stop();
            }
        }

        private void RecheckFromHashInput()
        {
            RefreshComparisonForCurrentInput();
        }

        private void RefreshComparisonForCurrentInput()
        {
            if (_multiResults != null)
            {
                ApplyMultiComparisonFromHashes();
                return;
            }

            ShowNoFileState();
        }

        private static HashInfo ParseHashText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }
            if (text.Length > MaxHashInputLength)
            {
                text = text.Substring(0, MaxHashInputLength);
            }
            return HashLogic.ParseClipboardHash(text);
        }

        private HashInfo ParseHashInputText()
        {
            return ParseHashText(HashInput != null ? HashInput.Text : null);
        }

        private void ResetToEmptyState()
        {
            ClearMultiMode();
            ResetCopyLabel();
            _currentPath = null;
            _computedHash = null;

            FileNameText.Text = LanguageManager.Get("App_NoFile");
            FileNameText.ToolTip = null;
            FilePathText.Text = LanguageManager.Get("App_DropFileHint");
            FilePathText.ToolTip = null;
            FileMetaText.Visibility = Visibility.Collapsed;
            HideFileHashes();

            ShowNoFileState();
        }

        private void ShowNoFileState()
        {
            _computedHash = null;
            HideFileHashes();
            ResetCopyLabel();
            CopyButton.IsEnabled = false;
            RecheckButton.IsEnabled = false;

            string text = HashInput.Text ?? string.Empty;

            if (string.IsNullOrWhiteSpace(text))
            {
                AlgorithmBadge.Visibility = Visibility.Collapsed;
                HintPanel.Visibility = Visibility.Visible;

                if (!string.IsNullOrEmpty(_clipboardReadError))
                {
                    HintTitle.Text = LanguageManager.Get("App_WhatCanDo");
                    HintText.Text = LanguageManager.Get("App_ClipboardRetryHint");
                    ApplyVisualState(
                        VisualState.Warning,
                        LanguageManager.Get("App_ClipboardUnavailable"),
                        LanguageManager.Get("App_ClipboardBusyError"));
                }
                else
                {
                    HintTitle.Text = LanguageManager.Get("App_HintTitleSupported");
                    HintText.Text = LanguageManager.Get("App_HintSupportedText");
                    ApplyVisualState(
                        VisualState.Neutral,
                        LanguageManager.Get("App_StatusInitialTitle"),
                        LanguageManager.Get("App_StatusInitialSubtitle"));
                }
                return;
            }

            HashInfo info = ParseHashText(text);
            if (info != null)
            {
                AlgorithmBadge.Visibility = Visibility.Visible;
                AlgorithmText.Text = info.Algorithm;
                HintPanel.Visibility = Visibility.Visible;
                string title = LanguageManager.Format("App_HashDetected", info.Algorithm);
                HintTitle.Text = title;
                HintText.Text = LanguageManager.Get("App_HashDetectedHint");
                ApplyVisualState(
                    VisualState.Neutral,
                    title,
                    LanguageManager.Get("App_HashDetectedSubtitle"));
            }
            else
            {
                AlgorithmBadge.Visibility = Visibility.Collapsed;
                HintPanel.Visibility = Visibility.Visible;
                HintTitle.Text = LanguageManager.Get("App_FieldRequirementsTitle");
                HintText.Text = LanguageManager.Get("App_FieldRequirementsHint");
                ApplyVisualState(
                    VisualState.Warning,
                    LanguageManager.Get("App_InvalidHashTitle"),
                    LanguageManager.Get("App_InvalidHashPasteSubtitle"));
            }
        }

        private void ApplyVisualState(VisualState state, string title, string subtitle)
        {
            ApplyVisualStateCore(state, StatusCircle, StatusGlyph, StatusTitle, StatusSubtitle, title, subtitle);
        }

        private void ApplyMultiVisualState(VisualState state, string title, string subtitle)
        {
            ApplyVisualStateCore(state, MultiStatusCircle, MultiStatusGlyph, MultiStatusTitle, MultiStatusSubtitle, title, subtitle);
        }

        private static void ApplyVisualStateCore(
            VisualState state,
            System.Windows.Shapes.Ellipse circle,
            System.Windows.Shapes.Path glyph,
            TextBlock titleBlock,
            TextBlock subtitleBlock,
            string title,
            string subtitle)
        {
            titleBlock.Text = title;
            subtitleBlock.Text = subtitle;

            switch (state)
            {
                case VisualState.Computing:
                    circle.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "StatusComputingCircleBrush");
                    glyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "StatusComputingGlyphBrush");
                    glyph.Data = Geometry.Parse(GlyphClock);
                    break;
                case VisualState.Success:
                    circle.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "StatusSuccessCircleBrush");
                    glyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "StatusSuccessGlyphBrush");
                    glyph.Data = Geometry.Parse(GlyphCheck);
                    break;
                case VisualState.Danger:
                    circle.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "StatusDangerCircleBrush");
                    glyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "StatusDangerGlyphBrush");
                    glyph.Data = Geometry.Parse(GlyphCross);
                    break;
                case VisualState.Warning:
                    circle.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "StatusWarningCircleBrush");
                    glyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "StatusWarningGlyphBrush");
                    glyph.Data = Geometry.Parse(GlyphAlert);
                    break;
                default:
                    circle.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "StatusNeutralCircleBrush");
                    glyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "StatusNeutralGlyphBrush");
                    glyph.Data = Geometry.Parse(GlyphSearch);
                    break;
            }
        }

        private void ResetCopyLabel()
        {
            if (_copyResetTimer != null)
            {
                _copyResetTimer.Stop();
            }
            if (CopyButtonLabel != null)
            {
                CopyButtonLabel.Text = LanguageManager.Get("App_CopyComputedHash");
            }
        }

        private void StartCopyResetTimer()
        {
            if (_copyResetTimer == null)
            {
                _copyResetTimer = new DispatcherTimer();
                _copyResetTimer.Interval = TimeSpan.FromMilliseconds(1700);
                _copyResetTimer.Tick += delegate
                {
                    _copyResetTimer.Stop();
                    CopyButtonLabel.Text = LanguageManager.Get("App_CopyComputedHash");
                };
            }
            _copyResetTimer.Stop();
            _copyResetTimer.Start();
        }

        private void ShowFileCard(string path, FileInfo info)
        {
            string fileName = path;
            try
            {
                string name = Path.GetFileName(path);
                if (!string.IsNullOrEmpty(name))
                {
                    fileName = name;
                }
            }
            catch { }

            FileNameText.Text = fileName;
            FileNameText.ToolTip = null;
            SetSingleFilePathLink(path);
            FilePathText.ToolTip = null;

            if (info != null)
            {
                FileMetaText.Text = MultiFileResult.FormatFileMeta(info.Length, info.LastWriteTime);
                FileMetaText.Visibility = Visibility.Visible;
            }
            else
            {
                FileMetaText.Visibility = Visibility.Collapsed;
            }
        }

        private void SetFileHashTextBrush(string resourceKey)
        {
            FileHashMd5.SetResourceReference(TextElement.ForegroundProperty, resourceKey);
            FileHashSha1.SetResourceReference(TextElement.ForegroundProperty, resourceKey);
            FileHashSha256.SetResourceReference(TextElement.ForegroundProperty, resourceKey);
            FileHashSha512.SetResourceReference(TextElement.ForegroundProperty, resourceKey);
        }

        private void ToggleFileHashes_Click(object sender, RoutedEventArgs e)
        {
            _showFileHashes = !_showFileHashes;
            UpdateFileHashesUi();
        }

        private void UpdateFileHashesUi()
        {
            bool hasFile = !string.IsNullOrEmpty(_currentPath);
            if (ToggleHashesButton != null)
            {
                ToggleHashesButton.Visibility = hasFile ? Visibility.Visible : Visibility.Collapsed;
                string label = LanguageManager.Get(_showFileHashes ? "App_HideFileHashes" : "App_ShowFileHashes");
                ToggleHashesLabel.Text = label;
                ToggleHashesGlyph.Text = _showFileHashes ? "\uE70E" : "\uE70D";
                System.Windows.Automation.AutomationProperties.SetName(ToggleHashesButton, label);
            }
            if (FileHashesPanel != null)
            {
                FileHashesPanel.Visibility = hasFile && _showFileHashes ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void ShowFileHashesPlaceholder()
        {
            _fileHashes = null;
            string placeholder = LanguageManager.Get("App_ComputingPlaceholder");
            FileHashMd5.Text = placeholder;
            FileHashSha1.Text = placeholder;
            FileHashSha256.Text = placeholder;
            FileHashSha512.Text = placeholder;
            SetFileHashTextBrush("TertiaryTextBrush");
            UpdateFileHashesUi();
        }

        private void ShowFileHashes(FileHashes hashes)
        {
            if (hashes == null)
            {
                HideFileHashes();
                return;
            }

            _fileHashes = hashes;
            FileHashMd5.Text = hashes.Md5;
            FileHashSha1.Text = hashes.Sha1;
            FileHashSha256.Text = hashes.Sha256;
            FileHashSha512.Text = hashes.Sha512;
            SetFileHashTextBrush("TertiaryTextBrush");
            UpdateFileHashesUi();
        }

        private void HideFileHashes()
        {
            _fileHashes = null;
            if (FileHashesPanel != null)
            {
                FileHashesPanel.Visibility = Visibility.Collapsed;
            }
            if (ToggleHashesButton != null)
            {
                ToggleHashesButton.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateChecksumNoticeUi()
        {
            if (ChecksumNoticePanel == null)
            {
                return;
            }

            bool visible = _checksumNoticeVisible && _loadedChecksums != null;
            ChecksumNoticePanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowChecksumStatus(string message)
        {
            if (ChecksumStatusText == null)
            {
                return;
            }
            ChecksumStatusText.Text = message;
            ChecksumStatusText.Visibility = Visibility.Visible;
        }

        private void HideChecksumStatus()
        {
            if (ChecksumStatusText != null)
            {
                ChecksumStatusText.Visibility = Visibility.Collapsed;
            }
        }

        private void ShowChecksumNotice(List<ChecksumEntry> entries)
        {
            _checksumNoticeVisible = true;
            _loadedChecksums = entries;
            ChecksumListItems.ItemsSource = null;
            ChecksumListItems.ItemsSource = entries;
            UpdateChecksumNoticeUi();
        }

        private void HideChecksumNotice()
        {
            _checksumFileLoadVersion++;
            _checksumNoticeVisible = false;
            _checksumSourcePath = null;
            if (ChecksumListItems != null)
            {
                ChecksumListItems.ItemsSource = null;
            }
            UpdateChecksumNoticeUi();
            UpdateChecksumFileLink();
        }

        private void UpdateChecksumFileLink()
        {
            if (ChecksumFileLink == null)
            {
                return;
            }

            ChecksumFileLink.Inlines.Clear();
            if (string.IsNullOrEmpty(_checksumSourcePath))
            {
                ChecksumFileLink.Visibility = Visibility.Collapsed;
                if (ChecksumFileHint != null)
                {
                    ChecksumFileHint.Visibility = Visibility.Visible;
                }
                if (ChecksumFileMeta != null)
                {
                    ChecksumFileMeta.Visibility = Visibility.Collapsed;
                }
                return;
            }

            if (ChecksumFileHint != null)
            {
                ChecksumFileHint.Visibility = Visibility.Collapsed;
            }
            string displayPath = TrimPathToWidth(_checksumSourcePath, ChecksumFileLink.ActualWidth, ChecksumFileLink);
            ChecksumFileLink.Inlines.Add(CreateFileLocationLink(displayPath, _checksumSourcePath));
            ChecksumFileLink.Visibility = Visibility.Visible;
            if (ChecksumFileMeta != null)
            {
                try
                {
                    FileInfo info = new FileInfo(_checksumSourcePath);
                    if (info.Exists)
                    {
                        ChecksumFileMeta.Text = MultiFileResult.FormatFileMeta(info.Length, info.LastWriteTime);
                        ChecksumFileMeta.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        ChecksumFileMeta.Visibility = Visibility.Collapsed;
                    }
                }
                catch
                {
                    ChecksumFileMeta.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void ChecksumFileLink_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!e.WidthChanged || string.IsNullOrEmpty(_checksumSourcePath))
            {
                return;
            }
            UpdateChecksumFileLink();
        }

        private void SetSingleFilePathLink(string path)
        {
            FilePathText.Inlines.Clear();
            string displayPath = TrimPathToWidth(path, FilePathText.ActualWidth, FilePathText);
            FilePathText.Inlines.Add(CreateFileLocationLink(displayPath, path));
        }

        private void FilePathText_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!e.WidthChanged || string.IsNullOrEmpty(_currentPath))
            {
                return;
            }
            if (_multiResults == null || _multiResults.Count == 1)
            {
                SetSingleFilePathLink(_currentPath);
            }
        }

        private static double MeasureTextWidth(string text, TextBlock reference)
        {
            if (string.IsNullOrEmpty(text) || reference == null)
            {
                return 0;
            }
            Typeface typeface = new Typeface(reference.FontFamily, reference.FontStyle, reference.FontWeight, reference.FontStretch);
            double pixelsPerDip = 1.0;
            try
            {
                pixelsPerDip = VisualTreeHelper.GetDpi(reference).PixelsPerDip;
            }
            catch { }
            FormattedText formatted = new FormattedText(
                text,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                typeface,
                reference.FontSize,
                Brushes.Black,
                pixelsPerDip);
            return formatted.WidthIncludingTrailingWhitespace;
        }

        private static string TrimPathToWidth(string path, double maxWidth, TextBlock reference)
        {
            if (string.IsNullOrEmpty(path) || maxWidth <= 0 || reference == null)
            {
                return path;
            }
            if (MeasureTextWidth(path, reference) <= maxWidth)
            {
                return path;
            }

            const string ellipsis = "…";
            int low = 0;
            int high = path.Length;
            while (low < high)
            {
                int mid = (low + high) / 2;
                string candidate = ellipsis + path.Substring(mid);
                if (MeasureTextWidth(candidate, reference) <= maxWidth)
                {
                    high = mid;
                }
                else
                {
                    low = mid + 1;
                }
            }
            return low < path.Length ? ellipsis + path.Substring(low) : ellipsis;
        }

        private void ApplyChecksumEntry(ChecksumEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            StopHashChangeTimer();
            _clipboardReadError = null;
            HideChecksumStatus();
            SetHashInputText(entry.Hash);
            HashInput.CaretIndex = HashInput.Text.Length;
            RefreshComparisonForCurrentInput();
        }

        private async void HandleChecksumFile(string path)
        {
            StopHashChangeTimer();
            HideChecksumStatus();
            HideChecksumNotice();
            _loadedChecksums = null;
            int version = ++_checksumFileLoadVersion;

            List<ChecksumEntry> entries;
            try
            {
                entries = await Task.Run(() => HashLogic.ReadChecksumFile(path));
            }
            catch (Exception ex)
            {
                if (version != _checksumFileLoadVersion)
                {
                    return;
                }
                string details = ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is UnauthorizedAccessException
                    ? GetFriendlyFileError(ex)
                    : ex.Message;
                ShowChecksumStatus(LanguageManager.Format("App_ChecksumFileReadError", details));
                if (_multiResults != null)
                {
                    ApplyMultiComparisonFromHashes();
                }
                return;
            }

            if (version != _checksumFileLoadVersion)
            {
                return;
            }

            string sourceName = path;
            try
            {
                string name = Path.GetFileName(path);
                if (!string.IsNullOrEmpty(name))
                {
                    sourceName = name;
                }
            }
            catch { }

            if (entries == null || entries.Count == 0)
            {
                ShowChecksumStatus(LanguageManager.Format("App_ChecksumFileEmpty", sourceName));
                if (_multiResults != null)
                {
                    ApplyMultiComparisonFromHashes();
                }
                return;
            }

            _loadedChecksums = entries;
            _checksumSourcePath = path;
            HideChecksumStatus();
            UpdateChecksumFileLink();

            ShowChecksumNotice(entries);

            if (entries.Count == 1)
            {
                ApplyChecksumEntry(entries[0]);
                return;
            }

            if (_multiResults != null)
            {
                ApplyMultiComparisonFromHashes();
            }
        }

        private void TryApplyMatchingLoadedChecksum()
        {
            if (_loadedChecksums == null || _loadedChecksums.Count == 0 || string.IsNullOrEmpty(_currentPath))
            {
                return;
            }

            ChecksumEntry match = FindMatchingChecksum(_loadedChecksums, _currentPath);
            if (match == null)
            {
                return;
            }

            _clipboardReadError = null;
            HideChecksumStatus();
            SetHashInputText(match.Hash);
        }

        private static ChecksumEntry FindMatchingChecksum(List<ChecksumEntry> entries, string targetPath)
        {
            if (entries == null || string.IsNullOrEmpty(targetPath))
            {
                return null;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (EntryMatchesPath(entries[i], targetPath))
                {
                    return entries[i];
                }
            }

            return null;
        }

        private static bool EntryMatchesPath(ChecksumEntry entry, string targetPath)
        {
            if (entry == null || string.IsNullOrEmpty(entry.FileName) || string.IsNullOrEmpty(targetPath))
            {
                return false;
            }

            string targetName;
            try
            {
                targetName = Path.GetFileName(targetPath);
            }
            catch
            {
                return false;
            }
            if (string.IsNullOrEmpty(targetName))
            {
                return false;
            }

            string candidate = entry.FileName.Trim();
            if (candidate.Length >= 2 && candidate[0] == '"' && candidate[candidate.Length - 1] == '"')
            {
                candidate = candidate.Substring(1, candidate.Length - 2).Trim();
            }
            try
            {
                candidate = Path.GetFileName(candidate.Replace('/', '\\'));
            }
            catch { }

            return string.Equals(candidate, targetName, StringComparison.OrdinalIgnoreCase);
        }

        private void SelectFile(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            List<string> paths = new List<string>();
            paths.Add(path);
            StartMultiMode(paths, null, true);
        }

        private static string GetFriendlyFileError(Exception ex)
        {
            if (ex is FileNotFoundException)
            {
                return LanguageManager.Get("App_FileNotFound");
            }
            if (ex is DirectoryNotFoundException)
            {
                return LanguageManager.Get("App_FolderNotFound");
            }
            if (ex is UnauthorizedAccessException)
            {
                return LanguageManager.Get("App_AccessDenied");
            }
            if (ex is FileChangedException)
            {
                return LanguageManager.Get("App_FileChangedDuringHash");
            }
            if (ex is IOException)
            {
                return LanguageManager.Format("App_ReadFileFailed", ex.Message);
            }
            return LanguageManager.Format("App_ReadFileError", ex.Message);
        }

        private static int FirstDifferenceIndex(string left, string right)
        {
            if (left == null || right == null)
            {
                return 0;
            }
            int length = Math.Min(left.Length, right.Length);
            for (int i = 0; i < length; i++)
            {
                if (char.ToUpperInvariant(left[i]) != char.ToUpperInvariant(right[i]))
                {
                    return i;
                }
            }
            return left.Length == right.Length ? -1 : length;
        }

        private static async Task<string> TryGetClipboardTextAsync()
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                string text = null;
                try
                {
                    text = Clipboard.GetText();
                }
                catch (Exception)
                {
                    text = null;
                }

                if (text != null)
                {
                    return text;
                }
                if (attempt < 5)
                {
                    await Task.Delay(35);
                }
            }
            return null;
        }

        private static async Task<bool> TrySetClipboardTextAsync(string text)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return true;
                }
                catch (Exception)
                {
                }
                if (attempt < 5)
                {
                    await Task.Delay(35);
                }
            }
            return false;
        }

        private void ChooseFile_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Title = LanguageManager.Get("App_OpenFileDialogTitle");
            dialog.Filter = LanguageManager.Get("App_AllFilesFilter");
            dialog.CheckFileExists = true;
            dialog.Multiselect = false;

            Window owner = Window.GetWindow(this);
            if (owner != null ? dialog.ShowDialog(owner) == true : dialog.ShowDialog() == true)
            {
                SelectFile(dialog.FileName);
            }
        }

        private void Recheck_Click(object sender, RoutedEventArgs e)
        {
            StopHashChangeTimer();
            if (_multiResults != null)
            {
                ComputeMultiFilesAsync();
                return;
            }
            ShowNoFileState();
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            StopHashChangeTimer();
            ClearMultiMode();
            ResetCopyLabel();

            _currentPath = null;
            _computedHash = null;
            _clipboardReadError = null;
            _loadedChecksums = null;
            _showFileHashes = false;

            HideChecksumNotice();
            HideChecksumStatus();
            HideFileHashes();

            FileNameText.Text = LanguageManager.Get("App_NoFile");
            FileNameText.ToolTip = null;
            FilePathText.Text = LanguageManager.Get("App_DropFileHint");
            FilePathText.ToolTip = null;
            FileMetaText.Visibility = Visibility.Collapsed;

            SetHashInputText(string.Empty);
            ShowNoFileState();
            HashInput.CaretIndex = 0;
            HashInput.Focus();
        }

        private async void Copy_Click(object sender, RoutedEventArgs e)
        {
            string hash = _computedHash;
            if (string.IsNullOrEmpty(hash))
            {
                return;
            }

            bool copied = await TrySetClipboardTextAsync(hash);
            CopyButtonLabel.Text = LanguageManager.Get(copied ? "App_Copied" : "App_ClipboardBusyLabel");
            StartCopyResetTimer();
        }

        private static bool HasChecksumExtension(string path)
        {
            try
            {
                string extension = Path.GetExtension(path);
                if (string.IsNullOrEmpty(extension))
                {
                    return false;
                }
                for (int i = 0; i < ChecksumFileExtensions.Length; i++)
                {
                    if (string.Equals(extension, ChecksumFileExtensions[i], StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static List<ChecksumEntry> TryReadChecksumEntries(string path, bool ignoreSizeLimit)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            try
            {
                if (Directory.Exists(path))
                {
                    return null;
                }
                FileInfo info = new FileInfo(path);
                if (!info.Exists)
                {
                    return null;
                }
                if (!ignoreSizeLimit && info.Length > ChecksumSniffMaxBytes)
                {
                    return null;
                }
                return HashLogic.ReadChecksumFile(path);
            }
            catch
            {
                return null;
            }
        }

        private static int ChooseChecksumFileIndex(DroppedFileInfo[] items)
        {
            int bestIndex = -1;
            int bestScore = -1;
            for (int i = 0; i < items.Length; i++)
            {
                DroppedFileInfo item = items[i];
                if (!item.IsChecksumCandidate)
                {
                    continue;
                }

                int matchedNames = 0;
                if (item.HasEntries)
                {
                    for (int j = 0; j < items.Length; j++)
                    {
                        if (i == j)
                        {
                            continue;
                        }
                        if (FindMatchingChecksum(item.Entries, items[j].Path) != null)
                        {
                            matchedNames++;
                        }
                    }
                }

                int score = matchedNames * 10 + (item.HasChecksumExtension ? 5 : 0) + (item.HasEntries ? 2 : 0);
                if (!item.HasChecksumExtension && matchedNames == 0)
                {
                    score = 1;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }
            return bestIndex;
        }

        private async void HandleMultipleFileDrop(string[] files)
        {
            if (files == null || files.Length < 2)
            {
                return;
            }

            int version = ++_dropSniffVersion;
            DroppedFileInfo[] items = new DroppedFileInfo[files.Length];
            for (int i = 0; i < files.Length; i++)
            {
                items[i] = new DroppedFileInfo();
                items[i].Path = files[i];
                items[i].HasChecksumExtension = HasChecksumExtension(files[i]);
            }

            try
            {
                await Task.Run(delegate
                {
                    int sniffed = 0;
                    long budget = MaxTotalSniffBytes;
                    for (int i = 0; i < items.Length; i++)
                    {
                        DroppedFileInfo item = items[i];
                        bool hasExtension = item.HasChecksumExtension;
                        if (!hasExtension && sniffed >= MaxSniffedChecksumFiles)
                        {
                            continue;
                        }

                        long size;
                        try
                        {
                            if (Directory.Exists(item.Path))
                            {
                                continue;
                            }
                            FileInfo info = new FileInfo(item.Path);
                            if (!info.Exists)
                            {
                                continue;
                            }
                            size = info.Length;
                        }
                        catch
                        {
                            continue;
                        }

                        if (!hasExtension && size > ChecksumSniffMaxBytes)
                        {
                            continue;
                        }
                        if (size > budget)
                        {
                            continue;
                        }

                        budget -= size;
                        sniffed++;
                        item.Entries = TryReadChecksumEntries(item.Path, hasExtension);
                    }
                });
            }
            catch
            {
                return;
            }

            if (version != _dropSniffVersion)
            {
                return;
            }

            int checksumIndex = ChooseChecksumFileIndex(items);
            string checksumPath = checksumIndex >= 0 ? items[checksumIndex].Path : null;
            List<string> targetPaths = new List<string>();
            for (int i = 0; i < items.Length; i++)
            {
                if (i != checksumIndex)
                {
                    targetPaths.Add(items[i].Path);
                }
            }

            if (targetPaths.Count == 0)
            {
                if (checksumPath != null)
                {
                    HandleChecksumFile(checksumPath);
                }
                return;
            }

            if (targetPaths.Count == 1)
            {
                if (checksumPath != null)
                {
                    PrepareForCombinedDrop();
                    SelectFile(targetPaths[0]);
                    HandleChecksumFile(checksumPath);
                }
                else
                {
                    SelectFile(targetPaths[0]);
                }
                return;
            }

            StartMultiMode(targetPaths, checksumPath, false);
        }

        private void StartMultiMode(List<string> targetPaths, string checksumPath, bool preserveHashAndChecksums)
        {
            StopHashChangeTimer();
            CancelMulti();
            _computedHash = null;
            _fileHashes = null;
            ResetCopyLabel();

            if (preserveHashAndChecksums)
            {
                HideChecksumStatus();
            }
            else
            {
                _clipboardReadError = null;
                HideChecksumNotice();
                HideChecksumStatus();
                _loadedChecksums = null;
                SetHashInputText(string.Empty);
            }

            _multiResults = new List<MultiFileResult>();
            for (int i = 0; i < targetPaths.Count; i++)
            {
                _multiResults.Add(new MultiFileResult(targetPaths[i]));
            }
            _currentPath = targetPaths.Count == 1 ? targetPaths[0] : null;
            if (preserveHashAndChecksums && targetPaths.Count == 1)
            {
                TryApplyMatchingLoadedChecksum();
            }

            MultiResultsList.ItemsSource = _multiResults;
            ResultCard.Visibility = Visibility.Collapsed;
            MultiResultCard.Visibility = Visibility.Visible;
            CopyButton.IsEnabled = false;
            RecheckButton.IsEnabled = false;

            if (targetPaths.Count == 1)
            {
                UpdateFileCardForMulti();
                ShowFileHashesPlaceholder();
            }
            else
            {
                HideFileHashes();
                UpdateFileCardForMulti();
            }
            ApplyMultiComparisonFromHashes();

            if (!string.IsNullOrEmpty(checksumPath))
            {
                HandleChecksumFile(checksumPath);
            }

            ComputeMultiFilesAsync();
        }

        private void UpdateFileCardForMulti()
        {
            if (_multiResults == null)
            {
                return;
            }

            if (_multiResults.Count == 1)
            {
                string path = _multiResults[0].Path;
                FileInfo info = null;
                try
                {
                    FileInfo candidate = new FileInfo(path);
                    if (candidate.Exists)
                    {
                        info = candidate;
                    }
                }
                catch { }
                ShowFileCard(path, info);
                return;
            }

            FileNameText.Text = LanguageManager.Format("App_MultiFilesCount", _multiResults.Count);
            FileNameText.ToolTip = null;

            FilePathText.Inlines.Clear();
            for (int i = 0; i < _multiResults.Count; i++)
            {
                if (i > 0)
                {
                    FilePathText.Inlines.Add(new Run(" · "));
                }
                MultiFileResult result = _multiResults[i];
                FilePathText.Inlines.Add(CreateFileLocationLink(result.FileName, result.Path));
            }
            FilePathText.ToolTip = null;
            FileMetaText.Visibility = Visibility.Collapsed;
        }

        private Hyperlink CreateFileLocationLink(string text, string path)
        {
            Hyperlink link = new Hyperlink(new Run(text));
            link.Tag = path;
            link.SetResourceReference(TextElement.ForegroundProperty, "SecondaryTextBrush");
            link.Click += FileLocationLink_Click;
            return link;
        }

        private void FileLocationLink_Click(object sender, RoutedEventArgs e)
        {
            Hyperlink link = sender as Hyperlink;
            string path = link != null ? link.Tag as string : null;
            if (!string.IsNullOrEmpty(path))
            {
                OpenFileLocation(path);
            }
            e.Handled = true;
        }

        private async void HashText_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            TextBlock textBlock = sender as TextBlock;
            if (textBlock == null)
            {
                return;
            }

            string hash = (textBlock.Text ?? string.Empty).Trim();
            if (!IsCopyableHash(hash))
            {
                return;
            }

            e.Handled = true;
            bool copied = await TrySetClipboardTextAsync(hash);
            NotifyCopy(copied ? "App_HashCopied" : "App_ClipboardBusyLabel");
        }

        private static bool IsCopyableHash(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            if (text.Length != 32 && text.Length != 40 && text.Length != 64 && text.Length != 128)
            {
                return false;
            }
            return HashLogic.IsHex(text);
        }

        private void NotifyCopy(string key)
        {
            Window window = Window.GetWindow(this);
            MainWindow mainWindow = window as MainWindow;
            if (mainWindow != null)
            {
                mainWindow.ShowNotification(LanguageManager.Get(key));
            }
        }

        private void MultiResultPathLink_Click(object sender, RoutedEventArgs e)
        {
            Hyperlink link = sender as Hyperlink;
            string path = link != null ? link.Tag as string : null;
            if (!string.IsNullOrEmpty(path))
            {
                OpenFileLocation(path);
            }
            e.Handled = true;
        }

        private void MultiResultPathText_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            UpdateMultiResultPathText(sender as TextBlock);
        }

        private void MultiResultPathText_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged)
            {
                UpdateMultiResultPathText(sender as TextBlock);
            }
        }

        private static void UpdateMultiResultPathText(TextBlock textBlock)
        {
            if (textBlock == null)
            {
                return;
            }
            MultiFileResult result = textBlock.DataContext as MultiFileResult;
            if (result == null || textBlock.Inlines.Count == 0)
            {
                return;
            }
            Hyperlink link = textBlock.Inlines.FirstInline as Hyperlink;
            if (link == null || link.Inlines.Count == 0)
            {
                return;
            }
            Run pathRun = link.Inlines.FirstInline as Run;
            if (pathRun == null)
            {
                return;
            }

            double availableWidth = textBlock.ActualWidth;
            if (availableWidth <= 0)
            {
                pathRun.Text = result.Path;
                return;
            }

            string display = TrimPathToWidth(result.Path, availableWidth, textBlock);
            if (!string.Equals(pathRun.Text, display, StringComparison.Ordinal))
            {
                pathRun.Text = display;
            }
        }

        private static void OpenFileLocation(string path)
        {
            if (string.IsNullOrEmpty(path) || path.IndexOf('"') >= 0)
            {
                return;
            }

            try
            {
                if (File.Exists(path))
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"")
                    {
                        UseShellExecute = true
                    });
                    return;
                }

                string folder = null;
                try
                {
                    folder = Path.GetDirectoryName(path);
                }
                catch { }
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"")
                    {
                        UseShellExecute = true
                    });
                }
            }
            catch { }
        }

        private void ResultArea_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (HomeScrollViewer == null || HomeScrollViewer.ScrollableHeight <= 0)
            {
                return;
            }
            double offset = HomeScrollViewer.VerticalOffset - (e.Delta / 120.0) * 64.0;
            HomeScrollViewer.ScrollToVerticalOffset(offset);
            e.Handled = true;
        }

        private void ChecksumNoticePanel_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            ScrollViewer inner = ChecksumListScrollViewer;
            if (inner != null && inner.ScrollableHeight > 0)
            {
                bool canScrollUp = e.Delta > 0 && inner.VerticalOffset > 0;
                bool canScrollDown = e.Delta < 0 && inner.VerticalOffset < inner.ScrollableHeight;
                if (canScrollUp || canScrollDown)
                {
                    return;
                }
            }
            if (HomeScrollViewer == null || HomeScrollViewer.ScrollableHeight <= 0)
            {
                return;
            }
            double offset = HomeScrollViewer.VerticalOffset - (e.Delta / 120.0) * 64.0;
            HomeScrollViewer.ScrollToVerticalOffset(offset);
            e.Handled = true;
        }

        private void CancelMulti()
        {
            if (_multiCts != null)
            {
                try { _multiCts.Cancel(); } catch { }
                try { _multiCts.Dispose(); } catch { }
                _multiCts = null;
            }
        }

        private void ClearMultiMode()
        {
            CancelMulti();
            _multiResults = null;
            if (MultiResultsList != null)
            {
                MultiResultsList.ItemsSource = null;
            }
            if (MultiResultCard != null)
            {
                MultiResultCard.Visibility = Visibility.Collapsed;
            }
            if (ResultCard != null)
            {
                ResultCard.Visibility = Visibility.Visible;
            }
        }

        private void RefreshMultiLanguageState()
        {
            if (_multiResults == null)
            {
                return;
            }
            UpdateFileCardForMulti();
            for (int i = 0; i < _multiResults.Count; i++)
            {
                _multiResults[i].RefreshLanguage();
            }
            if (_multiResults.Count == 1)
            {
                if (_fileHashes != null)
                {
                    ShowFileHashes(_fileHashes);
                }
                else if (_multiCts != null)
                {
                    ShowFileHashesPlaceholder();
                }
            }
            UpdateMultiHeader();
        }

        private void TryResolveExpectedHash(string path, HashInfo manual, out HashInfo expected, out bool noMatchingChecksum)
        {
            expected = null;
            noMatchingChecksum = false;

            if (_loadedChecksums != null && _loadedChecksums.Count > 0)
            {
                ChecksumEntry match = FindMatchingChecksum(_loadedChecksums, path);
                if (match != null)
                {
                    expected = new HashInfo(match.Algorithm, match.AlgorithmName, match.Hash);
                    return;
                }
                if (_loadedChecksums.Count == 1)
                {
                    ChecksumEntry only = _loadedChecksums[0];
                    expected = new HashInfo(only.Algorithm, only.AlgorithmName, only.Hash);
                    return;
                }
                noMatchingChecksum = true;
                return;
            }

            if (manual != null)
            {
                expected = manual;
            }
        }

        private void ApplyMultiComparisonFromHashes()
        {
            if (_multiResults == null)
            {
                return;
            }

            HashInfo manual = ParseHashInputText();
            for (int i = 0; i < _multiResults.Count; i++)
            {
                HashInfo expected;
                bool noMatchingChecksum;
                TryResolveExpectedHash(_multiResults[i].Path, manual, out expected, out noMatchingChecksum);
                _multiResults[i].ApplyExpected(expected, noMatchingChecksum);
            }
            UpdateMultiHeader();
        }

        private async void ComputeMultiFilesAsync()
        {
            CancelMulti();
            if (_multiResults == null)
            {
                return;
            }

            MultiFileResult[] results = _multiResults.ToArray();
            RecheckButton.IsEnabled = false;
            CopyButton.IsEnabled = false;
            _computedHash = null;
            if (results.Length == 1)
            {
                ResetCopyLabel();
                ShowFileHashesPlaceholder();
            }
            for (int i = 0; i < results.Length; i++)
            {
                results[i].ResetForCompute();
            }
            ApplyMultiComparisonFromHashes();

            CancellationTokenSource cts = new CancellationTokenSource();
            _multiCts = cts;

            try
            {
                for (int i = 0; i < results.Length; i++)
                {
                    if (_multiCts != cts)
                    {
                        return;
                    }

                    MultiFileResult result = results[i];
                    string path = result.Path;
                    FileInfo fileInfo = null;
                    string fileError = null;
                    try
                    {
                        if (Directory.Exists(path))
                        {
                            fileError = LanguageManager.Get("App_FileIsFolder");
                        }
                        else
                        {
                            fileInfo = new FileInfo(path);
                            if (!fileInfo.Exists)
                            {
                                fileError = LanguageManager.Get("App_FileNotFound");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        fileError = LanguageManager.Format("App_OpenFileFailed", ex.Message);
                    }

                    if (fileError != null)
                    {
                        result.SetError(fileError);
                        if (results.Length == 1)
                        {
                            HideFileHashes();
                        }
                        UpdateMultiHeader();
                        continue;
                    }

                    result.SetFileInfo(fileInfo.Length, fileInfo.LastWriteTime);
                    result.SetStatus(MultiFileStatus.Computing);
                    UpdateMultiHeader();

                    IProgress<double> progress = new Progress<double>(delegate(double value)
                    {
                        if (_multiCts != cts)
                        {
                            return;
                        }
                        result.SetProgress(value);
                        UpdateMultiProgressUi();
                    });

                    try
                    {
                        FileHashes hashes = await Task.Run(
                            () => HashLogic.ComputeAllHashes(path, progress, cts.Token),
                            cts.Token);
                        if (_multiCts != cts)
                        {
                            return;
                        }
                        result.SetComputed(hashes);
                        if (results.Length == 1)
                        {
                            ShowFileHashes(hashes);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch (Exception ex)
                    {
                        if (_multiCts != cts)
                        {
                            return;
                        }
                        result.SetError(GetFriendlyFileError(ex));
                        if (results.Length == 1)
                        {
                            HideFileHashes();
                        }
                    }

                    UpdateMultiHeader();
                }
            }
            finally
            {
                if (_multiCts == cts)
                {
                    _multiCts = null;
                    cts.Dispose();
                    RecheckButton.IsEnabled = _multiResults != null;
                    UpdateMultiHeader();
                }
            }
        }

        private void UpdateMultiHeader()
        {
            if (_multiResults == null || MultiStatusTitle == null)
            {
                return;
            }

            int total = _multiResults.Count;
            int matched = 0;
            int mismatched = 0;
            int computing = 0;
            int pending = 0;
            int other = 0;
            for (int i = 0; i < _multiResults.Count; i++)
            {
                MultiFileStatus status = _multiResults[i].Status;
                switch (status)
                {
                    case MultiFileStatus.Match:
                        matched++;
                        break;
                    case MultiFileStatus.Mismatch:
                        mismatched++;
                        break;
                    case MultiFileStatus.Computing:
                        computing++;
                        break;
                    case MultiFileStatus.Pending:
                        pending++;
                        break;
                    default:
                        other++;
                        break;
                }
            }

            int done = matched + mismatched + other;
            bool busy = computing > 0 || pending > 0;
            string subtitle;
            if (total == 1)
            {
                MultiFileResult single = _multiResults[0];
                if (busy)
                {
                    ApplyMultiVisualState(
                        VisualState.Computing,
                        LanguageManager.Get("App_ComputingTitle"),
                        LanguageManager.Get("App_ComputingHashesSubtitle"));
                }
                else
                {
                    switch (single.Status)
                    {
                        case MultiFileStatus.Match:
                            ApplyMultiVisualState(
                                VisualState.Success,
                                LanguageManager.Get("App_MatchTitle"),
                                LanguageManager.Get("App_MatchSubtitle"));
                            break;
                        case MultiFileStatus.Mismatch:
                            subtitle = LanguageManager.Get("App_MismatchSubtitle");
                            int differenceIndex = FirstDifferenceIndex(single.ComputedHash, single.ExpectedHash);
                            if (differenceIndex >= 0)
                            {
                                subtitle += LanguageManager.Format("App_MismatchFirstDiff", differenceIndex + 1);
                            }
                            ApplyMultiVisualState(
                                VisualState.Danger,
                                LanguageManager.Get("App_MismatchTitle"),
                                subtitle);
                            break;
                        case MultiFileStatus.Error:
                            ApplyMultiVisualState(
                                VisualState.Danger,
                                LanguageManager.Get("App_FileErrorTitle"),
                                single.StatusText);
                            break;
                        case MultiFileStatus.NoChecksum:
                            ApplyMultiVisualState(
                                VisualState.Warning,
                                LanguageManager.Get("App_MultiCardTitleDone"),
                                LanguageManager.Get("App_MultiStatusNoChecksum"));
                            break;
                        default:
                            string inputText = HashInput.Text ?? string.Empty;
                            bool emptyInput = string.IsNullOrWhiteSpace(inputText);
                            string noHashTitle = LanguageManager.Get(emptyInput ? "App_NoHashTitle" : "App_InvalidHashTitle");
                            string noHashSubtitle = LanguageManager.Get(emptyInput ? "App_NoHashSubtitle" : "App_FixHashSubtitle");
                            if (!emptyInput && !string.IsNullOrEmpty(_clipboardReadError))
                            {
                                noHashTitle = LanguageManager.Get("App_ClipboardUnavailable");
                                noHashSubtitle = LanguageManager.Get("App_ClipboardBusyError");
                            }
                            ApplyMultiVisualState(VisualState.Warning, noHashTitle, noHashSubtitle);
                            break;
                    }
                }
            }
            else if (busy)
            {
                subtitle = LanguageManager.Format("App_MultiSummaryProgressFormat", total, done, matched, mismatched);
                ApplyMultiVisualState(
                    VisualState.Computing,
                    LanguageManager.Get("App_MultiCardTitleComputing"),
                    subtitle);
            }
            else if (total > 0 && matched == total)
            {
                subtitle = LanguageManager.Format("App_MultiSummaryFormat", total, matched, mismatched, total - matched - mismatched);
                ApplyMultiVisualState(
                    VisualState.Success,
                    LanguageManager.Get("App_MultiCardTitleAllMatch"),
                    subtitle);
            }
            else if (mismatched > 0)
            {
                subtitle = LanguageManager.Format("App_MultiSummaryFormat", total, matched, mismatched, total - matched - mismatched);
                ApplyMultiVisualState(
                    VisualState.Danger,
                    LanguageManager.Get("App_MultiCardTitleMismatch"),
                    subtitle);
            }
            else
            {
                subtitle = LanguageManager.Format("App_MultiSummaryFormat", total, matched, mismatched, total - matched - mismatched);
                ApplyMultiVisualState(
                    VisualState.Warning,
                    LanguageManager.Get("App_MultiCardTitleDone"),
                    subtitle);
            }

            MultiProgressPanel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            if (busy)
            {
                UpdateMultiProgressUi();
            }
            else
            {
                MultiHashProgress.Value = 100;
            }
            UpdateMultiCopyState();
        }

        private void UpdateMultiCopyState()
        {
            if (_multiResults != null && _multiResults.Count == 1)
            {
                MultiFileResult single = _multiResults[0];
                bool compared = single.Status == MultiFileStatus.Match || single.Status == MultiFileStatus.Mismatch;
                _computedHash = compared ? single.ComputedHash : null;
                CopyButton.IsEnabled = compared;
            }
            else
            {
                _computedHash = null;
                CopyButton.IsEnabled = false;
            }
        }

        private void UpdateMultiProgressUi()
        {
            if (_multiResults == null || MultiHashProgress == null || MultiProgressText == null)
            {
                return;
            }

            int total = _multiResults.Count;
            int done = 0;
            double sum = 0;
            for (int i = 0; i < _multiResults.Count; i++)
            {
                MultiFileResult result = _multiResults[i];
                sum += result.Progress;
                if (result.IsFinished)
                {
                    done++;
                }
            }

            double overall = total > 0 ? sum / total : 0;
            if (overall > 100)
            {
                overall = 100;
            }
            MultiHashProgress.Value = overall;
            MultiProgressText.Text = LanguageManager.Format("App_MultiProgressFormat", done, total, overall);
        }

        private void PrepareForCombinedDrop()
        {
            StopHashChangeTimer();
            _clipboardReadError = null;
            _loadedChecksums = null;
            HideChecksumNotice();
            HideChecksumStatus();
            SetHashInputText(string.Empty);
        }

        private static string[] GetDroppedFiles(DragEventArgs e)
        {
            if (e == null || !e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                return null;
            }
            return e.Data.GetData(DataFormats.FileDrop) as string[];
        }

        private void ShowDropOverlays(bool multipleFiles)
        {
            bool showShared = multipleFiles;
            MultiDropOverlay.Visibility = showShared ? Visibility.Visible : Visibility.Collapsed;
            FileDropOverlay.Visibility = showShared ? Visibility.Collapsed : Visibility.Visible;
            HashDropOverlay.Visibility = showShared ? Visibility.Collapsed : Visibility.Visible;
        }

        private void HideDropOverlays()
        {
            FileDropOverlay.Visibility = Visibility.Collapsed;
            HashDropOverlay.Visibility = Visibility.Collapsed;
            MultiDropOverlay.Visibility = Visibility.Collapsed;
        }

        private void SetHashDropOverlayEnabled(bool enabled)
        {
            if (HashDropOverlay == null)
            {
                return;
            }

            HashDropOverlay.IsEnabled = enabled;
            HashDropOverlay.Opacity = 1.0;
            if (HashDropOverlayIconTile != null)
            {
                HashDropOverlayIconTile.SetResourceReference(Border.BackgroundProperty,
                    enabled ? "AccentGradient" : "DropOverlayDisabledIconBackgroundBrush");
            }
            if (HashDropOverlayIconGlyph != null)
            {
                HashDropOverlayIconGlyph.SetResourceReference(TextBlock.ForegroundProperty,
                    enabled ? "DropOverlayIconGlyphBrush" : "DropOverlayDisabledIconGlyphBrush");
            }
            if (HashDropOverlayTitle != null)
            {
                HashDropOverlayTitle.SetResourceReference(TextBlock.ForegroundProperty,
                    enabled ? "DropOverlayTitleBrush" : "DropOverlayDisabledTitleBrush");
            }
            if (HashDropOverlaySubtitle != null)
            {
                HashDropOverlaySubtitle.SetResourceReference(TextBlock.ForegroundProperty,
                    enabled ? "DropOverlaySubtitleBrush" : "DropOverlayDisabledSubtitleBrush");
            }
            ApplyDropOverlayStates();
        }

        private void ApplyDropOverlayStates()
        {
            bool multiple = _dragHoverMultiple;
            FrameworkElement target = _dragHoverTarget;

            if (FileDropOverlay != null)
            {
                bool active = !multiple && (ReferenceEquals(target, FileCard) || ReferenceEquals(target, DropArea));
                FileDropOverlay.SetResourceReference(Border.BackgroundProperty,
                    active ? "DropOverlayHoverBackgroundBrush" : "DropOverlayBackgroundBrush");
                FileDropOverlay.SetResourceReference(Border.BorderBrushProperty,
                    active ? "DropOverlayBorderBrush" : "DropOverlayIdleBorderBrush");
            }

            if (HashDropOverlay != null)
            {
                bool enabled = _dragCandidateResolved && _dragCandidateIsChecksum;
                if (!enabled)
                {
                    HashDropOverlay.SetResourceReference(Border.BackgroundProperty, "DropOverlayDisabledBackgroundBrush");
                    HashDropOverlay.SetResourceReference(Border.BorderBrushProperty, "DropOverlayDisabledBorderBrush");
                }
                else
                {
                    bool active = !multiple && ReferenceEquals(target, HashCard);
                    HashDropOverlay.SetResourceReference(Border.BackgroundProperty,
                        active ? "DropOverlayHoverBackgroundBrush" : "DropOverlayBackgroundBrush");
                    HashDropOverlay.SetResourceReference(Border.BorderBrushProperty,
                        active ? "DropOverlayBorderBrush" : "DropOverlayIdleBorderBrush");
                }
            }

            if (MultiDropOverlay != null)
            {
                bool active = multiple && target != null;
                MultiDropOverlay.SetResourceReference(Border.BackgroundProperty,
                    active ? "DropOverlayHoverBackgroundBrush" : "DropOverlayBackgroundBrush");
                MultiDropOverlay.SetResourceReference(Border.BorderBrushProperty,
                    active ? "DropOverlayBorderBrush" : "DropOverlayIdleBorderBrush");
            }
        }

        private void ResetDragCandidateFeedback()
        {
            _dragCandidateVersion++;
            _dragCandidatePath = null;
            _dragCandidateResolved = false;
            _dragCandidateIsChecksum = false;
            _dragHoverTarget = null;
            _dragHoverMultiple = false;
            SetHashDropOverlayEnabled(true);
        }

        private void UpdateSingleFileDropFeedback(string path)
        {
            if (!string.Equals(_dragCandidatePath, path, StringComparison.OrdinalIgnoreCase))
            {
                _dragCandidatePath = path;
                int version = ++_dragCandidateVersion;
                _dragCandidateResolved = false;
                _dragCandidateIsChecksum = false;

                if (string.IsNullOrEmpty(path))
                {
                    _dragCandidateResolved = true;
                }
                else if (!Directory.Exists(path) && HasChecksumExtension(path))
                {
                    _dragCandidateResolved = true;
                    _dragCandidateIsChecksum = true;
                }
                else
                {
                    BeginChecksumCandidateSniff(path, version);
                }
            }

            SetHashDropOverlayEnabled(_dragCandidateResolved && _dragCandidateIsChecksum);
        }

        private async void BeginChecksumCandidateSniff(string path, int version)
        {
            bool candidate = false;
            try
            {
                candidate = await Task.Run(() => IsPotentialChecksumFileByContent(path));
            }
            catch
            {
                candidate = false;
            }

            if (version != _dragCandidateVersion ||
                !string.Equals(_dragCandidatePath, path, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _dragCandidateResolved = true;
            _dragCandidateIsChecksum = candidate;
            SetHashDropOverlayEnabled(candidate);
        }

        private static bool IsPotentialChecksumFileByContent(string path)
        {
            if (string.IsNullOrEmpty(path) || Directory.Exists(path))
            {
                return false;
            }
            List<ChecksumEntry> entries = TryReadChecksumEntries(path, false);
            return entries != null && entries.Count > 0;
        }

        private bool IsKnownChecksumDropCandidate(string path, out bool unresolved)
        {
            unresolved = false;
            if (string.IsNullOrEmpty(path) || Directory.Exists(path))
            {
                return false;
            }
            if (string.Equals(_dragCandidatePath, path, StringComparison.OrdinalIgnoreCase) && _dragCandidateResolved)
            {
                return _dragCandidateIsChecksum;
            }
            if (HasChecksumExtension(path))
            {
                return true;
            }
            unresolved = true;
            return false;
        }

        private static bool IsDragOverElement(DragEventArgs e, FrameworkElement element)
        {
            if (element == null || element.ActualWidth <= 0 || element.ActualHeight <= 0)
            {
                return false;
            }
            Point position = e.GetPosition(element);
            return position.X >= 0 && position.Y >= 0 &&
                   position.X <= element.ActualWidth && position.Y <= element.ActualHeight;
        }

        private FrameworkElement FindDropTarget(DragEventArgs e)
        {
            if (IsDragOverElement(e, HashCard))
            {
                return HashCard;
            }
            if (IsDragOverElement(e, FileCard))
            {
                return FileCard;
            }
            if (IsDragOverElement(e, DropArea))
            {
                return DropArea;
            }
            return null;
        }

        public void HandleWindowDragOver(DragEventArgs e)
        {
            UpdateWindowDropFeedback(e);
        }

        public void HandleWindowDragLeave()
        {
            int version = _dragFeedbackVersion;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (version != _dragFeedbackVersion)
                {
                    return;
                }
                HideDropOverlays();
                ResetDragCandidateFeedback();
            }), DispatcherPriority.Background);
        }

        public void HandleWindowDrop(DragEventArgs e)
        {
            int dropVersion = ++_dragFeedbackVersion;
            string[] files = GetDroppedFiles(e);
            FrameworkElement target = files != null && files.Length == 1 ? FindDropTarget(e) : null;
            bool unresolved = false;
            bool knownChecksum = false;
            if (files != null && files.Length == 1 && target == HashCard)
            {
                knownChecksum = IsKnownChecksumDropCandidate(files[0], out unresolved);
            }

            HideDropOverlays();
            ResetDragCandidateFeedback();
            e.Handled = true;

            if (files == null || files.Length == 0)
            {
                e.Effects = DragDropEffects.None;
                return;
            }

            if (files.Length > 1)
            {
                e.Effects = DragDropEffects.Copy;
                HandleMultipleFileDrop(files);
                return;
            }

            string path = files[0];
            if (target == HashCard)
            {
                if (knownChecksum)
                {
                    e.Effects = DragDropEffects.Copy;
                    HandleChecksumFile(path);
                    return;
                }
                if (!unresolved)
                {
                    e.Effects = DragDropEffects.None;
                    return;
                }
                e.Effects = DragDropEffects.Copy;
                ValidateHashDropCandidateAsync(path, dropVersion);
                return;
            }

            e.Effects = DragDropEffects.Copy;
            SelectFile(path);
        }

        private async void ValidateHashDropCandidateAsync(string path, int dropVersion)
        {
            bool candidate = false;
            try
            {
                candidate = await Task.Run(() => IsPotentialChecksumFileByContent(path));
            }
            catch
            {
                candidate = false;
            }

            if (dropVersion != _dragFeedbackVersion || !candidate)
            {
                return;
            }
            HandleChecksumFile(path);
        }

        private void UpdateWindowDropFeedback(DragEventArgs e)
        {
            _dragFeedbackVersion++;
            string[] files = GetDroppedFiles(e);
            if (files == null || files.Length == 0)
            {
                e.Effects = DragDropEffects.None;
                HideDropOverlays();
                ResetDragCandidateFeedback();
                e.Handled = true;
                return;
            }

            FrameworkElement target = FindDropTarget(e);
            bool multiple = files.Length > 1;
            if (multiple)
            {
                if (_dragCandidatePath != null)
                {
                    ResetDragCandidateFeedback();
                }
                _dragHoverMultiple = true;
                _dragHoverTarget = target;
                ShowDropOverlays(true);
                ApplyDropOverlayStates();
                e.Effects = DragDropEffects.Copy;
            }
            else
            {
                _dragHoverMultiple = false;
                _dragHoverTarget = target;
                ShowDropOverlays(false);
                UpdateSingleFileDropFeedback(files[0]);
                bool mayDropOnHashCard = !_dragCandidateResolved || _dragCandidateIsChecksum;
                e.Effects = target == HashCard && !mayDropOnHashCard
                    ? DragDropEffects.None
                    : DragDropEffects.Copy;
            }
            e.Handled = true;
        }
    }

    public enum MultiFileStatus
    {
        Pending,
        Computing,
        Match,
        Mismatch,
        NoChecksum,
        NoHash,
        Error
    }

    public sealed class MultiFileResult : INotifyPropertyChanged
    {
        private readonly string _path;
        private long _fileSize;
        private DateTime _lastWriteTime;
        private bool _hasFileInfo;
        private double _progress;
        private FileHashes _hashes;
        private HashInfo _expected;
        private bool _noMatchingChecksum;
        private MultiFileStatus _status = MultiFileStatus.Pending;
        private string _errorMessage;

        public event PropertyChangedEventHandler PropertyChanged;

        public MultiFileResult(string path)
        {
            _path = path ?? string.Empty;
        }

        public string Path
        {
            get { return _path; }
        }

        public string FileName
        {
            get
            {
                try
                {
                    string name = System.IO.Path.GetFileName(_path);
                    if (!string.IsNullOrEmpty(name))
                    {
                        return name;
                    }
                }
                catch { }
                return _path;
            }
        }

        public string MetaText
        {
            get { return _hasFileInfo ? FormatFileMeta(_fileSize, _lastWriteTime) : string.Empty; }
        }

        public Visibility MetaVisibility
        {
            get { return _hasFileInfo ? Visibility.Visible : Visibility.Collapsed; }
        }

        public static string FormatFileMeta(long length, DateTime lastWriteTime)
        {
            string modified = lastWriteTime.ToString(
                LanguageManager.Get("App_DateFormat"),
                LanguageManager.Culture);
            return LanguageManager.Format(
                "App_FileMetaFormat",
                HashLogic.FormatSize(length),
                modified);
        }

        public double Progress
        {
            get { return _progress; }
        }

        public MultiFileStatus Status
        {
            get { return _status; }
        }

        public bool IsFinished
        {
            get { return _status != MultiFileStatus.Pending && _status != MultiFileStatus.Computing; }
        }

        public string StatusGlyph
        {
            get
            {
                switch (_status)
                {
                    case MultiFileStatus.Match:
                        return "\uE73E";
                    case MultiFileStatus.Mismatch:
                        return "\uE711";
                    case MultiFileStatus.NoChecksum:
                    case MultiFileStatus.NoHash:
                        return "\uE7BA";
                    case MultiFileStatus.Error:
                        return "\uE783";
                    case MultiFileStatus.Computing:
                        return "\uE895";
                    default:
                        return "\uE823";
                }
            }
        }

        public Brush StatusBrush
        {
            get
            {
                string key;
                switch (_status)
                {
                    case MultiFileStatus.Match:
                        key = "StatusSuccessGlyphBrush";
                        break;
                    case MultiFileStatus.Mismatch:
                    case MultiFileStatus.Error:
                        key = "StatusDangerGlyphBrush";
                        break;
                    case MultiFileStatus.NoChecksum:
                    case MultiFileStatus.NoHash:
                        key = "StatusWarningGlyphBrush";
                        break;
                    default:
                        key = "StatusComputingGlyphBrush";
                        break;
                }

                return GetResourceBrush(key);
            }
        }

        public Brush HashBrush
        {
            get
            {
                if (_status == MultiFileStatus.Match)
                {
                    return GetResourceBrush("StatusSuccessGlyphBrush");
                }
                if (_status == MultiFileStatus.Mismatch)
                {
                    return GetResourceBrush("StatusDangerGlyphBrush");
                }
                return GetResourceBrush("PrimaryTextBrush");
            }
        }

        private static Brush GetResourceBrush(string key)
        {
            try
            {
                Application app = Application.Current;
                Brush brush = app != null ? app.TryFindResource(key) as Brush : null;
                if (brush != null)
                {
                    return brush;
                }
            }
            catch { }
            return Brushes.Gray;
        }

        public string StatusText
        {
            get
            {
                switch (_status)
                {
                    case MultiFileStatus.Computing:
                        return LanguageManager.Format("App_MultiStatusComputing", _progress);
                    case MultiFileStatus.Match:
                        return LanguageManager.Format("App_MultiStatusMatch", _expected != null ? _expected.Algorithm : string.Empty);
                    case MultiFileStatus.Mismatch:
                        return LanguageManager.Format("App_MultiStatusMismatch", _expected != null ? _expected.Algorithm : string.Empty);
                    case MultiFileStatus.NoChecksum:
                        return LanguageManager.Get("App_MultiStatusNoChecksum");
                    case MultiFileStatus.NoHash:
                        return LanguageManager.Get("App_MultiStatusNoHash");
                    case MultiFileStatus.Error:
                        return _errorMessage ?? string.Empty;
                    default:
                        return LanguageManager.Get("App_MultiStatusPending");
                }
            }
        }

        public Visibility ExpectedVisibility
        {
            get { return _expected != null ? Visibility.Visible : Visibility.Collapsed; }
        }

        public Visibility ComputedVisibility
        {
            get { return _hashes != null ? Visibility.Visible : Visibility.Collapsed; }
        }

        public string ExpectedLabel
        {
            get
            {
                return _expected != null
                    ? LanguageManager.Format("App_MultiExpectedFormat", _expected.Algorithm)
                    : string.Empty;
            }
        }

        public string ExpectedHash
        {
            get { return _expected != null ? _expected.Hash : string.Empty; }
        }

        public string ComputedLabel
        {
            get
            {
                string algorithm = _expected != null ? _expected.Algorithm : "SHA-256";
                return LanguageManager.Format("App_MultiComputedFormat", algorithm);
            }
        }

        public string ComputedHash
        {
            get
            {
                if (_hashes == null)
                {
                    return string.Empty;
                }
                if (_expected != null)
                {
                    string hash = _hashes.GetHash(_expected.AlgorithmName);
                    if (!string.IsNullOrEmpty(hash))
                    {
                        return hash;
                    }
                }
                return _hashes.Sha256 ?? string.Empty;
            }
        }

        public void RefreshLanguage()
        {
            RaiseAll();
        }

        public void RefreshTheme()
        {
            RaiseAll();
        }

        public void ResetForCompute()
        {
            _hashes = null;
            _expected = null;
            _noMatchingChecksum = false;
            _progress = 0;
            _errorMessage = null;
            _status = MultiFileStatus.Pending;
            RaiseAll();
        }

        public void SetFileInfo(long size, DateTime lastWriteTime)
        {
            _fileSize = size;
            _lastWriteTime = lastWriteTime;
            _hasFileInfo = true;
            RaiseAll();
        }

        public void SetStatus(MultiFileStatus status)
        {
            _status = status;
            RaiseAll();
        }

        public void SetProgress(double value)
        {
            if (value < 0)
            {
                value = 0;
            }
            else if (value > 100)
            {
                value = 100;
            }
            _progress = value;
            if (_status == MultiFileStatus.Pending)
            {
                _status = MultiFileStatus.Computing;
            }
            RaiseAll();
        }

        public void SetComputed(FileHashes hashes)
        {
            _hashes = hashes;
            _progress = 100;
            _errorMessage = null;
            RecalculateComparison();
            RaiseAll();
        }

        public void SetError(string message)
        {
            _hashes = null;
            _progress = 100;
            _errorMessage = message ?? string.Empty;
            _status = MultiFileStatus.Error;
            RaiseAll();
        }

        public void ApplyExpected(HashInfo expected, bool noMatchingChecksum)
        {
            _expected = expected;
            _noMatchingChecksum = noMatchingChecksum;
            if (_hashes != null)
            {
                RecalculateComparison();
            }
            else if (_status != MultiFileStatus.Error &&
                     _status != MultiFileStatus.Computing &&
                     _status != MultiFileStatus.Pending)
            {
                _status = MultiFileStatus.Pending;
            }
            RaiseAll();
        }

        private void RecalculateComparison()
        {
            if (_expected == null)
            {
                _status = _noMatchingChecksum ? MultiFileStatus.NoChecksum : MultiFileStatus.NoHash;
                return;
            }

            string computed = _hashes != null ? _hashes.GetHash(_expected.AlgorithmName) : null;
            if (string.IsNullOrEmpty(computed))
            {
                _status = MultiFileStatus.NoHash;
                return;
            }

            _status = string.Equals(computed, _expected.Hash, StringComparison.OrdinalIgnoreCase)
                ? MultiFileStatus.Match
                : MultiFileStatus.Mismatch;
        }

        private void RaiseAll()
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(string.Empty));
            }
        }
    }
}
