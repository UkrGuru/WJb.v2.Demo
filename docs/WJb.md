# WJb v2

**WJb v2** is a **NativeAOT-first**, **zero-dependency** background job scheduler and high-throughput workflow execution engine for **.NET 10+**.

Powered by Roslyn Source Generators and C# Interceptors — zero runtime reflection, zero assembly scanning, and flat Structure-of-Arrays (SoA) state management.

## Design Goals

* **NativeAOT First** — Full `PublishAot=true` and trimming compatibility with zero warnings.
* **Source Generator First** — Compile-time handler interception (`Map<T>` / `Schedule`) with zero boxing on the hot path.
* **Zero Core Dependencies** — `WJb` depends strictly on the .NET 10+ BCL (no `Microsoft.Extensions.*` overhead).
* **Deterministic & High Throughput** — Flat array state tables, lock-free queues, and batching.
* **No Runtime Reflection & No Assembly Scanning** — Predictable startup and low memory footprint.

## Packages

| Package | Description | Dependencies |
| :--- | :--- | :--- |
| **`WJb`** | Core runtime (`IWJbClient`, `IWJbHost`, `WJbHost`, `WJbApp`), scheduler, channels, OpenTelemetry tracing (`ActivitySource`), and bundled Roslyn Source Generator | **None** (Pure .NET 10+ BCL) |
| **`WJb.SqlServer`** | Durable SQL Server storage provider with atomic lease fencing tokens, atomic continuations, and batching | `WJb`, `Microsoft.Data.SqlClient` |
| **`WJb.UI`** | ASP.NET Core / Generic Host DI integration (`AddWJb`), health checks (`AddHealthChecks().AddWJb()`), lightweight embedded Admin Dashboard (`MapWJbDashboard`), DLQ recovery & Native AOT JSON endpoints | `WJb` |

## Quick Start

```bash
dotnet add package WJb
```

### 1. Minimal App (`WJbApp` — Run & Exit When Idle)

Ideal for console utilities, batch processors, CLI tools, and compile-time workflows — `WJbApp` implements `IWJbClient` and `RunAsync()` executes all enqueued jobs, declarative return-based continuations, and scheduled retries, then exits automatically once idle:

```csharp
using WJb;

public readonly record struct EmailPayload(string To);
public readonly record struct LogPayload(string Message);

await using var app = WJbApp.Create();

// Compile-time intercepted handlers with zero-closure continuation and retry support
app.Map<EmailPayload>((EmailPayload email) =>
{
    Console.WriteLine($"[Action] SendEmail -> {email.To}");
    return new LogPayload($"Email sent to {email.To}");
})
.WithRetry(maxRetries: 3, delay: TimeSpan.FromSeconds(1));

app.Map<LogPayload>((LogPayload log) =>
{
    Console.WriteLine($"[Action] Log -> {log.Message}");
});

await app.EnqueueAsync(new EmailPayload("user@test.com"));
await app.RunAsync();
```

### 2. Long-Running Background Host (`WJbHost` — Cron, Intervals & Batching)

For background services and daemons running recurring schedules alongside high-throughput queues, `Admin` operations, and live snapshots:

```csharp
using WJb;

public readonly record struct OrderCreated(long OrderId, decimal Amount);

await using var host = WJbHost.Create(builder =>
{
    // High-throughput payload handler with unified retry and concurrency policies
    builder.Map<OrderCreated>(static (OrderCreated order) =>
    {
        Console.WriteLine($"Processing order #{order.OrderId} for {order.Amount:C}");
    })
    .WithRetry(maxRetries: 3, delay: TimeSpan.FromSeconds(2), exponentialBackoff: true)
    .MaxConcurrency(4);

    // Recurring scheduled job (interval)
    builder.Schedule(static () =>
    {
        Console.WriteLine("Cache cleaned.");
    })
    .EveryMinutes(5);

    // 5-field UTC Cron schedule with retries and concurrency limit
    builder.Schedule(static () =>
    {
        Console.WriteLine("Generating UTC report...");
    })
    .MaxConcurrency(1)
    .WithRetry(maxRetries: 3, delay: TimeSpan.FromSeconds(5))
    .Cron("0 3 * * *");
});

await host.StartAsync();

// Pass IWJbClient to application services for clean job dispatching
IWJbClient client = host;
await client.EnqueueAsync(new OrderCreated(1001, 49.90m));
await client.EnqueueBatchAsync(
[
    new OrderCreated(1002, 19.00m),
    new OrderCreated(1003, 99.50m)
]);

await host.StopAsync();
```

