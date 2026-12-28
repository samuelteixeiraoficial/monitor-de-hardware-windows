# Problem Anchor: monitor-de-hardware-windows

## Founding Ecosystem Problem

Windows 10/11 users needing a quick hardware health check currently rely on dense engineering tables, raw English sensor trees, terminal tools, or abandoned monitors tied to blocklisted drivers (`WinRing0`).

## Ecosystem Role and Value Contribution

Deliver a calm, single-view, one-click local desktop monitor (`Monitor de Hardware`) in plain Brazilian Portuguese matching the approved 1:1 visual layout:
- Live processor utilization and temperature with recent history.
- Live graphics card utilization, power draw, temperature, and video memory usage with recent history.
- Live system memory usage and available headroom.
- Clearly identified live temperature sensors, degrading honestly to unavailable (`Indisponível`) when a hardware sensor is not exposed.
- Deduplicated mounted storage capacity and associated drive temperatures when exposed.
- Theme polarity (`Claro`, `Escuro`, `Sistema`), time-window selection (`1 min`, `5 min`, `15 min`), and live/pause inspection controls.

## Binary Real-World Efficacy Proof

- One-click launch with zero console window (native `WinExe` built on Windows) and clean single-instance handling, hosted via `WebView2` Evergreen (with honest fail-closed notice if the OS lacks `WebView2` Runtime, zero dual-mode browser fallback).
- Read-only real telemetry via `LibreHardwareMonitorLib` `0.9.6` (`MPL-2.0`) running elevated (`requireAdministrator`) for full sensor access, with an optional external official `PawnIO` link (never bundling `PawnIO_setup.exe` or `WinRing0`).
- Zero-overhead clean shutdown immediately on window close.

## Sovereign Identity Boundaries

- Strictly read-only telemetry: zero fan, clock, voltage, LED, or power-limit controls; zero process lists or network traffic counters; zero telemetry uploads or external fetches.
- Strict offline loopback-only operation (`127.0.0.1`) and zero uncommissioned redesign of the approved prototype.
