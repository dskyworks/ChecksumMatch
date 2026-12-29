# ChecksumMatch Security and Privacy

**English** | [Русский](SECURITY.ru.md)

This document is the single source of truth for the security, privacy, and trust model. Any change affecting network, privileges, registry, shortcuts, clipboard, process launching, or file reading must be accompanied by an update to this document.

## Supported versions

| Version | Supported |
| --- | --- |
| 1.0.x | yes |

## Reporting a vulnerability

Do not open a public issue with vulnerability details. Use GitHub's private channel: **Security → Report a vulnerability** (GitHub Security Advisories). Include the version, reproduction steps, and impact assessment. Attach a minimal PoC without real user data where possible.

## Security model

### What the application guarantees

- **Fully local operation**: the code contains no network APIs, telemetry, auto-updates, downloads, or data uploads.
- **Minimal privileges**: the manifest specifies `asInvoker`; the app never requests UAC elevation and never writes to `HKLM`.
- **User profile only**: changes are limited to `HKCU` and `%LOCALAPPDATA%`/the user profile; settings live in `%LOCALAPPDATA%\ChecksumMatch\settings.ini`.
- **Files being verified are read-only**: opened with `FileAccess.Read` and `FileShare.Read`; file contents are never executed or interpreted as code.
- **Change detection**: after hash computation, file size and `LastWriteTimeUtc` are checked; if the file changed, `FileChangedException` is thrown and the user is prompted to verify again.
- **Bounded read sizes**: hash field — up to 4096 characters; checksum file — up to 4 MB; sniff candidate — up to 1 MB; total drag-and-drop sniffing budget — 32 MB and at most 64 candidates without a known extension; `settings.ini` — up to 256 KB.
- **Safe clipboard handling**:
  - when launched from the context menu, the clipboard is read, but only a canonical recognized hash is placed into the hash field (up to 4096 characters parsed, at most 128 characters in the result);
  - pasting into the hash field (`Ctrl+V`, context menu) works only for a recognized hash; arbitrary text is not inserted;
  - there is no background clipboard monitoring;
  - busy-clipboard retries are asynchronous (`Task.Delay`) and do not block the UI.
- **Context menu and shortcuts**:
  - registry key `HKCU\Software\Classes\*\shell\ChecksumMatch` with command `"<current exe>" "%1"`;
  - deletion of the key and shortcuts happens only if the command/target points to the current `ChecksumMatch.exe`;
  - when the option is explicitly enabled, the current copy registers the key/creates a shortcut to its own path (it may replace another copy's registration);
  - the localized menu label is updated only for a key registered to the current exe;
  - shortcuts are created only in the current user's `DesktopDirectory` and `Programs`.
- **Process launching**: the only `Process.Start` call launches `explorer.exe` to reveal a file/folder; the path is quoted and paths containing `"` are rejected. Files being verified and checksum file contents are never executed.
- **Settings**: written to a temporary file followed by replacement (with copy fallback); keys containing `\r`, `\n`, `=` are rejected; line breaks in values are replaced with spaces; read/write errors never break the UI.
- **CI and releases**:
  - the workflow defaults to `contents: read`;
  - `contents: write` exists only in the separate release job triggered by a `v*` tag; it creates a draft release for manual publishing;
  - official and third-party actions are pinned by commit SHA;
  - checkout in the build job uses `persist-credentials: false`;
  - the workflow attaches only `ChecksumMatch.exe` and `SHA256SUMS.txt` to the release (GitHub adds source archives automatically).

### What the application does not guarantee

- **Protection against a compromised user account**: an attacker with the same user privileges can modify the exe, `settings.ini`, `HKCU` keys, or shortcuts. The app does not defend against local administrators or malware in the user profile.
- **Cryptographic strength of MD5/SHA-1**: these algorithms are supported for compatibility with existing checksums. For integrity verification of untrusted files, prefer SHA-256 or SHA-512. MD5/SHA-1 do not protect against file substitution and precomputed collisions.
- **Trustworthiness of the checksum source**: if the checksum file is substituted, the app can confirm a match against the substituted value. The user must trust the source of checksums.
- **Build authenticity**: the exe is not code-signed; SmartScreen may warn. Verify SHA-256 against the release `SHA256SUMS.txt` and, if needed, against an independent source.
- **Protection from malicious file content**: files are only read and parsed by bounded parsers; parser vulnerabilities should be reported via Security Advisories.
- **OS-level network isolation**: the app contains no network code, but it is not a sandbox or firewall.

## Trust boundaries

| Source | Trust | Handling |
| --- | --- | --- |
| Command-line arguments | untrusted | path is used only for reading/display; `--*` arguments are ignored unless they are an existing path; `--` ends options |
| Files being verified | untrusted | bounded read, streaming hashing, no execution |
| Checksum files | untrusted | read up to 4 MB, bounded parsers, no execution |
| Clipboard | untrusted | hash parsing and canonicalization only; arbitrary text is not displayed |
| File names/paths | untrusted | quoted when passed to `explorer.exe`; `"` rejected; no `cmd.exe` |
| `HKCU`/user profile | user-controlled | ownership is verified before key/shortcut deletion and label update; enabling the option explicitly registers the current exe |
| Windows theme registry | read-only | reads `AppsUseLightTheme` only |
| Release artifacts | user-verified | `SHA256SUMS.txt`; missing signature is documented |

## Developer invariants

When changing code, verify:

1. No new network APIs (`HttpClient`, `WebClient`, sockets, `WebRequest`, updaters, etc.).
2. No `HKLM` writes, services, scheduled tasks, UAC, or `Process.Start` with paths from checked files or checksum contents.
3. Every new external read has an explicit size limit and runs off the UI thread when it can be slow.
4. Deleting registry keys and shortcuts and updating the label verify that they belong to the current exe; explicitly enabling the option re-registers the key/shortcut for the current exe.
5. Arbitrary user data is never placed into or read from the clipboard (only hashes/computed hashes).
6. Error messages do not expose secrets; local paths are acceptable only in the UI.
7. Tests, `docs/ARCHITECTURE.md` / `docs/ARCHITECTURE.ru.md`, `docs/SECURITY.md` / `docs/SECURITY.ru.md`, and `CHANGELOG.md` / `CHANGELOG.ru.md` are updated when security behavior changes.
8. Actions in `.github/workflows/build.yml` are pinned by SHA; permissions are minimal; the release job does not execute repository code.

## Release verification

1. Download `ChecksumMatch.exe` and `SHA256SUMS.txt` from the same release.
2. Run in PowerShell:

   ```powershell
   Get-FileHash .\ChecksumMatch.exe -Algorithm SHA256
   ```

3. Compare the value with `SHA256SUMS.txt` (case-insensitive).
4. An expected SmartScreen warning for an unsigned exe is not evidence of malware, but it is a reason to verify the hash.

## Accepted risks

- **Unsigned executable** — deliberate; code signing requires a certificate and a separate release process.
- **`WScript.Shell` via reflection** for reading/creating `.lnk` files — legacy COM path; used only with paths formed by the app and accepts no untrusted arguments.
- **Context menu points to the exe path at enable time** — if the exe is moved, the menu item keeps pointing to the old path until the option is re-enabled from the new copy; another copy never deletes that registration.
- **No auto-updates** — updates are performed manually through Releases.