### 3. ASP.NET Core & Generic Host Integration (`AddWJb` + `MapWJbDashboard`)

```bash
dotnet add package WJb.UI
```

```csharp
using WJb;
using WJb.UI;

var builder = WebApplication.CreateSlimBuilder(args);

// Registers IWJbHost, IWJbClient, automatic DI parameter resolution, and lifecycle IHostedService
builder.Services.AddWJb(wjb =>
{
    wjb.Map<OrderCreated>((OrderCreated order) =>
    {
        Console.WriteLine($"Order #{order.OrderId} queued via Minimal API");
    });
});

// Optional: register standard ASP.NET Core health check
builder.Services.AddHealthChecks().AddWJb();

var app = builder.Build();

app.MapPost("/orders", async (OrderCreated order, IWJbClient jobs, CancellationToken ct) =>
{
    await jobs.EnqueueAsync(order, ct);
    return Results.Accepted();
});

// Resolves IWJbHost from DI automatically
app.MapWJbDashboard("/wjb");

await app.RunAsync();
```

## Delivery & Persistence Modes

```bash
dotnet add package WJb.SqlServer
```

```text
MemoryJobStateStorage  ──▶  FileJobStateStorage  ──▶  SqlServerStorageProvider
```

Runtime components are completely decoupled from storage implementations:

* **`JobDeliveryMode.InMemory`** — Maximum throughput via lock-free in-memory channels.
* **`JobDeliveryMode.Hybrid`** — Instant in-memory execution with background write-behind persistence to durable storage.
* **`JobDeliveryMode.Durable`** — Crash-safe persistence with atomic lease fencing tokens (`FencingToken`) and atomic workflow continuations for multi-instance deployments.

## Architecture & Execution Flow

```text
Scheduler / MappedJobChannel
           │
           ▼
      Dispatcher
           │
           ▼
    ChannelRunQueue
           │
           ▼
    Worker / WorkerPool
           │
           ▼
      JobExecutor ──▶ ActionResult / Continuation
                          │
            ┌─────────────┴─────────────┐
            ▼                           ▼
         Success                     Failure
            │                           │
            ▼                           ▼
  Save State & Enqueue Next      FailureCount++
                                        │
                                        ▼
                                 RetryScheduler
                                        │
                                        ▼
                                  NextRunTicks
```

---

## Observability & Progress Reporting

WJb v2 includes zero-allocation **`System.Diagnostics.Metrics`** (`Meter: "WJb"`) and OpenTelemetry-compatible distributed tracing (**`ActivitySource: "WJb"`**) out of the box, plus opt-in per-job **`IProgress<T>`** reporting with zero overhead when unused:

```csharp
using WJb;

public readonly record struct ExportJob(int TotalRows);

await using var host = WJbHost.Create(builder =>
{
    builder.Map<ExportJob, int>(async (ExportJob job, IProgress<int>? progress, CancellationToken ct) =>
    {
        for (var pct = 25; pct <= 100; pct += 25)
        {
            await Task.Delay(50, ct);
            progress?.Report(pct);
        }
    });
});

await host.StartAsync();

// Enqueue with live progress updates (or omit progress for zero-overhead fast path)
var progress = new Progress<int>(pct => Console.WriteLine($"Export progress: {pct}%"));
await host.EnqueueAsync(new ExportJob(10_000), progress);

await host.StopAsync();
```

Monitor live throughput, queue depth, failure rate, and latency histograms via `dotnet-counters` or subscribe to `"WJb"` in OpenTelemetry (`tracing.AddSource("WJb").AddMeter("WJb")`):

```bash
dotnet-counters monitor --process-id <PID> --counters WJb
```

## Performance

### 1. Multi-Step Workflow Chains (`WfStep1 -> WfStep2 -> WfStep3`)

Measured under **Native AOT (`PublishAot=true`, `win-x64`, `Release`)** executing 3-stage typed return-based workflows with automatic continuations:

