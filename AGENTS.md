# AGENTS.md — `monitor-de-hardware-windows`

- **Founding contract:** Read `docs/problem_anchor.md` before non-trivial design, refactoring, or auditing. Never create, edit, or delete `docs/problem_anchor.md` without explicit prior operator authorization.
- **Frozen visual baseline:** `docs/design_references/monitor_de_hardware.html` (`SHA-256: 0f69881b1c32c4642b0011cd908daadd56cdffb4fefc9b1732e971c59c638ae2`) and all eight web UI assets under `src/monitor_core/ui/` are strictly read-only 1:1 mirrors. Keep the optional `PawnIO` notice strictly inside the native Windows shell strip.
- **SemVer origin lock:** Keep all project versions strictly at bare `0.0.1` (`<Version>0.0.1</Version>`, `<AssemblyVersion>0.0.1.0</AssemblyVersion>`, `<FileVersion>0.0.1.0</FileVersion>`) until explicitly promoted; enforce via `tests/monitor_core_tests/integrity_tests.cs`.
- **Single-path architecture & boundaries:** Native `WinExe` + `WebView2` Evergreen only (zero browser fallback), `LibreHardwareMonitorLib` `0.9.6` (`MPL-2.0`), zero `WinRing0`, zero bundled `PawnIO_setup.exe`, `PublishTrimmed=false`, and zero hardcoded local user-home paths.
- **Workspace hygiene:** Keep file and directory names lowercase POSIX `[a-z0-9._-]` (outside canonical uppercase docs `AGENTS.md`, `LICENSE`, `NOTICE`, `README.md`) and clean `bin/`/`obj/` before running workspace entropy audits.
