using System;
using System.Collections.Generic;

namespace ChecksumMatch.Localization
{
    /// <summary>
    /// Russian and English interface strings.
    /// </summary>
    internal static class Strings
    {
        private static readonly Dictionary<string, string> Russian = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Common
            { "App_Name", "ChecksumMatch" },
            { "App_WindowTitle", "ChecksumMatch" },
            { "Theme_LabelLight", "Тема: светлая" },
            { "Theme_LabelDark", "Тема: тёмная" },
            { "Theme_LabelSystem", "Тема: как в системе" },
            { "Theme_AutomationSuffix", " — выбрать тему" },
            { "Theme_OptionSystem", "Как в системе" },
            { "Theme_OptionLight", "Светлая" },
            { "Theme_OptionDark", "Тёмная" },
            { "Language_AutomationSuffix", " — выбрать язык" },
            { "TitleBar_Minimize", "Свернуть" },
            { "TitleBar_Close", "Закрыть" },
            { "ContextMenu_Title", "Проверить хеш" },
            { "ContextMenu_Quoted", "«{0}»" },

            // App: static interface
            { "App_NoFile", "Файл не выбран" },
            { "App_DropFileHint", "Перетащите любое количество файлов" },
            { "App_ChooseFile", "Выбрать файл" },
            { "App_ShowFileHashes", "Показать хеши" },
            { "App_HideFileHashes", "Скрыть хеши" },
            { "App_HashToCompare", "Хеш для сравнения" },
            { "App_HashInputPlaceholder", "Вставьте хеш: MD5, SHA-1, SHA-256 или SHA-512" },
            { "App_HashInputHint", "Перетащите файл с контрольными суммами" },
            { "App_DropOverlayChecksumTitle", "Отпустите файл с контрольными суммами" },
            { "App_DropOverlayChecksumSubtitle", "Хеш из файла будет подставлен в поле «Хеш для сравнения»" },
            { "App_ChecksumListHeader", "Файл содержит контрольные суммы:" },
            { "App_ChecksumFileEmpty", "В файле «{0}» не найдено контрольных сумм." },
            { "App_ChecksumFileReadError", "Не удалось прочитать файл сумм: {0}" },
            { "App_MultiFilesCount", "Файлов для проверки: {0}" },
            { "App_MultiCardTitleComputing", "Проверка файлов…" },
            { "App_MultiCardTitleDone", "Проверка завершена" },
            { "App_MultiCardTitleAllMatch", "Все хеши совпадают" },
            { "App_MultiCardTitleMismatch", "Есть несовпадения" },
            { "App_MultiSummaryProgressFormat", "Файлов: {0} · обработано: {1} · совпало: {2} · не совпало: {3}" },
            { "App_MultiSummaryFormat", "Файлов: {0} · совпало: {1} · не совпало: {2} · без хеша или с ошибкой: {3}" },
            { "App_MultiProgressFormat", "Готово файлов: {0} из {1} · {2:0}%" },
            { "App_MultiStatusPending", "Ожидание…" },
            { "App_MultiStatusComputing", "Вычисление хеша… {0:0}%" },
            { "App_MultiStatusMatch", "Хеши совпадают · {0}" },
            { "App_MultiStatusMismatch", "Хеши не совпадают · {0}" },
            { "App_MultiStatusNoChecksum", "В файле с хешами нет записи для этого файла" },
            { "App_MultiStatusNoHash", "Хеш для сравнения не задан" },
            { "App_MultiExpectedFormat", "Ожидается ({0})" },
            { "App_MultiComputedFormat", "Вычислено ({0})" },
            { "App_StatusInitialTitle", "Проверьте хеш файла" },
            { "App_StatusInitialSubtitle", "Выберите файл и вставьте хеш в поле выше. Программа сама определит алгоритм и сравнит значения." },
            { "App_HintTitleSupported", "Поддерживаемые алгоритмы" },
            { "App_HintSupportedText", "MD5 — 32 символа   ·   SHA-1 — 40 символов\nSHA-256 — 64 символа   ·   SHA-512 — 128 символов" },
            { "App_Recheck", "Повторить проверку" },
            { "App_Reset", "Сбросить" },
            { "App_ResetToolTip", "Очистить выбранный файл и поле «Хеш для сравнения»" },
            { "App_UnexpectedErrorFormat", "Произошла непредвиденная ошибка:\n{0}" },
            { "App_CopyComputedHash", "Копировать вычисленный хеш" },
            { "App_Footer", "Файлы не изменяются · данные никуда не отправляются" },
            { "App_DropOverlayTitle", "Отпустите файл" },
            { "App_DropOverlaySubtitle", "Программа сразу проверит его хеш" },
            { "App_DropOverlayMultipleTitle", "Отпустите файлы" },
            { "App_DropOverlayMultipleSubtitle", "Файл для проверки и файл с хешем распределятся автоматически" },

