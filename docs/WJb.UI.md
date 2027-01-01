# WJb.UI

**ASP.NET Core / Generic Host DI integration (`AddWJb`), health checks (`AddHealthChecks().AddWJb()`), and lightweight, 100% Native AOT-compatible Minimal API admin dashboard (`MapWJbDashboard`) for WJb v2.**

Built for **.NET 10+** without Blazor Server state, SignalR circuits, or runtime reflection. Registers `IWJbHost`, `IWJbClient`, automatic DI parameter resolution, and lifecycle management with `services.AddWJb(...)`, integrates with ASP.NET Core Health Checks, and exposes live queue metrics, per-job pause/resume controls, Dead-Letter Queue (DLQ) recovery tools, and manual job triggering over pure UTF-8 JSON and an embedded HTML UI.

## Features

* **First-Class DI & Hosting (`services.AddWJb`):** Registers `IWJbHost`, `IWJbClient`, automatic `IServiceProvider` injection into job handlers, and a managed `IHostedService` lifecycle in a single call.
* **Built-In Health Checks (`AddHealthChecks().AddWJb`):** Reports `Healthy`, `Degraded` (when active jobs exceed `degradedActiveThreshold`), or `Unhealthy` (when failed jobs exceed `unhealthyFailedThreshold`) with live counters in `HealthReportEntry.Data`.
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

### 1. Recommended: ASP.NET Core DI Integration (`AddWJb` + `MapWJbDashboard`)

```csharp
using WJb;
using WJb.UI;

public readonly record struct SendEmailCommand(string To, string Subject);

var builder = WebApplication.CreateSlimBuilder(args);

// Registers IWJbHost, IWJbClient, automatic DI resolution, and background IHostedService
builder.Services.AddWJb(wjb =>
{
    wjb.Map<SendEmailCommand>((SendEmailCommand cmd) =>
    {
        Console.WriteLine(\$"Sending email to {cmd.To}: {cmd.Subject}");
    })
    .WithRetry(maxRetries: 3, delay: TimeSpan.FromSeconds(2), exponentialBackoff: true);

    wjb.Schedule(() => Console.WriteLine("Heartbeat tick"))
       .EverySeconds(10);
});

// Optional: register ASP.NET Core Health Check with failure threshold
builder.Services.AddHealthChecks()
    .AddWJb(unhealthyFailedThreshold: 0);

var app = builder.Build();

// Inject IWJbClient cleanly into Minimal API endpoints or services
app.MapPost("/emails", async (SendEmailCommand cmd, IWJbClient jobs, CancellationToken ct) =>
{
    await jobs.EnqueueAsync(cmd, ct);
    return Results.Accepted();
});

// Automatically resolves IWJbHost from DI and maps UI + JSON endpoints at /wjb
app.MapWJbDashboard("/wjb");
app.MapHealthChecks("/health");

await app.RunAsync();
```

### 2. Standalone Host Overload (`MapWJbDashboard(wjbHost)`)

If you manage `IWJbHost` manually outside `IServiceCollection`, pass it directly to `MapWJbDashboard`:

```csharp
await using var wjbHost = WJbHost.Create(wjb =>
{
    wjb.Schedule(() => Console.WriteLine("Heartbeat tick"))
       .EverySeconds(10);
});

await wjbHost.StartAsync();

app.MapWJbDashboard(wjbHost, "/wjb");

await app.RunAsync();
```

## Securing the Dashboard

`MapWJbDashboard` returns a standard `RouteGroupBuilder`, allowing you to protect both the UI and all admin API endpoints with your existing ASP.NET Core authentication policies:

```csharp
app.MapWJbDashboard("/wjb")
   .RequireAuthorization("AdminOnly");
```

## Endpoints Reference

| Method | Route | Description |
| :--- | :--- | :--- |
| `GET` | `{prefix}` | Serves the embedded zero-dependency HTML Admin Dashboard |
| `GET` | `{prefix}/api/status` | Returns combined `WJbHostSnapshot` + queue/DLQ totals and per-job status JSON |
| `GET` | `{prefix}/api/admin/stats` | Returns per-job `JobStats[]` (`jobId`, `name`, `pendingCount`, `failedCount`, `consecutiveFailures`, `isDisabled`) |
| `POST` | `{prefix}/api/jobs/{id}/trigger` | Enqueues the scheduled job matching `{id}` (`202 Accepted`, `404 Not Found`, or `400 Bad Request` for payload-mapped jobs) |
| `POST` | `{prefix}/api/jobs/{id}/pause` | Pauses execution for job `{id}` (`200 OK` or `404 Not Found`) |
| `POST` | `{prefix}/api/jobs/{id}/resume` | Resumes execution for job `{id}` (`200 OK` or `404 Not Found`) |
| `GET` | `{prefix}/api/admin/failed` | Lists DLQ items (`?jobId=&limit=50`) with decoded UTF-8 payloads, error messages, and attempt counts |
| `POST` | `{prefix}/api/admin/failed/requeue` | Requeues DLQ items (`?jobId=&maxCount=100&delaySeconds=0`) and returns `{"requeued": N}` |
| `POST` | `{prefix}/api/admin/failed/purge` | Permanently deletes DLQ items (`?jobId=&maxCount=100`) and returns `{"purged": N}` |

---

## License

**WJb v2** is commercial, proprietary software. Any installation, development, evaluation, or production use requires a valid paid **Commercial License** (**Solo License** or **Organization License**) from Oleksandr Viktor (UkrGuru).

- **Solo License:** Perpetual license for one individual developer across personal, commercial, and client projects.
- **Organization License:** Perpetual license for unlimited developers within a single company, including full access to the private source code and test suite.

Obtain a license at [wjb.pro](https://wjb.pro) or [ukrguru.com](https://ukrguru.com). See the included `LICENSE` file for full terms.
