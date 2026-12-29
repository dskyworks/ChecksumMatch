# ChecksumMatch Development

**English** | [Русский](DEVELOPMENT.ru.md)

Single source of truth for local build, tests, code style, and version releases. Architecture and invariants are in `ARCHITECTURE.md`; the security model is in `SECURITY.md`.

## 1. Environment requirements

- Windows 10/11 x64.
- **.NET Framework 4.8 Developer Pack / Targeting Pack** (provides reference assemblies; without it MSBuild reports MSB3644/MSB3270 and may copy extra files into `bin`).
- **MSBuild from .NET Framework 4.x**:
  - `%WINDIR%\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe` or `Framework64` fallback.
  - C# 5 compiler: use only C# 5 syntax (no string interpolation, `nameof`, `?.`, `await` in `catch`/`finally`, pattern matching, etc.).
- **PowerShell 7** (`pwsh`) for `build.ps1`, `tests\run-tests.ps1`, `tools\make-icons.ps1`.
- Git.

No NuGet packages or SDK-style projects are used.

## 2. Build

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

What the script does:

1. Reads `AppInfo.Version` from `src\ChecksumMatch\AppInfo.cs`.
2. Verifies that `version` in `app.manifest` equals `<AppInfo.Version>.0`; fails otherwise.
3. Runs `tools\make-icons.ps1`, which **overwrites** tracked `src\ChecksumMatch\Assets\app.ico` and `logo.png`.
4. Builds `src\ChecksumMatch\ChecksumMatch.csproj` in `Release` (`/t:Rebuild`).
5. Copies `bin\Release\ChecksumMatch.exe` to `dist\ChecksumMatch.exe`.
6. Writes `dist\SHA256SUMS.txt` in `<lowercase sha256>  ChecksumMatch.exe` format.

Notes:

- The `TrimOutput` target in `ChecksumMatch.csproj` deletes everything in `bin\Release` except `ChecksumMatch.exe` after the build. Do not rely on additional files next to the exe.
- `bin/`, `obj/`, and `dist/` are ignored by Git.
- When changing the build, verify that `dist\ChecksumMatch.exe` actually runs.

### Icons

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File .\tools\make-icons.ps1 -AppIconPath .\src\ChecksumMatch\Assets\app.ico
```

The script generates `logo.png` next to `app.ico`.

## 3. Tests

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File .\tests\run-tests.ps1
```

- The script builds `tests\ChecksumMatch.Tests\ChecksumMatch.Tests.csproj` in `Release` and runs `ChecksumMatch.Tests.exe`.
- Tests are a console runner (`TestProgram.cs`) without NUnit/xUnit. Each test is registered in `Main` via `Run("name", Method)`.
- The test project links source files via `<Compile Include="...">`: `HashLogic.cs`, `LanguageManager.cs`, `Strings.cs`, `SettingsStore.cs`, `ShellRegistration.cs`. If tested logic starts depending on a new file, add it to the test `.csproj` (and avoid WPF dependencies in logic where possible).
- `SettingsStore.SettingsDirectoryOverride` lets tests write to a temporary directory without touching `%LOCALAPPDATA%`; always reset it to `null` and delete the temporary folder in `finally`.
- Do not add rigid timing thresholds (CI timings are unstable); verify correctness of results instead.
- Tests do not cover the WPF UI, registry, shortcuts, or COM; those are verified manually using the checklist below.

### Manual checklist after changes

- launch without arguments, file selection, drag and drop of one and multiple files;
- pasting a valid hash, text with a label, invalid text (not pasted);
- dropping `.md5/.sha1/.sha256/.sha512/.txt` onto the hash card and onto the window;
- switching language and theme on single-file and multi-file results;
- enabling/disabling the context menu item and shortcuts, launching from the context menu;
- **Recheck** and **Reset**, copying the computed hash (button and clicking the hash);
- access denied / missing file / folder instead of a file errors.

## 4. Code conventions