            // App: dynamic states
            { "App_ClipboardUnavailable", "Буфер обмена недоступен" },
            { "App_WhatCanDo", "Что можно сделать" },
            { "App_ClipboardRetryHint", "Попробуйте вставить хеш ещё раз (Ctrl+V) или через контекстное меню.\nПоддерживаются MD5, SHA-1, SHA-256 и SHA-512." },
            { "App_HashDetected", "Хеш распознан: {0}" },
            { "App_HashDetectedHint", "Осталось выбрать файл.\nНажмите «Выбрать файл» или перетащите файл в окно — программа вычислит его хеш и сравнит с указанным значением." },
            { "App_HashDetectedSubtitle", "Теперь выберите файл, чтобы проверить его целостность." },
            { "App_FieldRequirementsTitle", "Что должно быть в поле" },
            { "App_FieldRequirementsHint", "Строка из 32, 40, 64 или 128 шестнадцатеричных символов (0–9, A–F). Регистр и пробелы не важны.\nМожно вставить хеш вместе с подписью — программа найдёт его сама." },
            { "App_InvalidHashTitle", "В поле нет корректного хеша" },
            { "App_InvalidHashPasteSubtitle", "Вставьте хеш MD5, SHA-1, SHA-256 или SHA-512 в поле выше (Ctrl+V)." },
            { "App_NoHashTitle", "В поле нет хеша" },
            { "App_NoHashSubtitle", "Вставьте хеш в поле выше (Ctrl+V) — проверка запустится автоматически." },
            { "App_FixHashSubtitle", "Исправьте значение в поле выше: нужен хеш MD5, SHA-1, SHA-256 или SHA-512. Проверка перезапустится автоматически." },
            { "App_FileMetaFormat", "{0}   ·   изменён {1}" },
            { "App_DateFormat", "dd.MM.yyyy, HH:mm" },
            { "App_ComputingTitle", "Вычисление хеша…" },
            { "App_ComputingHashesSubtitle", "Читаю файл и считаю MD5, SHA-1, SHA-256 и SHA-512 за один проход. Для больших файлов это может занять несколько секунд." },
            { "App_ComputingPlaceholder", "Вычисляется…" },
            { "App_MatchTitle", "Хеши совпадают" },
            { "App_MatchSubtitle", "Вычисленный хеш полностью совпадает с хешем из поля «Хеш для сравнения»." },
            { "App_MismatchTitle", "Хеши не совпадают" },
            { "App_MismatchSubtitle", "Вычисленный хеш отличается от значения в поле «Хеш для сравнения». Проверьте, тот ли это файл и тот ли алгоритм использовался." },
            { "App_MismatchFirstDiff", " Первое различие — в символе {0}." },
            { "App_FileErrorTitle", "Не удалось проверить файл" },
            { "App_FileIsFolder", "Это папка, а не файл. Выберите файл для проверки." },
            { "App_FileNotFound", "Файл не найден. Возможно, он был перемещён или удалён." },
            { "App_OpenFileFailed", "Не удалось открыть файл: {0}" },
            { "App_FolderNotFound", "Папка с файлом не найдена." },
            { "App_AccessDenied", "Нет доступа к файлу. Проверьте права на чтение." },
            { "App_ReadFileFailed", "Не удалось прочитать файл: {0}" },
            { "App_ReadFileError", "Произошла ошибка при чтении файла: {0}" },
            { "App_FileChangedDuringHash", "Файл изменился во время вычисления хеша. Повторите проверку." },
            { "App_ClipboardBusyError", "Буфер обмена сейчас занят другой программой. Попробуйте нажать Ctrl+V ещё раз или вставьте хеш через контекстное меню." },
            { "App_OpenFileDialogTitle", "Выберите файл для проверки" },
            { "App_AllFilesFilter", "Все файлы (*.*)|*.*" },
            { "App_Copied", "Скопировано" },
            { "App_HashCopied", "Хеш скопирован" },
            { "App_CtxCut", "Вырезать" },
            { "App_CtxCopy", "Копировать" },
            { "App_CtxPaste", "Вставить" },
            { "App_ClipboardBusyLabel", "Буфер обмена занят" },

