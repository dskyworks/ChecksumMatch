# ChecksumMatch Architecture

**English** | [Русский](ARCHITECTURE.ru.md)

This document describes the application structure, module boundaries, data flows, and invariants that must be preserved during development. It is the primary source of truth for the architecture; when behavior changes, update this document together with the code.

## 1. Purpose and constraints

ChecksumMatch is a portable WPF application for Windows 10/11 x64 that verifies file checksums.

Technological constraints (deliberate choices, not accidents):

- **.NET Framework 4.8**, WPF, legacy `.csproj` format, built with MSBuild from .NET Framework 4.x.
- **C# 5 compiler**: do not use syntax newer than C# 5 (string interpolation, `nameof`, `?.`, `await` inside `catch`/`finally`, pattern matching, etc.).
- **One executable**: `ChecksumMatch.exe`, no installation, no NuGet or external dependencies.
- **Fully local operation**: no network, telemetry, auto-updates, or data uploads.
- Runs with standard user privileges (`asInvoker`, no UAC).
- Target platform: Windows 10/11; UI languages: Russian and English; themes: light, dark, and system.
- No code signing; release integrity is verified with `SHA256SUMS.txt`.

## 2. Repository map

```text
.
├── .github/workflows/build.yml     CI: tests, build, draft release on v* tags
├── .github/PULL_REQUEST_TEMPLATE*.md  PR checklist (EN + RU)
├── build.ps1                       local build + dist + SHA256SUMS.txt
├── tools/make-icons.ps1            generates app.ico and logo.png
├── src/ChecksumMatch/              WPF application
│   ├── App.xaml(.cs)               startup, arguments, exception handling, shared styles/resources
│   ├── MainWindow.xaml(.cs)        window, tabs, settings, theme/language menus
│   ├── HomeView.xaml(.cs)          main verification workflow
│   ├── HashLogic.cs                hashes, checksum and clipboard parsing
│   ├── AppInfo.cs                  single version source
│   ├── ShellIntegration.cs         context menu and shortcuts
│   ├── WindowHelpers.cs            DWM window corners
│   ├── Properties/AssemblyInfo.cs  assembly metadata
│   ├── Themes/Light.xaml           light palette
│   ├── Themes/Dark.xaml            dark palette
│   └── Assets/                     app.ico, logo.png (generated)
├── src/Shared/                     shared modules (compiled into app and tests)
│   ├── SettingsStore.cs            settings.ini in %LOCALAPPDATA%
│   ├── LanguageManager.cs          language, culture, {loc:Loc} markup extension
│   ├── Strings.cs                  Russian and English strings
│   ├── ThemeManager.cs             theme loading, color transition, system theme
│   └── ShellRegistration.cs        registry key path and localized label
├── tests/
│   ├── run-tests.ps1               builds and runs console tests
│   └── ChecksumMatch.Tests/        test executable without a NuGet framework
├── docs/                           this documentation (English + *.ru.md Russian)
├── README.md / README.ru.md        user-facing documentation
├── AGENTS.md / AGENTS.ru.md        coding agent instructions
├── CHANGELOG.md / CHANGELOG.ru.md  version history
├── CONTRIBUTING.md / CONTRIBUTING.ru.md  contribution rules
└── LICENSE                         MIT
```

## 3. Components and responsibilities

### `App.xaml.cs`

- Initializes `LanguageManager` and `ThemeManager` before creating the window.
- Parses command-line arguments: the first non-empty argument is treated as a path; `--` ends the option list; arguments starting with `--` are ignored unless they are an existing file/directory.
- Creates `MainWindow(initialPath)`.
- Subscribes to `DispatcherUnhandledException`: shows a localized message and marks the exception as handled so the app does not crash without explanation.

### `MainWindow.xaml.cs`

