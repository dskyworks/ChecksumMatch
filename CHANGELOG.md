# Changelog

**English** | [Русский](CHANGELOG.ru.md)

All notable changes to this project are documented in this file. The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/).

## [1.0.0] - 2026-12-29

### Added

- Portable ChecksumMatch WPF app for Windows 10/11 x64: no installation, no administrator privileges, and no network access.
- MD5, SHA-1, SHA-256, and SHA-512 computation in a single pass over a file.
- Hash comparison against a manual value and against checksum files (GNU, BSD, `label: value`, `label=value`, bare hashes, spaced/certutil formats; UTF-8/UTF-16/UTF-32/ANSI).
- Verification of multiple files at once with automatic matching against a checksum file.
- Viewing the checksum file contents and opening the file in File Explorer.
- Clipboard paste of a recognized hash only; when launched from the context menu, only the canonical hash is placed into the field.
- **“Verify hash”** item in the Windows Explorer context menu for a single file, plus desktop and Start menu shortcuts.
- Light, dark, and system themes, Russian and English UI, and settings stored in `%LOCALAPPDATA%\ChecksumMatch\settings.ini`.
- MIT license.