            // Main: sidebar and title bar
            { "Main_SidebarSubtitle", "Проверка контрольных сумм файлов" },
            { "Main_VersionFormat", "Версия {0}" },
            { "Main_FeaturesCaps", "ВОЗМОЖНОСТИ" },
            { "Main_FeatureAlgorithms", "MD5, SHA-1, SHA-256 и SHA-512" },
            { "Main_FeatureContextCheck", "Проверка из контекстного меню" },
            { "Main_FeatureContextDisabledBefore", "нужно включить в " },
            { "Main_FeatureContextDisabledLink", "настройках" },
            { "Main_FeatureContextDisabledAfter", ")" },
            { "Main_FeatureResult", "Мгновенный результат" },
            { "Main_FeatureOffline", "Офлайн и без лишних прав" },
            { "Main_TitleBarText", "Проверка контрольных сумм файлов" },

            // Main: settings page
            { "Main_TabHome", "Главная" },
            { "Main_TabSettings", "Настройки" },
            { "Main_LanguageLabel", "Язык" },
            { "Main_LanguageDescription", "Изменить язык отображения приложения" },
            { "Main_ThemeLabel", "Тема" },
            { "Main_ThemeDescription", "Оформление окна приложения" },
            { "Main_OptionsApplied", "Настройки применены." },
            { "Main_OptionsFailedPrefix", "Не удалось применить настройки." },
            { "Main_ContextOptionTitle", "Добавить в контекстное меню" },
            { "Main_ContextHintClassic", "Пункт {0} появится в контекстном меню." },
            { "Main_DesktopShortcutOption", "Создать ярлык на рабочем столе" },
            { "Main_DesktopShortcutDescription", "Ярлык для быстрого запуска приложения с рабочего стола" },
            { "Main_StartMenuShortcutOption", "Добавить в меню «Пуск»" },
            { "Main_StartMenuShortcutDescription", "Ярлык приложения в меню «Пуск»" },

            // Integration
            { "ShellIntegration_ClassicMenuOpenFailed", "Не удалось открыть раздел контекстного меню для записи." },
            { "ShellIntegration_ClassicMenuCommandFailed", "Не удалось создать команду контекстного меню." },
            { "ShellIntegration_ClassicMenuAddFailed", "Не удалось добавить классический пункт контекстного меню: {0}" },
            { "ShellIntegration_ClassicMenuDeleteFailed", "Не удалось удалить пункт из контекстного меню: {0}" },
            { "ShellIntegration_ShortcutUnavailable", "Средство создания ярлыков Windows недоступно." },
            { "ShellIntegration_ShortcutCreateFailed", "Не удалось создать ярлык: {0}" },
        };

        private static readonly Dictionary<string, string> English = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Common
            { "App_Name", "ChecksumMatch" },
            { "App_WindowTitle", "ChecksumMatch" },
            { "Theme_LabelLight", "Theme: light" },
            { "Theme_LabelDark", "Theme: dark" },
            { "Theme_LabelSystem", "Theme: system" },
            { "Theme_AutomationSuffix", " — choose theme" },
            { "Theme_OptionSystem", "System" },
            { "Theme_OptionLight", "Light" },
            { "Theme_OptionDark", "Dark" },
            { "Language_AutomationSuffix", " — choose language" },
            { "TitleBar_Minimize", "Minimize" },
            { "TitleBar_Close", "Close" },
            { "ContextMenu_Title", "Verify hash" },
            { "ContextMenu_Quoted", "“{0}”" },