- Code and comments are in English; user-facing strings go through `Strings.cs` (ru + en).
- C# 5 style: explicit types, `delegate`/lambdas consistent with existing code, private fields `_camelCase`, methods/properties `PascalCase`, constants `PascalCase`.
- Do not add external dependencies or expand the P/Invoke surface without necessity.
- All file/network/registry/process operations must follow `SECURITY.md`.
- **UI thread**: long operations only via `Task.Run`/`await`; use `Task.Delay` for delays, never `Thread.Sleep`.
- **HomeView state**: when a file is selected, always use `StartMultiMode` and `MultiFileResult`; do not reintroduce a separate single-file result branch.
- **Async loads** (checksum files, sniffing) must be protected by a version/token against stale results.
- **Themes**: colors only via `DynamicResource`/`SetResourceReference`; keys must exist in both themes; code-bound values must refresh on `ThemeChanged`.
- **XAML localization**: `{loc:Loc Key}`; in code `LanguageManager.Get/Format`. Remove orphaned keys from both dictionaries.
- **Accessibility**: set `AutomationProperties.Name` on buttons/fields and preserve keyboard navigation in menus.
- **Versions/paths**: never hardcode the version — use `AppInfo.Version` only.

## 5. Documentation and its single source of truth

| English | Russian | What it describes | When to update |
| --- | --- | --- | --- |
| `README.md` | `README.ru.md` | user-facing overview and links | user-visible behavior/features change |
| `docs/ARCHITECTURE.md` | `docs/ARCHITECTURE.ru.md` | modules, flows, invariants, extension rules | architecture/flow/invariant changes |
| `docs/SECURITY.md` | `docs/SECURITY.ru.md` | threat model, privacy, trust boundaries | network/privileges/registry/clipboard/files/release behavior changes |
| `docs/DEVELOPMENT.md` | `docs/DEVELOPMENT.ru.md` | build, tests, style, release process | tools/process/conventions change |
| `CHANGELOG.md` | `CHANGELOG.ru.md` | version history (Keep a Changelog) | before every release and for notable changes |
| `CONTRIBUTING.md` | `CONTRIBUTING.ru.md` | issue/PR workflow, checklist, AI use and disclosure | contribution rules change |
| `AGENTS.md` | `AGENTS.ru.md` | instructions for coding agents | agent rules/constraints change |
| `LICENSE` | — | MIT license | do not change without a legal decision |

English files use the standard names; Russian versions use the `.ru.md` suffix. Both versions are equal sources of truth and must be updated together. Do not duplicate detailed instructions between files: keep README short with links, and put details in `docs/`.

## 6. Versioning and release

1. Update `AppInfo.Version` (format `X.Y.Z`) and, if needed, `app.manifest` (`X.Y.Z.0`). `AssemblyInfo` picks up the version automatically.
2. Update `CHANGELOG.md` and `CHANGELOG.ru.md`: add the changes under a new `[X.Y.Z] - YYYY-MM-DD` section (if `[Unreleased]` was maintained before the release, move its entries there).
3. Run tests and build locally.
4. Commit the changes and create annotated tag `vX.Y.Z`:
   ```powershell
   git tag -a v1.0.0 -m "v1.0.0"
   git push origin main v1.0.0
   ```
5. GitHub Actions:
   - `build` job: tests → build → upload `ChecksumMatch.exe` and `SHA256SUMS.txt` as an artifact;
   - `release` job (tags `v*` only, `contents: write`): downloads the artifact and creates a **draft** GitHub Release with generated release notes and attached files.
6. Open **Releases**, edit the draft: add the release description, verify the files, and click **Publish release**.
7. Verify the published release manually: download the files, compare SHA-256, run the exe.

CI rules:

- Do not restore `contents: write` at workflow level or in the build job.
- When updating an action, pin the new commit SHA and verify the workflow passes.
- No secrets are used in CI; code signing is not configured.

## 7. Troubleshooting

- **MSB3644 / MSB3270** — the .NET Framework 4.8 Targeting Pack is missing or MSBuild runs as 32-bit; install the Developer Pack. The current build still succeeds, but warnings should be resolved.
- **Garbled text in PowerShell console** — console/output encoding; it does not affect scripts.
- **`build.ps1` fails with a version message** — synchronize `AppInfo.Version` and the `version` in `app.manifest` (`version` = `AppInfo.Version + ".0"`).
- **`app.ico`/`logo.png` change after a build** — expected: `build.ps1` regenerates assets; commit them only if `make-icons.ps1` was intentionally changed.
- **Settings are not saved** — check permissions on `%LOCALAPPDATA%\ChecksumMatch`; write errors are intentionally swallowed so the UI keeps working.