| Metric | In-Memory | SQL Server Durable |
| :--- | :--- | :--- |
| **Workflow Chains** | 10,000 | 2,000 |
| **Executed Steps** | 30,000 | 6,000 |
| **Elapsed Time** | 7.25 ms | 475.30 ms |
| **Throughput (Steps/sec)** | **4,140,330 steps/sec** | **12,624 steps/sec** |
| **Throughput (Workflows/sec)** | **1,380,110 workflows/sec** | **4,208 workflows/sec** |

### 2. Single-Stage Execution Pipeline (In-Memory)

```text
Messages   : 1,000,000
Elapsed    : 233–240 ms
Throughput : ~4,150,000 – 4,277,941 jobs/sec
```

**Configuration:** `Release` | `.NET 10+` | `Native AOT` | `Zero Reflection`

## Quality & Roadmap

* **Test Suite:** 281 passing xUnit v3 tests (240 core/workflow/observability/hosting tests + 9 UI dashboard/endpoint tests + 32 SQL Server integration, schema initialization, durable workflow, atomic continuation, concurrency, admin triage, lease heartbeat, and Native AOT packaging tests).

### Completed in v2.0.0
- [x] Core Runtime (Scheduler, Dispatcher, RunQueue, WorkerPool, RetryScheduler)
- [x] Minimal Console & Workflow API (`WJbApp` implementing `IWJbClient` with auto-exit on idle)
- [x] Full Host & Client Separation (`IWJbClient` for clean job dispatching, `IWJbHost` for lifecycle, `Admin`, and `GetSnapshot()`)
- [x] Unified `.WithRetry(...)` and `.MaxConcurrency(...)` policies across both `Map<T>` and `Schedule`
- [x] ASP.NET Core & Generic Host DI Integration (`services.AddWJb(...)`), Health Checks (`AddHealthChecks().AddWJb()`), & Dashboard (`app.MapWJbDashboard()`)
- [x] Compile-Time Workflows, Conditional Stopping (`TNext?`), Branching & Parallel Fan-Out (`(T1?, T2?, ...)`)
- [x] Flat Structure-of-Arrays (SoA) `JobStateTable`
- [x] Zero-Allocation 5-Field UTC Cron Scheduling & Fluent `ScheduleBuilder` Validation
- [x] Roslyn Source Generator & Compile-Time Interceptors (bundled in `WJb`)
- [x] `InMemory`, `Hybrid` (Write-Behind), and `Durable` Delivery Modes
- [x] Batch Enqueue API (`EnqueueBatchAsync`)
- [x] Built-in `System.Diagnostics.Metrics` (`Meter: "WJb"`), OpenTelemetry `ActivitySource` (`"WJb"`), & Opt-In `IProgress<T>` Reporting
- [x] Admin & Dead-Letter Queue (DLQ) API (`host.Admin`: live per-job stats, pause/resume, DLQ inspection, staggered requeue, and purge)
- [x] SQL Server Durable Storage Provider with Fencing Tokens, Automatic Lease Heartbeat & Atomic Workflow Continuations (`AcknowledgeAndEnqueueBatchAsync`)
- [x] Lightweight Admin & Monitoring Dashboard (`WJb.UI`) with Native AOT JSON Endpoints
- [x] Native AOT E2E Verification (`PublishAot=true`) on .NET 10+

### Future
- [ ] Multi-Partition Cluster Coordinator

---

### What's New
- **Zero-Dependency Core (`WJb`):** Built strictly on the .NET 10+ BCL with bundled Roslyn Source Generators and compile-time interceptors (`Map<T>`, `Schedule`) — zero runtime reflection and zero assembly scanning.
- **Clean Client / Host Separation (`IWJbClient` & `IWJbHost`):** Inject `IWJbClient` into services and endpoints for safe job dispatching, use `WJbApp` for instant console/script execution, or use `WJbHost` / `services.AddWJb(...)` for long-running production workers.
- **Compile-Time Workflows, Branching & Fan-Out:** Return `TNext` to chain steps with zero closures, return `null` (`TNext?`) to halt cleanly, or return a value tuple `(T1?, T2?, ...)` for saga compensation branching and parallel fan-out—unrolled at compile time with zero boxing.