            // App: static interface
            { "App_NoFile", "No file selected" },
            { "App_DropFileHint", "Drag any number of files" },
            { "App_ChooseFile", "Select file" },
            { "App_ShowFileHashes", "Show hashes" },
            { "App_HideFileHashes", "Hide hashes" },
            { "App_HashToCompare", "Hash to compare" },
            { "App_HashInputPlaceholder", "Paste a hash: MD5, SHA-1, SHA-256 or SHA-512" },
            { "App_HashInputHint", "Drag a checksum file" },
            { "App_DropOverlayChecksumTitle", "Drop the checksum file" },
            { "App_DropOverlayChecksumSubtitle", "Its checksum will be placed into the “Hash to compare” field" },
            { "App_ChecksumListHeader", "The file contains checksums:" },
            { "App_ChecksumFileEmpty", "No checksums were found in “{0}”." },
            { "App_ChecksumFileReadError", "Could not read the checksum file: {0}" },
            { "App_MultiFilesCount", "Files to verify: {0}" },
            { "App_MultiCardTitleComputing", "Verifying files…" },
            { "App_MultiCardTitleDone", "Verification complete" },
            { "App_MultiCardTitleAllMatch", "All hashes match" },
            { "App_MultiCardTitleMismatch", "Some hashes do not match" },
            { "App_MultiSummaryProgressFormat", "Files: {0} · processed: {1} · matched: {2} · mismatched: {3}" },
            { "App_MultiSummaryFormat", "Files: {0} · matched: {1} · mismatched: {2} · no hash or error: {3}" },
            { "App_MultiProgressFormat", "Files done: {0} of {1} · {2:0}%" },
            { "App_MultiStatusPending", "Waiting…" },
            { "App_MultiStatusComputing", "Computing hash… {0:0}%" },
            { "App_MultiStatusMatch", "Hashes match · {0}" },
            { "App_MultiStatusMismatch", "Hashes do not match · {0}" },
            { "App_MultiStatusNoChecksum", "No checksum entry for this file in the checksum file" },
            { "App_MultiStatusNoHash", "No hash to compare" },
            { "App_MultiExpectedFormat", "Expected ({0})" },
            { "App_MultiComputedFormat", "Computed ({0})" },
            { "App_StatusInitialTitle", "Verify the file hash" },
            { "App_StatusInitialSubtitle", "Select a file and paste a hash into the field above. The app will detect the algorithm and compare the values." },
            { "App_HintTitleSupported", "Supported algorithms" },
            { "App_HintSupportedText", "MD5 — 32 characters   ·   SHA-1 — 40 characters\nSHA-256 — 64 characters   ·   SHA-512 — 128 characters" },
            { "App_Recheck", "Recheck" },
            { "App_Reset", "Reset" },
            { "App_ResetToolTip", "Clear the selected file and the “Hash to compare” field" },
            { "App_UnexpectedErrorFormat", "An unexpected error occurred:\n{0}" },
            { "App_CopyComputedHash", "Copy computed hash" },
            { "App_Footer", "Files are not modified · no data is sent anywhere" },
            { "App_DropOverlayTitle", "Drop the file" },
            { "App_DropOverlaySubtitle", "The app will verify its hash right away" },
            { "App_DropOverlayMultipleTitle", "Drop the files" },
            { "App_DropOverlayMultipleSubtitle", "The file to verify and the checksum file will be matched automatically" },

            // App: dynamic states
            { "App_ClipboardUnavailable", "Clipboard unavailable" },
            { "App_WhatCanDo", "What you can do" },
            { "App_ClipboardRetryHint", "Try pasting the hash again (Ctrl+V) or use the context menu.\nMD5, SHA-1, SHA-256 and SHA-512 are supported." },
            { "App_HashDetected", "Hash detected: {0}" },
            { "App_HashDetectedHint", "All that’s left is to select a file.\nClick “Select file” or drag a file into the window — the app will compute its hash and compare it with the specified value." },
            { "App_HashDetectedSubtitle", "Now select a file to verify its integrity." },
            { "App_FieldRequirementsTitle", "What the field should contain" },
            { "App_FieldRequirementsHint", "A string of 32, 40, 64 or 128 hexadecimal characters (0–9, A–F). Case and spaces don’t matter.\nYou can paste a hash together with a label — the app will find it automatically." },
            { "App_InvalidHashTitle", "No valid hash in the field" },
            { "App_InvalidHashPasteSubtitle", "Paste an MD5, SHA-1, SHA-256 or SHA-512 hash into the field above (Ctrl+V)." },
            { "App_NoHashTitle", "No hash in the field" },
            { "App_NoHashSubtitle", "Paste a hash into the field above (Ctrl+V) — verification will start automatically." },
            { "App_FixHashSubtitle", "Fix the value in the field above: an MD5, SHA-1, SHA-256 or SHA-512 hash is required. Verification will restart automatically." },
            { "App_FileMetaFormat", "{0}   ·   modified {1}" },
            { "App_DateFormat", "M/d/yyyy, h:mm tt" },
            { "App_ComputingTitle", "Computing hash…" },
            { "App_ComputingHashesSubtitle", "Reading the file and computing MD5, SHA-1, SHA-256 and SHA-512 in a single pass. This may take a few seconds for large files." },
            { "App_ComputingPlaceholder", "Computing…" },
            { "App_MatchTitle", "Hashes match" },
            { "App_MatchSubtitle", "The computed hash fully matches the hash in the “Hash to compare” field." },
            { "App_MismatchTitle", "Hashes do not match" },
            { "App_MismatchSubtitle", "The computed hash differs from the value in the “Hash to compare” field. Check that this is the right file and the right algorithm was used." },
            { "App_MismatchFirstDiff", " First difference at character {0}." },
            { "App_FileErrorTitle", "Could not verify the file" },
            { "App_FileIsFolder", "This is a folder, not a file. Select a file to verify." },
            { "App_FileNotFound", "File not found. It may have been moved or deleted." },
            { "App_OpenFileFailed", "Could not open the file: {0}" },
            { "App_FolderNotFound", "The folder containing the file was not found." },
            { "App_AccessDenied", "Access to the file is denied. Check read permissions." },
            { "App_ReadFileFailed", "Could not read the file: {0}" },
            { "App_ReadFileError", "An error occurred while reading the file: {0}" },
            { "App_FileChangedDuringHash", "The file changed while its hash was being computed. Please verify it again." },
            { "App_ClipboardBusyError", "The clipboard is currently busy with another program. Try pressing Ctrl+V again or paste the hash via the context menu." },
            { "App_OpenFileDialogTitle", "Select a file to verify" },
            { "App_AllFilesFilter", "All files (*.*)|*.*" },
            { "App_Copied", "Copied" },
            { "App_HashCopied", "Hash copied" },
            { "App_CtxCut", "Cut" },
            { "App_CtxCopy", "Copy" },
            { "App_CtxPaste", "Paste" },
            { "App_ClipboardBusyLabel", "Clipboard is busy" },

