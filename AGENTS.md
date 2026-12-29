# Agent Instructions

**English** | [Русский](AGENTS.ru.md)

This file is the quick operating guide for coding agents working on ChecksumMatch. The full documentation is the single source of truth; do not contradict it:

- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — modules, flows, invariants, extension rules;
- [`docs/DEVELOPMENT.md`](docs/DEVELOPMENT.md) — environment, build, tests, style, release;
- [`docs/SECURITY.md`](docs/SECURITY.md) — security and privacy model;
- [`CONTRIBUTING.md`](CONTRIBUTING.md) — PR, issue, and AI use/disclosure rules;
- [`docs/ARCHITECTURE.ru.md`](docs/ARCHITECTURE.ru.md), [`docs/DEVELOPMENT.ru.md`](docs/DEVELOPMENT.ru.md), [`docs/SECURITY.ru.md`](docs/SECURITY.ru.md), [`CONTRIBUTING.ru.md`](CONTRIBUTING.ru.md) — Russian mirrors.

## Before changing code

1. Read the relevant sections of the architecture, development, and security docs.
2. Check the current git status and do not overwrite unrelated user changes.
3. Keep the working tree clean of `bin/`, `obj/`, `dist/`, `*.user`, `*.suo`, and local settings.

## Hard constraints

- **.NET Framework 4.8 / WPF / C# 5** (legacy `.csproj` built by MSBuild 4.x). No C# 6+ syntax (no string interpolation, `nameof`, `?.`, `await` in `catch`/`finally`, pattern matching, etc.). No NuGet or external dependencies; single `ChecksumMatch.exe`.
- **No network calls**, telemetry, auto-updates, or file uploads.
- **asInvoker only**: only `HKCU` and the user profile; never `HKLM`, services, scheduled tasks, or UAC.
- **Verified files are read-only**: `FileAccess.Read` + `FileShare.Read`; never execute verified files or checksum contents.
- **Bounded input**: hash field 4096 characters, checksum file 4 MB, sniff candidate 1 MB, total sniffing budget 32 MB, `settings.ini` 256 KB.
- **Do not block the UI thread**: use `Task.Run` and `await Task.Delay`; no `Thread.Sleep` in UI code.
- **Clipboard**: only a recognized canonical hash may enter the `Hash to compare` field; never display arbitrary clipboard text.
- **Shell integration**: deleting keys/shortcuts and updating the label are allowed only when they point to the current exe; explicitly enabling an option registers the current exe.
- **Strings**: update both Russian and English entries in `src/Shared/Strings.cs`; remove orphaned keys.
- **Themes**: add colors to both `Themes/Light.xaml` and `Themes/Dark.xaml`; use `DynamicResource`/`SetResourceReference` or refresh bindings on theme change.
- **Version**: `AppInfo.Version` is the single source; `app.manifest` must match `<version>.0`.
- **Tests**: pure logic belongs in testable code and in `tests/ChecksumMatch.Tests/TestProgram.cs`; avoid timing thresholds; use `SettingsStore.SettingsDirectoryOverride` for temporary settings.

## Build and test

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File .\tests\run-tests.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Run the manual checklist from `docs/DEVELOPMENT.md` when touching UI or Windows shell integration.

## Documentation and AI rules

- Every root/docs `.md` file has an English standard version and a Russian `.ru.md` mirror; update both together.
- Update `README.md` / `README.ru.md`, relevant `docs/*.md` / `*.ru.md`, and `CHANGELOG.md` / `CHANGELOG.ru.md` when behavior changes.
- Follow `CONTRIBUTING.md`: disclose AI assistance in PR descriptions and in issue comments; verify all facts, code, tests, and links; never paste secrets, private keys, personal data, or unpublished vulnerability details into AI tools.
- Do not commit or push secrets, local settings, or generated artifacts.
- **Do not push, force-push, create tags/releases, or change repository settings without explicit maintainer permission.**
