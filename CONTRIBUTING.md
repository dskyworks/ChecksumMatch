# Contributing to ChecksumMatch

**English** | [Русский](CONTRIBUTING.ru.md)

Thank you for your interest in the project. Before making changes, read the documentation:

- `docs/ARCHITECTURE.md` — code structure, flows, and invariants;
- `docs/DEVELOPMENT.md` — build, tests, code style, and releases;
- `docs/SECURITY.md` — security model and rules for changes affecting files, registry, clipboard, processes, and CI.

## Issues

- For bugs, include the version (`AppInfo.Version` / release file), Windows version, reproduction steps, and expected/actual behavior.
- For vulnerabilities, **do not open a public issue** — use the private GitHub Security Advisories channel (see `docs/SECURITY.md`).
- Feature proposals can be discussed in an issue first; describe the use case and impact on security/portability.
- If an issue report or comment contains AI-generated or AI-assisted text, disclose it explicitly and verify the facts, commands, and links before posting (see “AI use and disclosure” below).

## Pull requests

Before submitting a PR:

1. Run tests and build as described in `docs/DEVELOPMENT.md` (sections 2–3).
2. If the UI or shell integration changed, run the manual checklist from `docs/DEVELOPMENT.md`.
3. Make sure the invariants from `docs/ARCHITECTURE.md` and `docs/SECURITY.md` are preserved (no network, only `HKCU`/user profile, files are read-only, read sizes are bounded, only own keys/shortcuts are deleted).
4. Update documentation (English and Russian versions) and `CHANGELOG.md` / `CHANGELOG.ru.md` according to the table in `docs/DEVELOPMENT.md`.
5. Do not commit `bin/`, `obj/`, `dist/`, `*.user`, `*.suo`, or local settings.

Keep commits short, in the imperative mood, and one logical change per commit where possible (for example: `Fix checksum file encoding detection`). Code and comments are in English; user-facing strings must be added in both Russian and English.

## AI use and disclosure

AI tools are allowed, but their use must be disclosed in pull requests and in issue comments:

- **Pull requests:** state in the PR description whether code, tests, documentation, commit messages, or review text were generated or substantially assisted by AI (tool and scope are optional). The human author must understand, review, and test the changes and is responsible for correctness, security, and license compliance.
- **Issue comments:** if a comment is generated or substantially AI-assisted and not fully verified, mark it clearly as AI-assisted and verify all facts, commands, and links before posting.
- **Secrets and privacy:** never paste secrets, private keys, personal data, or unpublished vulnerability details into AI tools. Security reports go through GitHub Security Advisories (`docs/SECURITY.md`).
- Maintainers may ask for clarification or reject contributions that cannot be verified.

## License

By submitting changes, you agree that they are distributed under the MIT license (see `LICENSE`).
