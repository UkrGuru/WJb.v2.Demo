# WJb.UI

**Lightweight, 100% Native AOT-compatible Minimal API admin dashboard, DLQ inspector, and JSON telemetry endpoints for WJb v2.**

Built for **.NET 10+ (LTS & .NET 11)** without Blazor Server state, SignalR circuits, or runtime reflection. Exposes live queue metrics, per-job pause/resume controls, Dead-Letter Queue (DLQ) recovery tools, and manual job triggering over pure UTF-8 JSON and an embedded HTML UI.

## Features

* **100% Native AOT & Trim Safe:** Uses `RequestDelegate` and `Utf8JsonWriter` directly—zero `IL2026` / `IL3050` warnings and zero runtime reflection.
* **Stateless Embedded Admin UI:** Single self-contained dark-mode dashboard (`GET /wjb`) with 2-second auto-refresh—no Razor compilation or Blazor circuit memory overhead.
* **Live Queue & DLQ Telemetry API:** `GET /wjb/api/status` and `GET /wjb/api/admin/stats` return real-time counters, pending queue depths, DLQ counts, and per-job states (`Active` / `Paused`).
* **Pause, Resume & Manual Triggering:** Control job execution on the fly (`pause` / `resume`) or trigger scheduled jobs on demand directly from the browser or automation scripts.
* **Dead-Letter Queue (DLQ) Triage & Recovery:** Inspect failed UTF-8 payloads and error messages, requeue batches immediately or with a staggered delay (`delaySeconds`), or purge poison messages permanently.
* **Standard ASP.NET Core Security:** Returns a `RouteGroupBuilder` so you can chain `.RequireAuthorization()`, rate limiting, or custom filters.

## Installation

Add your local package folder (e.g., `C:\Install\WJbPackages`) to `nuget.config` and install `WJb.UI`:

```bash
dotnet add package WJb
dotnet add package WJb.UI
```

## Quick Start

```csharp
using WJb;
using WJb.UI;

var builder = WebApplication.CreateSlimBuilder(args);
var app = builder.Build();

await using var wjbHost = WJbHost.Create(wjb =>
{
    wjb.Schedule(() => Console.WriteLine("Heartbeat tick"))
       .EverySeconds(10);
});

await wjbHost.StartAsync();

// Maps the embedded Admin Dashboard, JSON telemetry, Pause/Resume, and DLQ endpoints
app.MapWJbDashboard(wjbHost, "/wjb");

await app.RunAsync();
```

## Securing the Dashboard

`MapWJbDashboard` returns a standard `RouteGroupBuilder`, allowing you to protect both the UI and all admin API endpoints with your existing ASP.NET Core authentication policies:

```csharp
app.MapWJbDashboard(wjbHost, "/wjb")
   .RequireAuthorization("AdminOnly");
```

## Endpoints Reference

| Method | Route | Description |
| :--- | :--- | :--- |
| `GET` | `{prefix}/` | Serves the embedded zero-dependency HTML Admin Dashboard |
| `GET` | `{prefix}/api/status` | Returns combined `WJbHostSnapshot` + queue/DLQ totals and per-job status JSON |
| `GET` | `{prefix}/api/admin/stats` | Returns per-job `JobStats[]` (`jobId`, `name`, `pendingCount`, `failedCount`, `consecutiveFailures`, `isDisabled`) |
| `POST` | `{prefix}/api/jobs/{id}/trigger` | Enqueues the scheduled job matching `{id}` (`202 Accepted`, `404 Not Found`, or `400 Bad Request` for payload-mapped jobs) |
| `POST` | `{prefix}/api/jobs/{id}/pause` | Pauses execution for job `{id}` (`200 OK` or `404 Not Found`) |
| `POST` | `{prefix}/api/jobs/{id}/resume` | Resumes execution for job `{id}` (`200 OK` or `404 Not Found`) |
| `GET` | `{prefix}/api/admin/failed` | Lists DLQ items (`?jobId=&limit=50`) with decoded UTF-8 payloads, error messages, and attempt counts |
| `POST` | `{prefix}/api/admin/failed/requeue` | Requeues DLQ items (`?jobId=&maxCount=100&delaySeconds=0`) and returns `{"requeued": N}` |
| `POST` | `{prefix}/api/admin/failed/purge` | Permanently deletes DLQ items (`?jobId=&maxCount=100`) and returns `{"purged": N}` |
