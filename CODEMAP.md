# Code Map

Start with [Application Architecture](docs/architecture.md) for data flow and layer boundaries.

- `src/AIResetRadar.Core` defines quotas, allowances and refresh schedules.
- `src/AIResetRadar.Infrastructure` reads providers and persists usage history.
- `src/AIResetRadar.App` hosts the Windows dashboard. Start in `Presentation/DashboardState.cs` for upcoming events and `Controls/HistoryTimelineView.cs` for the shared timeline.
- `extensions/scrooge-api-credits` contains the browser extension for API credit tracking.
- `tests` contains Core and Infrastructure regression suites. See [Testing and Verification](docs/testing.md) for native checks.