            // Main: sidebar and title bar
            { "Main_SidebarSubtitle", "File Checksum Verification" },
            { "Main_VersionFormat", "Version {0}" },
            { "Main_FeaturesCaps", "FEATURES" },
            { "Main_FeatureAlgorithms", "MD5, SHA-1, SHA-256 and SHA-512" },
            { "Main_FeatureContextCheck", "Verify from the context menu" },
            { "Main_FeatureContextDisabledBefore", "needs to be enabled in " },
            { "Main_FeatureContextDisabledLink", "Settings" },
            { "Main_FeatureContextDisabledAfter", ")" },
            { "Main_FeatureResult", "Instant result" },
            { "Main_FeatureOffline", "Offline and no extra privileges" },
            { "Main_TitleBarText", "File checksum verification" },

            // Main: settings page
            { "Main_TabHome", "Home" },
            { "Main_TabSettings", "Settings" },
            { "Main_LanguageLabel", "Language" },
            { "Main_LanguageDescription", "Change the language of the application interface" },
            { "Main_ThemeLabel", "Theme" },
            { "Main_ThemeDescription", "Application window appearance" },
            { "Main_OptionsApplied", "Settings applied." },
            { "Main_OptionsFailedPrefix", "Could not apply settings." },
            { "Main_ContextOptionTitle", "Add to the context menu" },
            { "Main_ContextHintClassic", "The {0} item will appear in the context menu." },
            { "Main_DesktopShortcutOption", "Create a desktop shortcut" },
            { "Main_DesktopShortcutDescription", "Shortcut for quick launch of the application from the desktop" },
            { "Main_StartMenuShortcutOption", "Add to the Start menu" },
            { "Main_StartMenuShortcutDescription", "Application shortcut in the Start menu" },

            // Integration
            { "ShellIntegration_ClassicMenuOpenFailed", "Could not open the context menu registry key for writing." },
            { "ShellIntegration_ClassicMenuCommandFailed", "Could not create the context menu command." },
            { "ShellIntegration_ClassicMenuAddFailed", "Could not add the classic context menu item: {0}" },
            { "ShellIntegration_ClassicMenuDeleteFailed", "Could not remove the context menu item: {0}" },
            { "ShellIntegration_ShortcutUnavailable", "The Windows shortcut creation tool is unavailable." },
            { "ShellIntegration_ShortcutCreateFailed", "Could not create the shortcut: {0}" },
        };

        public static string Get(AppLanguage language, string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            Dictionary<string, string> table = language == AppLanguage.Russian ? Russian : English;
            string value;
            if (table.TryGetValue(key, out value))
            {
                return value;
            }

            Dictionary<string, string> fallback = language == AppLanguage.Russian ? English : Russian;
            if (fallback.TryGetValue(key, out value))
            {
                return value;
            }

            return key;
        }
    }
}