- Root window with a custom title bar and sidebar.
- Home and Settings tabs with an animated indicator and drag support.
- Settings: language, theme, context menu item, desktop shortcut, and Start menu shortcut.
- `ApplyOptionsAsync` runs `ShellIntegration.Apply(...)` in `Task.Run`, serializes repeated changes via `_busy`/`_optionsPending`, and after success/failure synchronizes checkboxes with the actual state via `ShellIntegration.Is*Active`.
- Manages language/theme popups and keyboard navigation inside them.
- Shows the sidebar notification (`ShowMessage`) and copy toast (`ShowNotification`, called from `HomeView`).
- On theme change, updates the theme button and calls `HomePage.RefreshThemeState()`.

### `HomeView.xaml.cs`

The main and largest module. Responsible for:

- selecting/dropping files and multi-file mode;
- computing and displaying hashes and progress;
- loading checksum files and matching entries;
- the **“Hash to compare”** field and paste of a recognized hash only;
- drag-and-drop overlays and background candidate detection;
- file/folder links in Explorer;
- `MultiFileResult` — a result-row model implementing `INotifyPropertyChanged`.

Key UI invariant: **every selected file (one or many) goes through `StartMultiMode`**. Therefore, whenever `_currentPath` is non-empty, `_multiResults` is always set. Single-file verification uses the same multi-result card (`MultiResultCard`) with one item; `ResultCard` shows only the empty/hint state.

### `HashLogic.cs`

Pure logic with no WPF dependencies (used by tests):

- `HashInfo`, `FileHashes`, `ChecksumEntry`, `FileChangedException`.
- `ParseClipboardHash` — finds the first supported hash in text: a bare hash, text with a label, line-wrapped values, spaces/certutil format; whitespace-separated hex groups are joined.
- `ReadChecksumFile` / `ParseChecksumText` — reads up to 4 MB, detects encoding (UTF-32/UTF-16/UTF-8 with and without BOM, ANSI fallback), supports GNU, BSD, `label: value`, `label=value`, and bare hash formats; deduplicates entries.
- `ComputeAllHashes` — single pass over a file computing MD5/SHA-1/SHA-256/SHA-512 simultaneously via `IncrementalHash`; the file is opened with `FileAccess.Read` + `FileShare.Read`; after reading, size and `LastWriteTimeUtc` are checked, throwing `FileChangedException` if the file changed.
- `FormatSize` — human-readable size respecting the current language.

### `ShellIntegration.cs` and `ShellRegistration.cs`

- `ShellIntegration` — Windows shell operations:
  - key `HKCU\Software\Classes\*\shell\ChecksumMatch`, command `"<path to exe>" "%1"`, `MultiSelectModel=Single`;
  - `.lnk` shortcuts on the desktop and in the Start menu via `WScript.Shell` (late-bound COM);
  - shell notification via `SHChangeNotify`.
