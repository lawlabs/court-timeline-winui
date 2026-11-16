# Changelog

## 0.1.0 — Unreleased

### Added

- Standalone WinUI 3 control for court stages, actual and planned intervals, events, and deadlines.
- Host-owned timeline data, bindable display and selection properties, and English and Russian strings.
- Optional appeal and remand connectors, using host-supplied event and stage IDs. Connectors point to the factual start of the target stage, including when the source event is in an overflow menu.
- A separate row for events whose stage is unknown, plus Rose and Teal stage colors.
- A runnable sample, cross-platform layout tests, and Windows build and NuGet package verification.

### Changed

- Dense rows use up to three label lanes and a keyboard-accessible overflow menu. The timeline still marks the date of every hidden event.
- When only the selection changes, the control updates the selected item and details without rebuilding the layout.

### Fixed

- Events that occur after a stage closes no longer extend its factual bar. They remain visible on their original dates.
