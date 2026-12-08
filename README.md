# CourtTimeline.WinUI

[![CI](https://github.com/lawlabs/court-timeline-winui/actions/workflows/ci.yml/badge.svg)](https://github.com/lawlabs/court-timeline-winui/actions/workflows/ci.yml)

Standalone **WinUI 3** control for a court case timeline: stages, factual periods, deadlines, hearings and other events. The host application owns the data, storage and editing. There is no dependency on Kalends or LawMatic.

Use it in a case detail view or as a standalone timeline. Your application supplies the dates and connections; the control handles layout, selection, and display.

## Screenshots

The [WinUI sample](samples/CourtTimeline.WinUI.Sample) renders a fictional case with three stages, hearings, an appeal link, and a deadline.

**Light theme · All events**

[![CourtTimeline in light mode showing three stages, all events, and the link from the judgment to the appeal](docs/images/timeline-light.png)](docs/images/timeline-light.png)

**Dark theme · Key events**

[![CourtTimeline in dark mode showing the selected judgment, its appeal link, and the potential cassation stage](docs/images/timeline-dark.png)](docs/images/timeline-dark.png)

## Used in LawMatic apps

| Windows app | Where the timeline appears |
| --- | --- |
| [LawMatic B2 for Windows](https://github.com/lawlabs/LawMatic-B2-Windows) | Case details and court monitoring chronology. |
| [CaseTracker for Windows](https://lawmatic.ru/product.php?slug=case-tracker) | Stages and events published by the court in the tracked case. |
| [LawMatic Chat for Windows](https://www.lawmatic.ru/product.php?slug=lawmatic-chat) | The case timeline panel in the app. |
| [LawMatic Calendar for Windows](https://github.com/lawlabs/lawmatic-calendar-windows) | A dedicated court timeline demo tab. |

## Features

- One row per court stage, with inclusive closing dates.
- Factual periods, waiting windows, promised deadlines, open and overdue edges, potential stages and a current-date marker.
- Optional host-resolved appeal and remand links between event markers and the factual beginning of a stage.
- Stage/event selection, optional case header and details panel.
- Zoom, fit to viewport, and horizontal/vertical scrolling.
- Event labels use at most three non-overlapping lanes per stage; an overflow button opens the remaining events for selection.
- Light, dark and Windows high contrast; keyboard-focusable stage/event buttons.
- Russian and English UI strings, configurable date culture and resource overrides.
- Pure date/layout tests runnable on macOS, Linux and Windows.

## Requirements

Windows 10 1809 or later, .NET 10 SDK and Windows App SDK 2.5.1. Building the sample and running the UI require Windows. The project targets `net10.0-windows10.0.26100.0`, matching the Windows LawMatic/Kalends projects. The code-only library itself can be cross-compiled and packed with .NET 10 on macOS.

## Installation

Version `0.1.0` is a local development package; it has **not been published to NuGet**.

Use a project reference (adjust the relative path for your app):

```xml
<ProjectReference Include="..\court-timeline-winui\src\CourtTimeline.WinUI\CourtTimeline.WinUI.csproj" />
```

Or create and install a local package on Windows:

```powershell
dotnet pack src/CourtTimeline.WinUI/CourtTimeline.WinUI.csproj -c Release -o artifacts
dotnet add path/to/App.csproj package CourtTimeline.WinUI --version 0.1.0 --source ./artifacts
```

The control is built from native WinUI elements in C#. It has no library XAML/XBF, external theme dictionaries or embedded demo resources to copy into the consuming app. The app should initialize `XamlControlsResources` as in a standard WinUI application.

## Quick start

```xml
<Page
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:court="using:CourtTimeline">
    <court:CourtTimelineView x:Name="Timeline" />
</Page>
```

```csharp
using CourtTimeline;

Timeline.Data = new CourtTimelineData
{
    Number = "А40-87432/2026",
    Title = "Альфа → Вектор",
    Start = new DateOnly(2026, 4, 1),
    End = new DateOnly(2027, 1, 1), // exclusive axis boundary
    Stages = [new CourtStage
    {
        Id = "appeal", Title = "Апелляция", Court = "9-й арбитражный АС",
        State = CourtStageState.Active, Status = "В производстве",
        Start = new DateOnly(2026, 8, 4),
        Deadline = new DateOnly(2026, 10, 16), DeadlineVia = "план завершения"
    }],
    Events = [new CourtEvent
    {
        Id = "hearing", StageId = "appeal", Title = "Судебное заседание",
        Date = new DateOnly(2026, 9, 29), Time = "11:00", Planned = true
    }]
};
Timeline.SelectionChanged += (_, args) =>
{
    // args.Event or args.Stage points to the host-supplied model.
    // A cleared selection has all three payload properties set to null.
};
Timeline.SelectedItem = new(CourtTimelineItemKind.Event, "hearing");
```

## API and behavior

| Property / method | Purpose |
| --- | --- |
| `Data` | A `CourtTimelineData` snapshot; null displays an empty state |
| `Zoom` / `FitToView()` | Scale 1–4; fit uses the available width, with a minimum of 480 DIPs |
| `SelectedItem` | `CourtTimelineSelection` with item kind and ID, or null |
| `SelectionChanged` | Selection plus the selected event and its parent stage, or the selected stage |
| `ShowCaseHeader`, `ShowDetails` | Hide built-in panels when the app supplies its own |
| `CompactMode` | Reduce padding and hide the built-in summary and legend inside an existing view |
| `Culture`, `Strings` | Date formatting and visible UI text |
| `Refresh()` | Refresh after in-place collection changes or resource overrides |

`Data`, `Zoom`, `SelectedItem`, `ShowCaseHeader`, `ShowDetails` and `CompactMode` are dependency properties and support binding. Set data before setting an initial selection. Use `Mode=TwoWay` if the view model should receive user changes to selection or zoom. Invalid/hidden selections clear to null. Selections remain stable by kind and ID across redraws; stage and event IDs can coincide.

The records are snapshots with `IReadOnlyList` collections. Prefer assigning a new `Data` value after editing. The control does not subscribe to collection/item change notifications; call `Refresh()` for in-place changes. All control operations must run on the UI thread.

Rendering waits for a measured `ScrollViewer` viewport. Repeated size notifications reuse geometry when data, effective width, zoom and the calendar day are unchanged. Selection updates the existing controls and details; the minute clock updates only its caption until the day changes. Explicit `Refresh()` still forces a rebuild after in-place data or resource changes.

Dense stages keep at most three label lanes plus an overflow button, limiting each stage to 264 DIPs. The button opens the remaining events in chronological order with full dates, and selecting an entry uses the same `SelectedItem` and `SelectionChanged` API as an ordinary event. The total event count includes overflow events. Override `Strings.MoreEvents` to customize the button text (`{0}` is the count).

Dates use `DateOnly`: no time zone or daylight-saving arithmetic. `Data.End` is an exclusive axis boundary. `Closed` and `Deadline` include the complete last day. Stages and events outside the axis are clipped or omitted. `Data.Today` pins the calendar day for demos; null follows the local date and updates once a minute while loaded. The today marker is the left edge of that day, and the whole day counts as fact. `Data.Now` is only the clock on the label. When both are null the label shows the local time; when only `Today` is set the label has no time.

An open stage is solid from `Start` through today. A future `Deadline` or a later linked event can extend it with hatching. A `Deadline` on or before today marks the open stage overdue without adding hatching to past dates. A closed stage stays solid through its closing day, inclusive: later events remain visible without extending the bar. `PossibleFrom` adds a hatched waiting interval before `Start`. A potential stage is hatched from `Start` through `Deadline` (or for one day if no deadline is supplied). An event's `Planned` flag is independent of its date.

Nonempty IDs must be unique within stages and within events, and a non-null event stage ID must reference an existing stage. Events with no stage ID share a separate row without a stage band. `PossibleFrom` on or after `Start`, `Closed` or `Deadline` before `Start`, an invalid axis, an unknown enum value or an invalid ID or reference throws `ArgumentException`. A null `Stages` or `Events` collection throws `ArgumentNullException`.

## Linking events to stages

Use `CourtTimelineData.Links` when your application already knows which decision is being appealed or where a case was sent for reconsideration. Each connection starts at an event marker and ends at the factual start of a stage. It does not change either date or assign the event to that stage. Connections with an endpoint outside the displayed period are hidden; events in an overflow menu still have markers and can show connections.

For a snapshot that already contains events named `decision` and `remand-order` and stages named `appeal` and `retrial`:

```csharp
Timeline.Data = snapshot with
{
    Links =
    [
        new(CourtTimelineLinkKind.Appeal, "decision", "appeal"),
        new(CourtTimelineLinkKind.Remand, "remand-order", "retrial"),
    ],
};
```

An event can have `StageId = null`. It remains selectable on an unassigned row and can still be an endpoint of a connection. To customize the captions, set `Strings.AppealLink`, `Strings.RemandLink`, or `Strings.UnassignedEvents`. The control does not interpret court outcomes or calculate legal deadlines.

## Localization and theme

```csharp
Timeline.Culture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
Timeline.Strings = CourtTimelineStrings.English;
// Or: CourtTimelineStrings.Russian with { Progress = "Движение дела" };
```

Override `CourtTimelineSurfaceBrush`, `CourtTimelineShellBrush`, `CourtTimelineTextBrush`, `CourtTimelineMutedBrush`, `CourtTimelineLineBrush`, `CourtTimelineSubtleLineBrush`, `CourtTimelineBrandBrush`, `CourtTimelineTodayBrush` and `CourtTimelineNowBrush` in the control or application resources. Theme dictionaries `Light`, `Dark`, `HighContrast` and direct resource entries are supported. All brushes have self-contained defaults. Available stage tones are `Blue`, `Green`, `Purple`, `Rose` and `Teal`. Each tone can be overridden with `CourtTimeline<Tone>Brush` and `CourtTimeline<Tone>FaintBrush`.

## Sample and verification

A standalone [visual test app](samples/CourtTimeline.WinUI.Sample/README.md) is included. It has sparse, dense and two-year/109-event scenarios, theme/language selectors, header/details toggles, a reset button, and a selection status line.

On Windows, run it from the repository root:

```powershell
.\Run-Sample.ps1
```

Open `CourtTimeline.slnx` on Windows, or:

```powershell
dotnet test tests/CourtTimeline.WinUI.Tests/CourtTimeline.WinUI.Tests.csproj -c Release
dotnet build src/CourtTimeline.WinUI/CourtTimeline.WinUI.csproj -c Release
dotnet run --project samples/CourtTimeline.WinUI.Sample/CourtTimeline.WinUI.Sample.csproj -p:Platform=x64
```

The sample is an unpackaged app and needs the Windows App SDK runtime. The launcher detects x64/ARM64 automatically. When running dotnet directly on ARM64, pass `-p:Platform=ARM64 -r win-arm64`. Its synthetic fixture contains three stages, eight events and one appeal connection, with the date fixed at 19 September 2026. The library itself contains no fixture. CI also packs the library, builds the sample using the resulting NuGet package, and publishes a `CourtTimeline-Demo-win-x64` artifact with bundled runtimes.

See [architecture and extraction notes](docs/architecture.md) and [Windows UI verification](docs/windows-verification.md).

## License

MIT. Copyright © 2026 LawLabs (ООО «Лаборатория юридических исследований»).