- `ShellRegistration` — shared key path and localized label; on language change, updates the label only if the key's command points to the current executable.
- Security: deleting keys/shortcuts and updating the label are performed only for the current executable; when the option is explicitly enabled, the current copy registers the key/creates a shortcut to its own path (it may overwrite another copy's key or same-named shortcut).

### `src/Shared`

- **`SettingsStore`** — flat `key=value` in `%LOCALAPPDATA%\ChecksumMatch\settings.ini`; 256 KB limit; temporary file + `File.Replace` with a `File.Copy` fallback; keys cannot contain `\r`, `\n`, `=`; line breaks in values are replaced with spaces. `SettingsDirectoryOverride` is an internal test seam.
- **`LanguageManager`** — language (`ru`/`en`), culture, `Get`/`Format`, `LanguageChanged` event, XAML markup extension `{loc:Loc Key}` via `LocalizationSource`; detects the system language by default.
- **`Strings`** — Russian and English string dictionaries with fallback; keys must exist in both languages.
- **`ThemeManager`** — loads `Light.xaml`/`Dark.xaml` into `Application.Resources`, monitors the system theme (registry `Personalize\AppsUseLightTheme`, `SystemEvents`, window messages `WM_SETTINGCHANGE`/`WM_DWMCOLORIZATIONCOLORCHANGED`), animates colors for ~320 ms, and raises `ThemeChanged` at the start and on completion of the transition.
- **`ShellRegistration`** — see above.

### `WindowHelpers.cs`

Rounds window corners via `DwmSetWindowAttribute(DWMWA_WINDOW_CORNER_PREFERENCE)`; failures or older Windows versions are ignored.

### `tests/ChecksumMatch.Tests`

Console test runner without NuGet:

- compiles `TestProgram.cs` together with linked sources `HashLogic.cs`, `LanguageManager.cs`, `Strings.cs`, `SettingsStore.cs`, `ShellRegistration.cs`;
- tests hash and checksum parsing, encodings, hash computation, cancellation, `FormatSize`, and `SettingsStore`;
- there are no UI or Windows shell tests (verified manually).

### `build.ps1`, `tools/make-icons.ps1`, CI

- `build.ps1`: reads the version from `AppInfo.cs`, verifies `app.manifest` (`<version>.0`), generates icons, builds Release with MSBuild, copies the exe to `dist`, and writes `SHA256SUMS.txt`.
- `make-icons.ps1`: draws `Assets/app.ico` and `Assets/logo.png` via `System.Drawing`; overwrites tracked files.
- `.github/workflows/build.yml`: on pushes to `main`, `v*` tags, pull requests, and `workflow_dispatch`, runs tests and build; on `v*` tags, a separate job with `contents: write` downloads the artifact and creates a draft GitHub Release for manual editing and publishing; actions are pinned by commit SHA.

## 4. Main flows

### Startup

1. `App.OnStartup`: language → theme → argument parsing → `MainWindow(initialPath)`.
2. `HomeView_Loaded`:
   - if a path was passed (launch from the context menu), asynchronously reads the clipboard; only a canonical recognized hash is placed into the hash field, otherwise the field stays empty;
   - calls `SelectFile(path)` → `StartMultiMode(...)`;
   - without a path — `ResetToEmptyState()`.

### File verification

1. `SelectFile` / drop / dialog call `StartMultiMode(targetPaths, checksumPath, preserveHashAndChecksums)`.
2. `MultiFileResult` entries are created for each path, and the UI switches to `MultiResultCard`.
3. `ComputeMultiFilesAsync` computes hashes sequentially in `Task.Run`, updating progress and statuses; cancellation/staleness is controlled by `CancellationTokenSource` and comparing the `_multiCts` reference.
4. The expected hash for a row is selected in `TryResolveExpectedHash`:
   - if a checksum file is loaded: an entry whose file name matches;
   - if the checksum file has exactly one entry — it applies to every file;
   - if a checksum file is loaded but there is no match and it has more than one entry — status `NoChecksum` (the manual hash is not used);
   - if no checksum file is loaded — the manual hash from the input field (if recognized), otherwise status `NoHash`.
5. Comparison is case-insensitive for the selected algorithm; on mismatch the first difference position is shown.

### Checksum file

1. `HandleChecksumFile(path)` asynchronously reads the file in `Task.Run`; the load version `_checksumFileLoadVersion` protects against stale results.
2. On error/empty file, a status is shown; on success, the entry list, source file link, and metadata are displayed.
3. A single entry is automatically inserted into the hash field; with multiple entries, `ApplyMultiComparisonFromHashes` matches them by file name.
4. During drag and drop, a checksum file candidate is detected immediately by extension or by background sniffing; if sniffing has not finished by drop time, it continues asynchronously with an up-to-date check.

### Settings, language, theme

- Changing settings checkboxes calls `ApplyOptionsAsync`; concurrent changes are not lost thanks to `_optionsPending`.
- Language change: `LanguageManager.Set` saves `language` to `settings.ini`, updates the culture, raises `LanguageChanged` (XAML strings and `HomeView` update), and updates the context menu label for the current executable.
- Theme change: `ThemeManager.SetMode` saves `theme`, applies the dictionary, and animates colors; `MainWindow` updates the button and refreshes `MultiFileResult` bindings when the transition completes.

## 5. Invariants and rules for changes

1. **No network calls** and no background telemetry. Any network addition requires updating `docs/SECURITY.md` and an explicit decision.
2. **User privileges**: only `HKCU` and the user profile; no `HKLM`, services, scheduled tasks, or UAC.
3. **Files are read-only** (`FileAccess.Read`, `FileShare.Read`); the app never modifies or executes files being verified.
4. **All input sizes are bounded**: hash field — 4096 characters, checksum file — 4 MB, sniff candidate — 1 MB, total sniffing budget — 32 MB, `settings.ini` — 256 KB. Any new external reads must have a limit.
5. **The UI thread must not block** on file operations or retry loops: use `Task.Run` and `await Task.Delay`; `Thread.Sleep` in UI code is not allowed.
6. **Deletion and update only for own context menu item/shortcuts**: verify that the command/target matches the current executable before deleting a key/shortcut or updating the label; explicitly enabling the option re-registers the key/shortcut for the current executable.
7. **Never display arbitrary clipboard content**: only a recognized canonical hash may enter the hash field; pasting non-hash text is cancelled.
8. **Single executable**: do not add external DLLs/packages; keep in mind the `TrimOutput` target in `.csproj` (it deletes everything from `bin\Release` except the exe).
9. **Strings only via `Strings.cs`** and in both locales; XAML uses `{loc:Loc Key}`.
10. **Themes**: any theme-dependent color must exist in both `Light.xaml` and `Dark.xaml` and be used via `DynamicResource` (or `SetResourceReference`/binding refresh in code).
11. **Version**: `AppInfo.Version` is the single source; `AssemblyInfo` derives from it, and `build.ps1` validates `app.manifest`.
12. **Tests**: logic without WPF should be testable; new parsing/hashing formats and edge cases must be covered in `TestProgram.cs`.

## 6. Where to add changes

- **New UI string**: `src/Shared/Strings.cs` (ru + en) → XAML `{loc:Loc Key}` or code `LanguageManager.Get/Format`.
- **New theme resource**: both `Themes/Light.xaml` and `Themes/Dark.xaml`; when used from code — `SetResourceReference`/`TryFindResource`, and refresh bindings on theme change (as `RefreshThemeState` does).
- **New checksum file format**: `HashLogic.ParseChecksumLine` + tests in `TestProgram.cs`; update `docs/SECURITY.md` / `docs/SECURITY.ru.md` and limits if needed.
- **New hash algorithm**: `HashLogic` (`FileHashes`, `CreateFromToken`, `ComputeAllHashes`), UI strings, tests — a major change requiring review of parsing and display.
- **Shell integration**: only `HKCU`/user profile; new operations must be idempotent and verify ownership.
- **New behavior/setting**: code + tests (if logic) + strings + `README.md`/`README.ru.md` (if user-visible) + `CHANGELOG.md`/`CHANGELOG.ru.md`; architectural invariants — in this document and `ARCHITECTURE.ru.md`.

## 7. Deliberate decisions and known limitations

- .NET Framework 4.8 and C# 5 are kept for a small single executable without dependencies; migrating to .NET 8+ is a separate architectural decision.
- `WScript.Shell` via reflection is used for `.lnk` files; this is a legacy but working approach on Windows 10/11, and replacing it with `IShellLink` is not mandatory.
- MD5 and SHA-1 are supported for compatibility with existing checksums, but they are not cryptographically strong; SHA-256/SHA-512 are recommended for trust (see `docs/SECURITY.md` / `docs/SECURITY.ru.md`).
- Code signing and auto-updates are not implemented; releases are verified with `SHA256SUMS.txt`.
- Local builds without the .NET Framework 4.8 Targeting Pack produce MSB3644/MSB3270 warnings; this does not affect the code, but clean builds require the Developer Pack.
